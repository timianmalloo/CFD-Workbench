---
id: defect-classes
title: CFD-Workbench defect-class register
type: doc
status: accepted
owner: "@timianmalloo"
tags: [lessons, controls, geometry, specification]
links:
  - {to: spec-cfd-workbench, rel: relates-to}
  - {to: spec-cfd-workbench-v1, rel: relates-to}
  - {to: mockup-workbench-v1, rel: relates-to}
  - {to: review-pr-13, rel: relates-to}
  - {to: proof-r163-windows-ring, rel: relates-to}
  - {to: review-pr-9, rel: relates-to}
  - {to: proof-win-naca, rel: relates-to}
review-by: 2027-03-19
summary: Design-time failure classes and their mandatory checks, loaded at session grounding under AGENTS.md. Product-runtime controls remain explicitly pending until the corresponding implementation exists.
review-suggested:
  - { by: spec-cfd-workbench, on: 2026-09-19, reason: "Full curves/stations and completed-proposal v1 contract now ready for design iteration; compare implementation and UI against this revision." }
  - { by: mockup-workbench-v1, on: 2026-09-20, reason: "Mockup v1 built against spec v1 and cleared by the UX & Accessibility lens 2026-09-20; supersedes the 2026-09-19 prototype as the review artifact." }
  - { by: spec-cfd-workbench-v1, on: 2026-09-22, reason: "Revision 1.5 adds explicit section scope, draft-safe inspection, design alternatives and geometry intent; reconciles full thickness, equal-x Rule A and native versus shape opening. Review affected neighbors." }
---

# Defect classes

**A correct default can hide a dropped input (FR-199).** Check each candidate
by source position, including a second value beside a used one. The CLI water
checks read the stated value and default flag, the quoted words on stderr, or
the refusal. Dropping the notice must fail the owner table, rider and fixture checks.

**DATA-E recurrence · Validation detached from its candidate or derived identity.**
The first compiling port sketch allowed Apply to receive an unrelated validation result;
the first repair still allowed its public definition hash to be replaced independently.
Sweep: source bytes/hash, accepted base, draft ID, generation, evaluator, assessment and
certificate identity. Derive: one opaque certificate binds those inputs and its computed
definition hash; Apply compares all bindings under the transaction boundary. Prevent:
`tools/spikes/ApplicationNativeUi/Program.cs --contracts` exercises nine mismatch cases,
including a forged/empty definition hash and a moved accepted base. This is a binding
primitive, not proof of a production parser, session or geometry evaluator. Port the same
negative cases into the production core's required gate before its first acceptance.

**UI-N / TEST-A recurrence · A named oracle does not invoke its claimed behavior.**
An initial near-bound geometry check only compared a positive rational with zero, and a
normalization check only ordered interval endpoints. Sweep: every spike check's name,
focal function, failing input and claimed confidence. Derive: exercise the actual
separation function near its boundary and test a known maximum plus physical error
enclosure. Prevent: `Chord_NearBound_AdmitsPositiveRefusesTouching`,
`Maximum_KnownQuadraticDegreeElevated_EnclosesQuarter` and
`Normalization_EnclosurePropagated_PhysicalErrorBelowOneNanometre` in
`tools/spikes/application-contract-vectors.py`. These prove bounded primitives only;
they do not establish full-language conformance.

**IO-A · Cleanup deletes an artifact this invocation did not create.** Owner review
found that exclusive temporary creation could fail on an existing file, then `finally`
unconditionally removed that file. Sweep: target, temporary and sidecar-claim creation,
failure and cleanup paths. Derive: acquisition and ownership precede cleanup; a collision
does not transfer ownership. Prevent: the spike tracks `temp_created` and includes
`Atomic_TemporaryCollision_PreservesUnownedFileTargetAndReleasesClaim` and
`Atomic_ClaimCollision_PreservesOtherClaimAndTarget`. The guard is a local cooperative
writer control, not proof against an arbitrary hostile filesystem race.

**FFI-A · Matching apparent argument types hides a variadic native ABI mismatch.**
A real macOS native Save requested `0600` but published mode `0454` with correct
project bytes. The one-variable arm64 probe reproduced wrong creation modes when
`openat` was declared with four fixed arguments; the correct three-fixed-plus-
variadic declaration created `0600`. Sweep both `open` and `openat` in the
production store and the native primitive test helper, then independently read
temporary, overwrite-claim and final inode modes. Derive: a C compiler makes
the variadic call behind a fixed managed bridge, and the held descriptor must
show regular-file mode exactly `0600` **before any project byte write**; a
post-create chmod cannot establish safe creation. Prevent: candidate
`ee6d73ad` adds `Store_CreationPermissions_BeforeWriteAndAfterPublication`,
`Store_UnsafeCreatedMode_RefusedBeforeBytesWithOwnedCleanup` (extra `0777`
bits on create/overwrite), `Store_MissingOwnerPermissions_RefusedBeforeBytes`
(zero/one owner-bit loss on create/overwrite), and
`Store_OwnerStrippingUmask_FailsClosedWithoutRepair`. The core gate runs the
normal mode matrix under isolated child umasks `0000`, `0022` and `0077` in
build and published layouts; it separately exercises owner-stripping umask
`0600` as a fail-closed capability case. Root's
[investigation](../investigations/native-save-permissions.md)
retains the original file unchanged. The candidate is unjoined; independent
packaged native Save and Owner review still gate production acceptance.

**REVIEW-A · A reviewer substitutes a familiar equation for the normative transform.**
Root initially treated thickness normalization as scaling the whole section, then
incorrectly questioned a bound for cambered sections. Owner disconfirmed it; direct
FoilDSL §6 inspection shows fixed camber in `q=(x,C ± thickness*T/2)`, so C cancels
between normalization endpoints. Sweep: review claims about normalization, placement
and conversion error. Derive: trace exactly which terms change before asserting a
failure. Preventive always-loaded rule: before making a mathematical veto finding,
quote the governing equation and map the challenged computation to its terms. Read
the equation now; do not rely on a remembered model. The incorrect symmetry restriction
was withdrawn and is not a product requirement.

**REVIEW-B · A reviewer reads a call but not the supplied configuration.**
Coordinator saw `SerializeToUtf8Bytes` and raised a possible compact-one-line native
envelope conflict with the 4096-byte line cap, without opening the `Options` value
passed to that call. Root disconfirmed it: `Native.Options` sets `WriteIndented=true`.
Sweep: the encoder call, its options, actual encoded bytes and line-cap preflight.
Derive: a call-site name does not establish behavior when a passed configuration
changes it. Preventive always-loaded rule: follow every load-bearing argument to
its value and inspect the emitted artifact before raising a boundary finding. The
B0 contract gate must execute a positive encoded-envelope/line-cap case as well
as the long-scalar negative case; this mistaken compact-output finding is withdrawn.

**DATA-F · Outward DTO arrays alias session-owned state.** In the first B0
candidate, `Snapshot`, `CaptureRecovery` and `Envelope` returned nested mutable
arrays that a caller could alter without a command, generation or accepted
revision. Sweep: every public return and async save request carrying source,
draft, recovery or base64 chunks. Derive: the session retains authority and
returns defensive images at every boundary. Prevent: B0's named
`Draft_ExternalRetargetMutation_PreservesOwnedTarget`,
`RecoveryAndEnvelope_CallerMutation_PreservesOwnedBytes`,
`Snapshot_CallerMutation_DoesNotChangeSession` and
`SaveRequest_AsyncBoundary_CapturesDefensiveImage` checks. These are contract
fixture assertions; production core tests must repeat the class.

**DATA-F production recurrence:** the first `SourceParse` retained a caller's
mutable `IReadOnlyList<Diagnostic>` and exposed it while `IsParsed` read its
changing count; a public constructor could also manufacture apparent success.
Sweep: source bytes, diagnostics, session snapshots and every returned view
that could carry authority. Derive: parser construction stays internal, bytes
and diagnostic collections are copied into immutable outward images, and
success requires an internal parsed definition rather than an empty list
alone. Prevent: production `Source_OutwardMutation_PreservesAuthority`,
`Source_DiagnosticsMutation_Refused` and
`Source_PublicConstructor_CannotForgeSuccess` pass in the isolated core
checkpoint. These are API ownership controls, not geometry acceptance.

**DATA-G · Retry semantics are not reconstructable from durable facts.** The
first B0 candidate lost Open/Apply operation IDs or their target-sensitive
payload binding at Reopen, allowing duplicate or conflicting use of an ID.
Sweep: Open, rail Apply, Undo/Redo, no-op and branch replay, before and after
save/reopen. Derive: every persisted transaction retains exactly the facts
needed to compare its ID, action and immutable payload; a rail Apply carries
its edit receipt even when geometry is unchanged. Prevent: Ruling 10's schema
plus `Open_Retry_ExactlyOnce`, `Reopen_OpenRetry_DurableExactlyOnce`,
`Reopen_ApplyRetry_DurableExactlyOnce`, `Reopen_OperationKindReuse_Refused`,
`Reopen_ApplyTargetReuse_Refused`, `Reopen_ApplyDraftReuse_Refused` and
`NoOp_Reopen_VolatileIdExpired`. The final oracle passed; no preserved
historical pre-fix execution is claimed.

**DATA-E recurrence · Alternate admission entry skips its proof binding.**
The first B0 candidate guarded Apply but could Open or Reopen a source with an
unrelated or unavailable geometry authority after hash/schema checks. Sweep:
every way a source becomes accepted or active, including Open, Apply, Undo,
Redo and Reopen. Derive: byte integrity and semantic hash are necessary but do
not establish geometric admission; each entry verifies an opaque certificate
bound to the exact candidate/evaluator or preserves the prior state with Not
assessed. Prevent: `Open_UnrelatedCertificate_Refused`,
`Reopen_UnknownGeometry_Refused` and `Reopen_UnrelatedCertificate_Refused`
in the B0 contract fixture, with production analogues required.

**DATA-H · Dirty state compares a disk image with reserialized state.** A
valid native file may use different harmless JSON whitespace from the
writer's normalized envelope. Comparing raw disk SHA with a reserialized
current image falsely marks it dirty; acknowledging an older async save can
also falsely clear a newer revision. Sweep: raw file conflict token, normalized
session image, captured save request and post-save current state. Derive: keep
the exact on-disk hash for external-conflict detection, but compare normalized
session images for dirty state and acknowledge only the captured image.
Prevent: `Reopen_DifferentWhitespace_Clean`,
`Save_LateAcknowledgement_NewerRevisionRemainsDirty` and
`SaveRequest_AsyncBoundary_CapturesDefensiveImage`; a future native store must
exercise the same split with real files.

**EVID-C · A partial worker stream is mistaken for final execution evidence.**
Coordinator initially interpreted an early Grok stream prefix as containing no tool use;
the closed 117-row stream contained a completed read and successful `pwd`. Sweep: final
stream hash, event counts, tool IDs, terminal updates, exact commands and actual files.
Derive: inspect a closed complete receipt and distinguish narration, dispatched calls and
completed operations. Prevent: `tools/coord-stream-summary.py` hashes the complete stream,
correlates calls/updates and checks required successful commands. The complete receipt
passes its `pwd` requirement; the partial prefix and missing-build requirement fail.
No successful read/shell probe is promoted to write/build or containment qualification.

**COORD-REGEN · Shared ledger target mistaken for the invoking checkout.**
`coord regen` reads the shared primary registry and debt correctly, but its dispatcher
passed the primary path to the generator, changing primary `docs/audit/audit-data.js`
while leaving the linked author's derived file stale. Sweep: every coord command that
combines a shared registry/ledger root with checkout-local file effects. Derive: keep
`repo_root()` as the shared state root and pass `checkout_top(os.getcwd())` only to
the generator target; fail closed when the invoking checkout is unknown. Prevent:
`tools/verify-coord-regen-worktree.py` invokes the real CLI in a temporary primary and
linked Git worktree. Its reverted-dispatch RED case changes primary only; the fixed
GREEN case changes linked only and clears shared debt. The primary was restored and
both checkout statuses read back. No global `repo_root()` change is authorized by
this class.

**UI-N / TEST-A recurrence · A helper-level oracle bypasses the failing caller.**
The first regen regression called `cmd_regen(store, linked)` directly; that passed even
with the faulty dispatcher because the helper already honored its second argument.
Sweep: the public CLI entry point, dispatcher, helper and output tree for controls
whose stated failure arises at a boundary. Derive: inject or revert the actual faulty
call site and assert the wrong side effect before the fix, then invoke the same public
entry point after the fix. Prevent: the argument-free `verify-coord-regen-worktree.py`
is auto-discovered by `run-verify-gates.py`; it proves RED with only the dispatch line
reverted and GREEN in the current CLI. A direct-helper test alone cannot certify the
worktree routing behavior.

**TEST-A recurrence · A frozen consumer compiles against a different DLL than
the intended snapshot.** Root's first corrected viewport sampler project
resolved an older adapter assembly through MSBuild candidate-file probing
ahead of its stated `HintPath`; the missing `InteriorEta` compile error was a
review harness binding failure, not a product regression. The earlier
fixed-sampler RED still applied but was re-attributed to the actual frozen
controller DLL. Sweep: all isolated .NET consumers that copy app assemblies
or rely on `HintPath`. Derive: turn off default item discovery in the scratch
consumer and compare each runtime assembly SHA with a frozen manifest before
execution. Prevent: the always-read C contract requires that manifest for
independent binary review; root's corrected sampler retained the SHA-bound
assembly manifest and obtained the same-edit GREEN for all eight editable
targets. A passing consumer with only the top-level DLL fingerprint does not
close this class.

**PACK-I · Generated links are relative to the input root instead of their destination.**
Security/privacy rollups embedded under `docs/security/` contained `design/...` links,
which resolved below the wrong directory. Sweep: both rollup tables and the shared link
emitter. Derive: the scan root and output link base are distinct. Prevent:
`docs-graph.py rollup --relative-to docs/security` computes links for the destination;
the default docs-root behavior is retained. `tools/check-rollup-links.py`, wired into
`tools/check-docs.py`, was observed RED before the option existed and GREEN for default
and nested output directories, checking resolution to an actual source file.

**COORD-ENV · One-command environment assignment does not identify later mutations.**
Root scoped `AGENT_SESSION` to an audit command, then committed later in the same shell
without exporting it. The commit hook explicitly reported advisory/no identity; that
commit is not claimed as enforcing. Sweep: the eight committed paths were subsequently
checked with explicit identity and each returned structured `decision: allow`. Preventive
always-loaded rule: export the task identity in every mutating shell batch, or prefix
each Git mutation individually; inspect the hook result and never treat its advisory
exit zero as an ownership check. A post-commit check does not retroactively strengthen
the original commit-boundary evidence. B0's `cb73079e` commit repeated the
advisory/no-identity shape; Coordinator explicitly checked all twelve committed
paths under `cfd-contracts-author-20260923` afterward and observed twelve
`allow` decisions, again without a retrospective enforcement claim.
The R37 independent review checkpoint repeated the shape: its first commit
omitted `AGENT_SESSION`, so the hook was advisory. An attempted amend with the
identity set had no staged paths. Root then ran the supported ownership check
with explicit identity against all four committed paths and observed four
`allow` decisions. That readback bounds ownership but does not turn the first
commit into an enforced commit-boundary check. The same per-mutation identity
rule applies to review commits as to production commits.
The W1 independent review commit repeated this lapse: `AGENT_SESSION` was
omitted, so the hook was advisory. Root immediately checked all four committed
paths with the correct session while its claims were live; each returned
`allow`, then it released the claims. That is an ownership readback, not an
enforced original commit. A future review commit must prefix the actual
`git commit` process, not only the preceding audit or claim command.

Recurrence (M1.2a/M1.2b waves, 5 more): `coord-core.py precommit` prints
`"advisory: AGENT_SESSION is unset, so nothing was checked"` and exits 0 —
enforcing nothing — whenever the committing shell lacks that variable. Every
coordination brief already says "export `AGENT_SESSION` in EVERY shell call,
including `git commit`" — the same per-mutation identity rule recorded above —
and it still failed five more times across the M1.2a/M1.2b waves alone (U1a,
the Owner seat twice, G0 repair, the Coordinator once), on top of the five
occurrences already named here (Root, B0 `cb73079e`, R37, W1, R45 `fce9759`).
The prose mitigation is not a control: the committing shell is free to ignore
a sentence in a brief. **Control, proposed and not yet implemented** (pack
scripts under `docs/ai-forward-pack/scripts/` are vendored, not repo-owned —
an open "pack patch" item for the pack maintainers, not a local fix): change
`coord-core.py precommit` to FAIL (nonzero exit, blocking the commit) rather
than print an advisory line, whenever it is invoked inside a linked worktree
that a session has registered against (i.e., `coord worktree list`/the
session registry already knows this path) and `AGENT_SESSION` is unset in the
environment; it may remain advisory only in the primary checkout or an
unregistered tree. Until that patch lands, the only real control is the
Leader's post-hoc branch read (`git log`, `git status` against the track's
owned paths) — a readback, not a commit-boundary check.

**TOOL-PATCH · A replace operation is expressed as delete-plus-add in one patch.**
The first full parser patch asked `apply_patch` to delete and add the same
path in one transaction; the tool rejected it and changed no file. Sweep:
large rewrites within a leased file and any staged path after patch failure.
Derive: use one `Update File` operation (or bounded sequential updates), then
read back the intended path and status before compiling. Preventive
always-loaded procedure: on any patch error, check `git status --short` and
the file contents before retrying; never count a prepared patch as applied.
The parser's first build and tests were reported only after that readback.

**ENV-C · A declared build scratch is silently replaced by a host temp default.**
The first core gate used `tempfile.gettempdir()` at import, which resolved to
macOS `/var/folders/.../T` despite the approved task-specific `/tmp` plan.
Sweep: core gate and both joined .NET recount scripts; unrelated unique temp
directories without an exact-root promise are not mislabeled violations.
Derive: pass the scratch parent explicitly, make it unique per invocation,
resolve the macOS `/tmp`→`/private/tmp` alias, and assert the canonical parent
before launching a child. Prevent: `tools/verify-application-core.py` records
logical and canonical scratch, checks its parent, and records all six .NET
cache/temp paths and build outputs under that unique root on every normal run.
The Ruling 14 retry receipt
`/tmp/cfd-application-core-20260923-uj2qxazf/receipts/environment.json`
shows the corrected paths; its six observed owned PIDs ended quiescent. The
old task-named `/var/folders` scratch remains retained for review, not erased
as if it were unowned clutter.

**ENV-D · A skip-first-run switch does not disable every SDK first-run effect.**
The first .NET build printed a certificate-installation banner even with
`DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`; no new global certificate was proved,
and a matching PFX predates this session. Sweep: both joined .NET recount
scripts and the first-core verification gate. Derive: set Microsoft's
`DOTNET_GENERATE_ASPNET_CERTIFICATE=false` before invoking `dotnet`, retain
task-local CLI and NuGet caches, and inspect the actual command output rather
than inferring trust from a banner. Prevent: all three scripts now set that
variable; the Ruling 14 retry's environment receipt records it and its build
log contains no certificate/trust banner. No broad certificate clean or trust
change is a legitimate repair for this class.

**PROC-C · Agent interruption leaves an owned build child running.** The
built-in cancellation drill interrupted its active worker, but PID `70844`
survived until the Coordinator sent TERM to that exact observed PID and read
back absence. Sweep: every build/test runner and worktree handback. Derive:
track PID with start identity, stop dispatch on interruption, terminate only
verified owned children and read back quiescence; an interrupt API return is
not process proof. Prevent: the first-core gate writes process/environment
receipts and checks live descendants before success. Its post-launch observer
failure path reports descendant quiescence **Not assessed**, reaps the exact
`Popen` child, and stops the route. Windows fails closed before child launch
until a measured process-tree adapter exists. The [drill receipt](../coordination/application-cancel-drill.md)
retains the original survival/cleanup sequence.
The first Avalonia build is a sibling of this class: a package task launched
collector PID `22494` that outlived its failed compiler parent even with
`--disable-build-servers`. Sweep now includes dependency build tasks, not
only test runners. The pinned package documents process-local
`AVALONIA_TELEMETRY_OPTOUT=1`; the Ruling 24 measured retry recorded that
setting in the child environment and observed no collector in its sampled
process group, then verified the group empty. Prevent: the C gate keeps the
opt-out and exact PID/start/descendant sampling on every Avalonia build or
publish, and stops on an observed collector or override. Sampled absence is
not proof of zero prior network effect or a universal no-child guarantee.

**EVID-TZ · A local timestamp is given a UTC suffix.** A first read-only
`stat -t ...Z` printed the PFX's Pacific local clock while labeling it `Z`.
Sweep: evidence commands that attach `Z` to host-formatted timestamps.
Derive: set `TZ=UTC` on the command or retain an explicit numeric offset;
never add a UTC label after formatting. Preventive always-loaded command
pattern: `TZ=UTC stat -f '%Sm' -t '%Y-%m-%dT%H:%M:%SZ' <path>`. The corrected
readback was `2026-05-05T18:32:31Z`, before this task; the first mislabeled
output is not reused as UTC evidence.

**NUM-G · A secondary numeric parameter bypasses the token resource bound.**
The first production `DecimalSi.Parse(token, int decimalScale)` checked the
token's effective exponent, then added an arbitrary public `decimalScale`
before `BigInteger.Pow`; a small token with an extreme caller scale could
allocate without bound. Sweep: production `Identity.cs` and the B0 fixture's
same helper shape. Derive: grammar-supported length and area unit exponents
are a closed set `0, -2, -3, -4, -6`; reject any other scale **before** token
scanning or exponent construction. Prevent: production
`Decimal_UnsupportedScale_RefusesBeforeScaling` and extreme-int boundary tests
in `IdentityTests.cs`. The +1-scale case was observed failing before the guard
and passing after it; deliberately running `int.MaxValue` against the unsafe
version would defeat the resource control and is not claimed. The B0 source
remains a design fixture, not a production numeric API, and retains this
residual sibling pending any separately scoped spike maintenance.

**LEX-D · End-of-line anchor mistaken for full-token acceptance.** .NET regex
`$` can match before a final newline, so the first numeric helper could accept
`1\n` as one token. Sweep: production numeric lexer and B0 fixture token,
integer, hash and UUID regexes using terminal `$`; parser admission must
check complete spans rather than trust a prefix. Derive: use `\A...\z` or
check exact match length for a single token. Prevent: production
`Decimal_TrailingNewline_RefusesNonToken` was observed RED with `$` and GREEN with
`\z`; whole-source parser tests must retain the same byte-span boundary.
The B0 fixture's remaining `$` forms are recorded as design-only residuals,
not promoted to a production admission claim.

**LEX-E · A synthetic end marker is forgeable source text.** The first whole-
source parser used a token spelling `EOF` and `Expect("EOF")` without proving
the reader reached the actual final token index. A user identifier `EOF`
could end parsing early and hide trailing text. Sweep: foil, standalone
section and every alternate root production. Derive: success requires the
structural end sentinel **and** complete token consumption, never a word
equality alone. Prevent: production `Parse_FoilSpoofedEof_RejectsTail` and
`Parse_SectionSpoofedEof_RejectsTail` were observed RED before the index
check and GREEN afterward; the independent frozen-DLL consumer also checked
the spoofed-tail boundary.

**GRAMMAR-B · A shared helper admits its caller's forbidden supergrammar.**
`ReadProfile` accepted asset references when called by standalone section,
whose normative production permits profile body only. Sweep: shared profile,
lock, assertion and assignment readers at each root grammar entry. Derive:
pass the root production's allowed variant explicitly and reject a forbidden
variant in the syntactic phase, even if the shared helper can parse it for
another caller. Prevent: `Parse_StandaloneAsset_IsSyntaxError` was observed
RED then GREEN. `Parse_OneAssignment_ReportsSyntax` likewise makes a missing
required second assignment a syntax error; root independently reproduced
and then closed that named finding against frozen DLLs. The parser's full
language conformance remains a separate gate.

**DIAG-A · A generic parse failure erases actionable context.** The first
parser emitted null entity and generic reason/recovery for every failure.
Sweep: curve count/order, missing profile/asset, lock and assertion failures.
Derive: carry the failing curve or reference identity and the specific
required count/order/action into stable diagnostic fields while preserving
the original source span and phase. Prevent: production
`Diagnostic_CurveError_NamesCurveAndRequirement` and
`Diagnostic_MissingReference_NamesTarget` were observed RED before context
propagation and GREEN afterward. Uncovered diagnostic families remain
explicitly open; two named examples do not clear the full diagnostic contract.

**TEST-SPAN · A diagnostic oracle guesses the failure token.** An initial
missing-unit case expected the `evaluator` keyword. The parser consumed that
word as the prospective unit and correctly stopped at the following quoted
evaluator value. Sweep: mixed syntax/lexical cases where a missing token lets
the next token fill its slot. Derive the expected span by tracing the frozen
grammar and checking the exact source slice, rather than weakening the span
assertion after a mismatch. Prevent: `Ruling15_MissingUnit_PreventsOverflowBinding`
checks code, phase and the quoted token span; its first wrong-oracle receipt
`ac71hlaw` and corrected 63-case receipt `83ry315v` remain retained.

**CAP-SEAT · An optional review silently exceeds the agreed active-agent cap.**
During serial core work, root activated the Owner for an optional math review
while root, Coordinator and core author already occupied the three active
execution seats. Root stopped that review without a new writer or process.
Sweep: optional review activation, worker resume, and replacement after a
checkpoint. Derive: count actual active team members with `list_agents`
immediately before activation; schedule an optional reviewer only when a seat
is free, or explicitly replace a paused active seat. Prevent: the Coordinator
records the observed count and cap in the dispatch checkpoint, and refuses a
fourth active execution turn. The Owner review is deferred to a seat change;
its pending finding is not treated as already delivered or cleared.

**GRAPH-REG · Generic graph propagation crosses an exclusive register writer.**
`docs-graph.py flag --changed coordination-application-build` included the
inbound `rulings` artifact and added review-suggested frontmatter to
`docs/notes/rulings.md`, whose writer is `coord decide rule`. Sweep: V16 inbound
neighbors of coordination changes and other register-class targets. Derive:
metadata provenance does not override an exclusive register write path.
Prevent: the always-read coordination plan requires restoring only that
generated flag, deriving the index again, and checking the ruling-register
diff is empty before commit. The current flag was removed; no ruling prose
or numbered decision changed. A future graph-tool class-aware exclusion may
replace this local join control after separate review.

**ORACLE-X · A reviewer equates a physical station with its spline parameter.**
In the independent twist-collision calculation, I first used `eta=0.203125`
as the cubic span parameter and reported CV2 weight `9633/32768`. The authored
abscissa is nonuniform: its first span reaches that eta at local `u=1/2`, so
the correct weight is `3/8`. The initial angle bits were withdrawn before a
technical ruling; this was a reviewer-oracle error, not a product regression.
Sweep: section, twist, rail and placed-point oracles that evaluate a B-spline
at a physical x/eta. Derive: solve or prove `x(u)=requested position` before
using basis weights, then compare exact/interval outputs. Prevent: the
always-read B packet requires that inverse-abscissa check, and
root's retained `exact-oracle.py` plus nonlinear-x section consumer provide
the corrected named evidence. Matching a qualitative outcome from a wrong
parameter is not counted as a valid oracle.

**IDENT-CV · A derived-unit transform erases an authored distinction before identity.**
The `/1` twist hasher converted individual degree controls to rounded radians;
the adjacent binary64 degree values `1.791` and `1.7910000000000001`
collapsed to one Surface hash although degree-curve-then-convert evaluation
produced different placed coordinates. Sweep semantic hashes, cache keys and
certificate bindings that canonicalize a derived representation instead of
the inputs defining its evaluator. Derive identity from the exact defining
degree CVs under an explicit evaluator version; retain source SHA separately.
Prevent: FoilDSL DSL-19/20 and the B0 recount's four required Ruling 17 checks
exercise the collision and `/1` refusal. Production `/2` hash, native history
and no-adoption controls remain an open B gate; a green B0 fixture alone does
not close the class in the application.

**CERT-FEAS · A shape certificate omits deterministic query executability.**
The frozen `/1` evaluator certified a foil with constant `1e-300`-degree
twist, yet a subsequent `PointAt` exhausted its rational arithmetic cap and
returned Not assessed. Sweep certification preconditions against every public
finite-binary64 query path, inverse, trigonometric range reduction, rounding
and result conversion; a sampled grid cannot quantify the full domain.
Derive a whole-domain bound tied to actual operations and caps, or refuse
before certification. Prevent: Owner Ruling 18 is an always-read B admission
floor; a named tiny-angle counterexample plus an inspectable all-query bound
witness are required of the production B proof. This control is **open** until
the executable `/2` gate and independent science review pass.

**STORE-ALIAS · A lock key follows a path spelling rather than a directory entry.**
On the measured Mac volume, case-equivalent target names could acquire
different raw-spelling overwrite claims for the same file. Sweep case,
Unicode and parent-path aliases plus noncooperating-writer limits across
filesystem publication paths. Derive a single fixed reserved claim relative
to the held actual parent directory, with owned cleanup before final
directory durability and no CAS claim. Prevent: Ruling 19's fixed-claim
contract and production `Store_EquivalentCaseAlias_CannotAcquireSecondWriterClaim`
plus root's 23-assertion frozen store composition probe cover the observed
Mac recurrence. Windows and final integrated store acceptance remain open.

**CO-UI · A native adapter packet names UI outcomes but omits its review workflow.**
The first provisional C packet required keyboard, accessibility and token
proof, yet did not bind the author to `$implement` and the triggered
`$ui-design` review contract or its companion lenses. Sweep: native adapter
assignments that mention a prior mockup or design tokens as if those alone
review the running interface. Derive: a worker packet for a user-facing native
surface must name the implementation and UI review workflows, native harness
states, independent accessibility veto, and browser-only checks that are
inapplicable. Prevent: the always-read C launch packet carries those explicit
conditions; its independent pre-dispatch review checks them against the
actual compiled brief before any adapter lease is issued.
**CO-UI recurrence · A native window diagnostic leaves the supported UI
inspection surface.** After an Avalonia `Window.Opened` event and CUA
`cgWindowNotFound`, the author made one direct read-only CoreGraphics window
query (two onscreen same-bundle windows) and attempted a System Events count
(assistive access denied) before the CUA-only tool boundary was recalled. No
file/UI mutation or AX proof followed. Sweep: all native UI visibility,
accessibility, keyboard and screenshot observations; process state, stdout,
and application-internal lifecycle instrumentation remain distinct allowed
diagnostics. Derive: a window count or framework callback cannot certify the
user-visible or accessible surface, and a denied alternate inspection route
is not an invitation to retry. Prevent: the always-read C packet now names
`cua_repl` as the UI observation path, forbids direct external UI inspection
for worker proof, and reserves independent root CUA readback as the rendered
gate. The retained CoreGraphics result is diagnostic only, while CUA window
binding remains open.

**PLAT-A recurrence · Repository tools inherit host text defaults.** The integrated
pack gate found text writes without LF selection and printing CLIs without a UTF-8
console guard, including root's new rollup regression. Sweep: seven project scripts,
their text-read siblings, and the Coordinator-owned spike/recount scripts. Derive:
repository text is UTF-8/LF; console encoding must not depend on a Windows code page.
Prevent: explicit read/write encodings and LF writes, plus the pack's guarded stream
reconfiguration. `verify-portable-text-io.py --root .` reported ten findings before
root's fixes and passed as a standalone gate afterward. The Coordinator fixed
subprocess encoding and its newly joined scripts; the integrated gate then passed
10/10 checks on the joined branch. The initial root diagnostic batch continued after the failing command, so its
final shell exit is not claimed as the gate result; standalone checks preserve it.

**PLAT-A handoff recurrence · A new tool bypasses an applicable repository gate.**
The W0 author ran local documentation and receipt controls, but omitted the
existing portable-text gate. The first integrated conductor run then refused
`tools/qualify-windows-runtime.py`: four JSON writes had host-default newlines
and its printing entry point lacked the UTF-8 console guard. Root independently
reproduced all five findings. Ruling 42's one-file correction passed the
portable-text and subprocess-UTF8 gates, 35 existing refusal controls, a new
help-exit control, and the corrected integrated 11/11 gate. The frozen old
native receipt remains bound to the old source. Prevent: a tooling handoff
must attach actual `verify-portable-text-io.py` and
`verify-subprocess-utf8.py` exit/output receipts before its author declares
ready; `check-docs.py` is not their substitute. The W0 route packet carries
this pre-handoff rule.
*2026-10-09 (Ruling 183, GATE-AFTER-FREEZE).* The same shapes recurred in `tools/check-windows-runner.py`: two text
writes without `newline`, and a printing entry point without the stdio guard. This time the gate was not skipped; it
ran **after** the PC owner's exact-hash freeze. A green review therefore bound bytes the gates then refused, and the
repair cap fired on gate-shaped work. The W0 pre-handoff rule never reached the Ruling 182 runner route, and the Mac's
16:32Z gate list named the gates without their order.

*Control:* in any PC track that changes `tools/`, `run-verify-gates.py` and `check-docs.py` run green, with output
retained, **before** the self-test freeze and before any exact-hash review. The review receipt cites both outputs; a
reviewer refuses a hash review without them. The Mac states gate lists in order: gates, then freeze, then review.
Status: prose rule in Ruling 183 and the route text, a help and not the control. The mechanical form stands since 2026-12-29
(Ruling 402, D1): each command of `gates` in `docs/coordination/join.json` also stands in `checks`, before the ring, and
`test_each_gate_also_runs_before_the_first_ring` in `tests/test_wave3_repo_gates.py` fails when one does not. Controlled.
*2026-10-11 (PR #31 join, GATE-AFTER-FREEZE recurrence).* The PC added `tools/check-powershell-exit-code.py` and pushed it through review without `run-verify-gates.py`. The leader's join stopped at step 8: `verify-portable-text-io.py` found no stdio reconfigure guard. The leader added the guard on top of the merge. The PC's own gate list (check-docs, proof-PII, manifests) passed, so the order rule held but the gate set was short. *Derive:* a PC track that changes `tools/` runs `run-verify-gates.py` itself, not only check-docs. *Control:* still the pending mechanical form (a receipt check requiring the run-verify-gates output).
*2026-12-29 (join of GV r3b part B, GATE-AFTER-FREEZE, third instance).* A branch that changed two tools reached its join without a run
of `run-verify-gates.py`. The join stopped at step 8, when the merge `d8333b01`, the ring and the join commit were already on the local
`main`. `verify-portable-text-io.py` refused `tools/check-docs.py:184` (a text write with no `newline`), and `verify-subprocess-utf8.py`
refused `tools/check-proof-pii.py:305` (text mode with no encoding). Repair `81a2982e`, recovery `dfa67db0`. *Derive:* the gates were the
last step of the join, so every red came after the work that it should have stopped. A track also runs the set before it returns; that is
a help, and prose had failed twice. *Control:* the entry in `checks`, which runs at step 4 before the ring, and the test named above.
*2026-10-09 (WIG join, GATE-BEFORE-ADD).* A third ordering shape: the gate ran before the freeze, but before `git add`.
- Track WIG ran check-docs green, then committed a new `tools/check-wsl-inline.py`.
- `check-proof-pii.py` reads tracked files only (`git ls-files`), so it never saw the new file. Its fixture, a WSL home path with a one-letter account,
  reads as a real account name.
- The leader's join (step 4) failed on it. The leader changed the fixture to `<name>` on top of the merge, and both gates
  then passed.

*Derive:* a track stages its files (`git add -A`) before its final gate run, so gates that read the index see new
files. *Control:* the briefs' common rule now says "stage, then gates, then commit"; mechanical form pending.
*Status: controlled (2026-10-09, track GBA).* The working-tree gates `check-proof-pii.py`, `check-wsl-inline.py` and
`check-notices.py` list files through `tools/gate_files.py` (`git ls-files` plus `--others --exclude-standard`), so a
new unstaged file is judged. Each `--self-test` plants an untracked offender in a temp repo. `check-merge-bindings.py`,
`check-capture-manifests.py` and `check-foildsl-spec-sync.py` judge committed blobs by design and keep HEAD. Proof:
`docs/proof/gba/red-first.md`.

**READINESS-UNLOCKED · Readiness measures frame budgets while a track's ring runs.**
On 2026-10-09 readiness for the PR #24 join was RED: `Readiness_OrbitFrameP95Under33Ms` measured 45.26 ms against 33 ms at
load 16.99. Its load gate is 24, so the measurement counted. Track CBS was running `tools/run-tests.sh` at the time. A
re-run with no track running gave 16.30 ms (GREEN). `tools/run-suite.sh` and the rings take `tools/ring-lock.sh`, but
`tools/run-readiness.py` does not (no `ring-lock` reference), so the leader's readiness and a track's ring share the CPU.

**Class → sweep → derive → prevent:**
- *Signature:* a performance gate run without the lock that serializes the other heavy runs on the host.
- *Sweep:* the readiness frame and cost gates (`Readiness_*`, C-2/C-3/C-5 cost caps). Track rings take the lock. The
  load gate (24 on 16 cores) admits a load from one concurrent ring.
- *Derive:* readiness holds the ring lock exclusively while its Desktop and Analysis parts run; a track ring waits.
- *Prevent:* `tools/run-readiness.py` takes every slot of `tools/ring-lock.sh` (exclusive mode, `--acquire-all`) for the
  whole ring, after announcing it in `exclusive-wanted` so new track rings stop taking freed slots. It prints the holders
  (pid and command) and the measured wait, records `ringWaitSeconds` in the receipt, and past 600 s
  (`CFD_READINESS_LOCK_WAIT_SECONDS`; two holders at 60 s ring or 120 s suite budgets, so 600 s means a hung holder) exits 4,
  `BLOCKED (ring busy)`, with no receipt. Status: controlled (`python3 tools/run-readiness.py --self-test`, case group
  `ring_lock_cases`, plus `tools/ring-lock.sh --self-test` cases 6-8; ring: on demand, not yet in check-docs, about 25 s). Proof: `docs/proof/rlk/`.
  Residual: the lock is a bash script, so Windows readiness runs unlocked; the PC runs no concurrent track rings.

*2026-10-09 recurrence, Windows runner preparation:* the runner's reviewed checker
omitted LF settings on two temporary AST writes and the printing-entry console
guard. The existing text-mode-hash and portable-text gates rejected it. Sweep:
all text writes and the main entry in that checker; only those three omissions.
Derive: portable temporary text and console output are required even when policy
and native runtime fixtures pass. Prevent: the existing gates remain required,
without an allowlist; the R183 one-file correction retained original red captures,
then direct portable, configured verify, docs, and expanded qualification exit-0
captures before independent owner PASS (`docs/proof/wri-r182-runner/receipt.md`).

**TEST-ENTRY · A test intercepts process exit and runs unintended work.** A
local legacy-console probe replaced `sys.exit` while invoking `--help` on the
W0 qualifier. Argparse's intended exit was suppressed, so `main` continued
into a task-local macOS build/refusal. That run exited with 26 Windows-native
cases Not assessed and did not dispatch or qualify Windows. The fixed control
executes the CLI in a bounded child, requires exit 0 and help output, and
rejects qualification output. Future entry-point tests must preserve normal
exit semantics or isolate the process; they must not monkey-patch `sys.exit`
then infer `--help` was harmless. The unintended run and correction are
retained in the R42 author audit.

**TEST-FIXTURE-ALIAS · A shared negative fixture hides a missing identity
guard.** In the R41 visible-presentation synthetic assessor, the first
envelope-identity mutant survived: the fixture reused one mutable identity
object for the envelope and frame records, so changing the envelope also
changed every frame. A separate frame guard then rejected the receipt, hiding
the removed envelope guard. The author changed each frame identity to an
independent deep copy, added four frame-only mismatch cases, and reran the
same four wrong-result mutants. Final synthetic controls were 50/50 and all
four mutants exited 1, including the formerly surviving envelope mutant.
Prevent: a validator with multiple independently required identity surfaces
must construct independent fixture values and mutate each surface alone.
The permanent R41 controls exercise envelope and frame mismatch separately;
future single-object fixture reuse must fail a boundary-specific mutant.
This is synthetic oracle evidence only; native capture and visible timing
remain Not assessed.

**API-ACCESS · Generated SDK documentation is mistaken for a callable client API.**
The installed Avalonia 11.3.14 XML documented `TopLevel.Renderer` and
`IRendererWithCompositor.Compositor`, but the exact Desktop compile rejected the
route (`CS0103`/`CS0122`): the documented types were not accessible to this
application. Sweep the proposed rendering chain through the installed public
signatures and an actual consumer compile before basing a timing contract on it.
Derive: XML presence proves documentation, not public accessibility. Prevent:
the always-loaded check-before-use rule requires an actual Desktop consumer
build against the adopted public route before relying on an SDK symbol. The
retained R29 internal-route compile RED and public
`ElementComposition.GetElementVisual(viewport)?.Compositor` compile GREEN show
that control firing once; those historical receipts are not a future gate by
themselves. No generated-XML claim alone clears the native render endpoint or
presentation gate.

**API-TYPE · A reflected SDK property is assigned an inferred runtime type.**
The R34 focus-placement test read public Avalonia composition properties by
reflection and demanded `System.Numerics.Vector2` for `Size`. The installed
Avalonia 11.3.14 getter returns `Avalonia.Vector`; the test rejected all four
tab-focus rows before checking placement. The same wrong-family assumption
affected `AnchorPoint`, `Offset`, `Scale` and `CenterPoint`. Sweep every public
property used by a reflected SDK probe for its exact installed getter type,
including reviewer assertions. Derive: successful compilation of a generic
reflection helper does not establish the runtime property contract. Prevent:
use direct typed public getters in the Desktop consumer; retain reflection
only for the two nonpublic adorner-link fields with exact type/version refusal.
The R35 compiler-negative deliberately assigning public `Size` to
`System.Numerics.Vector2` must fail with `CS0029`, while the restored typed
consumer must compile. The author and independent reviewer both missed the
type before R34; the compiler control applies to both paths.

**EVID-RENDER · A prior render marker can impersonate completion of new work.**
The first runtime spike compared the frame object by reference without resetting
a render epoch. A previous draw of the same accepted frame could satisfy that
comparison even if the requested Refresh had not drawn. Sweep every timing
endpoint for a fresh event serial, the exact target revision/frame, source-bound
operation and draft generation, and for a later state change before completion.
Derive: identity equality is necessary but not evidence that work happened
*after* the operation began. Prevent: `NativeRenderCorrelation.Fresh` requires a
strictly greater render serial plus matching revision/frame;
`NativeRenderCorrelation.SameState` separately checks draft generation. The
targeted negative checks reject an unchanged serial, a wrong revision, a prior
frame and a stale draft generation. The native-app control observed a new edit metric,
an injected delayed Preview, Cancel, and a superseded Preview; a separate
timeout control retained `not_assessed` after late publication. These are
batch-cycle diagnostics, not display-presentation proof. Final C source and
native UI review remain open.

**EVID-ENDPOINT · A framework callback is promoted beyond what it observes.**
Avalonia's compositor `Rendered` callback can complete after a render cycle
that returned early because the render interface was not ready, or after a
caught rendering failure. Sweep the start and stop of each cold, edit, Preview
and Cancel metric through interim status, target Render invocation, compositor
batch and actual display. Derive: a successful batch callback does not prove a
successful draw or pixels presented to the user; CUA call duration is not an
application metric either. Prevent: the R29 normal-path metric names its
endpoint `fresh_target_batch_cycle_not_presentation`, reports timeout and
supersession as `not_assessed`, and omits source/hash fields from emitted facts.
The targeted serialization check rejects source/hash keys after an early
candidate emitted a source-hash prefix. Root independently verified the
known-delay and timeout controls, while actual visible 5-second/100 ms/250 ms
acceptance stays Not assessed pending a supported presentation measurement.

## FoilDSL boundary sweep — 2026-09-22

**PACK-H · Additive hook refresh duplicates a logical callback.** Revision 92 changed the
managed Python launcher, so command-string union retained both old and new callbacks.
Sweep: every Claude lifecycle event and matcher, including read/prompt/session hooks.
Derive: callback identity is event + matcher + managed script, not launcher bytes.
Prevent: `tools/check-pack-hooks.py`, invoked by `tools/check-docs.py`, was observed RED
on four duplicate targets before removing the four obsolete entries. It refuses an
empty inspected set. Project-owned hooks and settings remain untouched. Pack-source
upstream repair is separate from this consumer-side control.

**GEO-R · An independently presented control has a coupled authority.** User correction: moving
LE carried TE because the record stored LE plus chord. Sweep: both pointer maps, keyboard/numeric
editors, cage, seeds, source grammar/identity/examples, preview/history, station/area/analysis readers.
Derive: author the two absolute rails independently; chord is TE−LE. Per-index compensation is invalid
when the rails' abscissae/knots differ. Prevent: `tools/check-independent-edges.mjs` (observed RED at
1.602926 mm unwanted TE motion) asserts opposite controls, 401 samples and rendered path unchanged
for unequal six/nine-CV bases, both-coordinate pointer moves, keyboard/source/numeric editing and
history. It also rejects positive-ordinate TE curves that cross LE. Native/full geometry certification
remains separate. Rename sweeps must distinguish authored channel identifiers from physical units
and brief targets: the unchanged source/CAD regressions caught a chord-target rename and sorted
test-identifier mismatch before handoff; the v5 oracle remains an archived-contract regression.

**DATA-D · A projection omits part of its source.** Class: a fitted spline is carried as points
while its reader uses a stale knot vector. Sweep: upper/lower fitting, section editor, source
serialization, skin, cage, residual and undo snapshots. Derive: every spline record carries degree,
points and its own knots; every reader consumes that record. Prevent: `tools/check-foildsl.mjs`
asserts knot cardinality, source/record round-trip and a profile edit reaching the 3D reader;
the preserved CAD oracle recomputes residuals from the same curve operands. Archived v5 is unchanged.

**DATA-E · One authoring route bypasses acceptance.** Class: visual Apply could accept negative
chord that the text validator rejects; re-seeding could emit near-endpoint floats outside the exact
language contract. Sweep: master/section Apply, source Apply, recipe seeds, station edits and locks.
Derive: shared pre-acceptance validation, one draft, and explicit normalization only at recipe conversion.
Prevent: the source oracle rejects negative visual Apply without changing revision, rejects competing
writers, round-trips both recipe generators, and checks malformed/version/reference/resource boundaries.

**EVID-A/UI-M recurrence:** read-only preview erased residual evidence, and undo restored geometry
without that evidence. Sweep: preview save/restore and both history directions. Derive: restore complete
accepted state, including evidence, or say not recorded. Prevent: the source-preview preservation
assertion and existing CAD residual oracle both run on v6. **UI-L/UI-H2 recurrence:** source preview
microtext and source chrome consumed the reflow editor; fifteen layout/theme cells now assert readable
editor height, target/contrast floors and no window scroll, with independent screenshot inspection.

**SPEC-A recurrence:** reused acceptance IDs made cross-specification evidence ambiguous. Product
criteria now use SRC and language criteria DSL; rendered-spec checks count actual source IDs and
blocks. **NG protocol correction:** an assumed pack graph node did not exist locally; graph inventory
rejected the dangling link before derivation. The control is the existing whole-graph validator,
not an invented local knowledge node. Measured normalizations and bounded prototype limitations
remain disclosed in the review hub; no full-language or scientific conformance claim follows.

**NG-LOCAL recurrence · A local path or subcommand is constructed before inventory.**
During the R17 companion handoff, three read-only attempts named absent
`verify-application-contracts.py`, `specify/reference/flow.md`, and
`coord leader show`; each failed before a write. The installed inventory instead
contains `recount-application-contracts.py`, the inline `specify` flow, and
`coord leader who`. Sweep unknown local files, skill references and custom CLI
subcommands in coordination packets. Derive: first inventory with `rg --files`
or read the actual skill/script dispatcher, then call the discovered path or
advertised subcommand. A guessed `--help` on a custom script is not presumed
read-only until its dispatch is inspected. Prevent: the always-read R17
companion packet requires this inventory gate before its recount/render/mockup
commands; dependent reads are sequential after inventory, not batched with it.

**CO-LEASE · A source-review lease is reclaimed before the downstream merge ends.**
The R17 companion was accepted and joined into coordination, but the root
reviewer reclaimed `docs/reviews/application-core.md` while that same committed
file still had to merge into the clean core worker tree. The core commit hook
refused the staged merge. Root released only that path, and the author resumed
without a bypass. Sweep multi-tree handoffs where a reviewed source branch has
more than one destination, including generated index and audit joins. Derive:
lease lifetime follows the last downstream integration fence, not the source
author's commit or the first join. Prevent: the always-read companion packet
requires the coordinator to name every destination, check `coord check` before
each destination commit, and notify the reviewer to reclaim only after the
final clean destination HEAD and conductor gate receipt. The refusal remains a
valid control observation, not a product failure.

**CO-LEASE recurrence · A pre-join inbound inventory misses a post-join neighbor.**
During the M1 scope V16 sweep, the Coordinator claimed the inbound file list
computed before joining the attachment investigation. The official `flag`
operation then wrote that newly joined investigation's frontmatter without an
advance exact-file claim. No conflicting lease existed; the Coordinator noticed
the changed path, claimed it, and re-enumerated the full inbound set before the
next mutation. Derive: a graph inventory is valid only for the current joined
tree, not for its pre-merge parent. Prevent: the always-read coordination plan
requires a fresh `docs-graph.py` inbound inventory and exact `coord check`/
claims **after every join** and immediately before a flag sweep. Stop before
the first mutation if any new neighbor is unclaimed; restore only the generated
register frontmatter delta when `rulings` is inbound.

**CO-EXIT · A dependent join step runs after its prerequisite fails.** The core
handoff initially batched `git commit --no-edit` and conductor continuation;
the commit was refused by the live review lease, but the conductor still ran
recounts and appended an audit entry before its own commit refusal. No hook was
bypassed; the author retained both raw attempts and checked exact child-process
quiescence. Sweep merge, audit, recount, release and launch command groups where
a later mutation depends on a prior exit and state. Derive: a successful probe
or recount does not imply the merge commit exists. Prevent: the companion packet
requires separate tool boundaries and explicit exit, `HEAD`, `MERGE_HEAD`,
staged-path and owned-child readback before continuation; an interrupted join
cannot be labelled complete from its partial gate output.

**CO-ARTIFACT · A task-local package cache is mistaken for task-local build outputs.**
The first C `dotnet run` calls bound NuGet, CLI home and TMPDIR to unique
scratch, but default MSBuild `bin/obj` still appeared in five projects under
the isolated source tree. Ruling 21's path-drift stop fired; the 150 files
were inventoried and preserved. Sweep every build, restore, publish and test
entry point, including transitive project references and implicit rebuilds.
Derive: environment cache variables do not relocate MSBuild output or
intermediate paths. Prevent: the always-read C packet requires the accepted
`--artifacts-path` per-project layout, all six local cache/temp roots and a
gate assertion that no new source-tree `bin/obj` or outside-root assets appear.
The one Ruling 23 corrected build produced four distinct project outputs under
fresh task scratch while preserving the first files; the full adapter gate
must make this recurrence control executable before C handback.

**NG-LOCAL recurrence:** this C worker first attempted an absent `coord.py`
path before using installed `coord-core.py`; a Coordinator read-only command
also used a shell glob for nonexistent `*log` filenames and failed before
inspection. Root had likewise guessed a nonexisting ADR path before `rg`
inventory. During this Ruling 24 handoff, Coordinator also guessed unsupported
`claim list` and `precommit --json` forms before reading the advertised CLI;
both failed before writes. The existing inventory-first control applies:
list exact paths or inspect script dispatch before constructing a command,
and read returned receipt paths rather than guessing suffixes. The C launch
brief now names `coord-core.py` and exact receipt paths; failed guesses remain
recorded so a future gate cannot call them verified.
At final C handoff, the author also used `for path in ...` in zsh: lowercase
`path` is tied to `PATH`, so the loop body could not find `python3`. No repo or
external write occurred, and the author reran with `artifact_file`. Sweep
task-local shell variable names used around executable lookup. The always-read
CT26/no-guessing control now names this tied-variable hazard: use a task-specific
name, then check the executable resolves before a mutating loop.
During visible-presentation source review, a web text rendering of pinned
Avalonia source omitted blank lines and made the comment/initializer appear
four lines earlier than the immutable file. The Reviewer sent a correction,
then `nl -ba` on the pinned downloaded bytes confirmed the author's original
line references. The source-content finding was valid, but the line-number
objection was wrong. For exact line citations, inspect the pinned raw bytes
with a physical line-number tool; a rendered web view's line positions are
not the file's line numbers. This is a reviewer NG-local correction, not an
author defect.

**CO-DECISION-VIS · A new ruling is assumed visible in an older isolated worktree.**
Ruling 23 was recorded after the C worktree fork, so that tree's local
`docs/notes/rulings.md` did not yet contain it. The Coordinator detected this
before the worker's corrected attempt and supplied the canonical Coordinator
tree path read-only. Sweep every post-fork ruling and contract amendment before
asking a paused worker to resume. Prevent: the resume packet explicitly names
the ruling's current absolute path and verified request ID, or joins the
reviewed decision before source work; a local stale copy cannot silently act
as current authority.

**CO-LEADER · A live review wait outlasts the conductor designation.**
While R36–R37 review continued, the Coordinator missed the prescribed renewal
interval; epoch 10 expired before a later `leader renew`. No join ran during
the lapse. Sweep long review and agent waits for elapsed designation time,
not just the next planned merge. Derive: a lease held at the start of a wait
does not remain authority at its end. Prevent: read `leader who` and renew
within its 100-second cadence while work continues. The conductor's epoch
fence rejects unread or lower epochs but does **not** establish a live
designation for an expired same-epoch invocation. The project precondition
is a supported `leader renew` followed immediately by `leader who --json`
showing the expected holder, live state and epoch before every conductor
mutation; preserve that readback. After the quiet period, the
supported `leader reclaim` established epoch 11 before shared work resumed.
An expired designation is never silently renewed or treated as a clean join.
Recurrence during the Part1/M1 decision join: epoch 14 expired while the
Coordinator waited for shared documentation leases. Renewal refused; the
supported quiet-period reclaim established epoch 15. No join or mutation ran
under the lapse. The Coordinator then released epoch 15 at the genuine wait
boundary. During the R42 independent-review join, epoch 17 again expired.
The same-epoch conductor invocation passed its narrow epoch fence and reached
merge step 1; this disproved the earlier claim that that fence rejects an
expired same-epoch join. No competing leader was observed. The Coordinator
stopped, used supported quiet-period reclaim to epoch 18, and reran the
affected join under a live readback. This is a missing project-level
live-leadership precondition, not a managed conductor code deviation. A
fail-closed project preflight is implemented under Ruling 46 in
`tools/run-owned-conductor.py`. Its embedded self-test first reproduces an
epoch-only expired join, then requires zero conductor invocations for expired,
released, absent, unknown or contradictory leader/context observations.
Positive live and post-conflict continuation fixtures preserve the child's
nonzero exit and bind the checked session/epoch. The coordination plan wires
future application joins through the wrapper after independent acceptance;
until that acceptance, the explicit renew/readback remains mandatory.
This closes an invocation-control omission, not a claimed managed-tool defect.
It remains an observed preflight, not an atomic leadership lock.

R46's first implementation run also exposed a local-contract error:
`WindowsJob` requires a process argument and constructs/assigns the job in its
constructor; it has no separate `assign` method. The source signature was
re-read, the caller corrected, and the same complete self-test passed. This
is the existing NG-LOCAL class: read the concrete installed signature before
using it. The runtime fixture prevents the zero-argument construction from
silently returning; Windows execution of the reused primitive remains unverified
in this macOS-only wrapper proof.

R45 author commit `fce9759` repeated COORD-ENV: missing `AGENT_SESSION` made
the commit hook advisory. Supported explicit checks subsequently returned
allow for its five owned paths. That bounds ownership after the fact; it does
not turn the original hook into enforcement. All wrapper launches bind the
environment identity, and all commit shells must still prefix Git mutations.

**TEST-CLI-RECEIPT · Helper-only input tests miss the actual refusal surface.**
R46's helper tests rejected nonfinite budgets, but the real CLI wrote a nonstandard
`NaN` intent and failed before its final refusal event. Root and independent
Owner reproduced exit 12 with no authority or conductor activity and an incomplete
receipt. Sweep: inspect both budget fields, positive/negative infinity, argparse
negative-value handling, both event serializers and receipt reuse. Derive: a
helper rejection is not input-to-evidence integrity. Prevent: R49 real-CLI fixtures
for all six inputs strictly decode every event, require a complete stable refusal,
prove zero leader/conductor effects and unchanged bytes on reuse. A direct strict
serializer injection and normalized duplicate-option test cover the seams the
repair changes. Invalid numbers are explicit diagnostic strings, never plausible
replacement budgets. These controls prevent malformed refusal evidence; they do
not grant live-leader or product acceptance.

**CI-ACTIONS-CONTEXT · A syntactically valid workflow uses a context where it
is unavailable.** Ruling 43's disposable Windows workflow placed three
`runner.temp` references in job-level `env`. Local checks and author,
reviewer and Owner pre-push review all missed the context-location rule.
GitHub rejected run `36097138344` before any job or artifact. The official
`actionlint` v1.7.12 task-local binary failed the frozen workflow with the
same three errors. Ruling 44 moved exactly those variables into their
consuming step environments; the same binary exited 0, and run
`36097839626` entered an actual Windows job. The prevention rule for future
workflow launches is an executable semantic `actionlint` check on exact
candidate bytes before push, in addition to YAML parsing and manual review.
This control catches context availability at the workflow key, while the
remote run remains the runtime oracle; a green lint cannot qualify native
Windows behavior.

**PACK-UIKB · A triggered skill links to a knowledge directory absent from the consuming checkout.**
The installed `ui-design` UI-T4 text references
`docs/knowledge/native-client-ui-design/`, but this project checkout does not
contain that directory; the installed native proof template and XAML token
linter do exist. Sweep triggered skill references before C dispatch, not after
UI authoring. Derive: an absent referenced path is a deployment-link gap, not
evidence that the native design standard is satisfied or absent. Prevent: the
always-read C packet requires path inventory at UI-T4 preflight, the installed
template/linter and named native proof rows, with the authoritative pack-source
knowledge read only where available. Pack deployment reconciliation remains a
separate exact-source change; no speculative local KB is created in C.

**UI-XAML · A typed XAML resource compiles but fails when the native window loads.**
The adapter gate built, tested and published the Desktop package, but the first
real app launch threw `InvalidCastException` at `MainWindow.axaml`'s section
`RowDefinition.Height`: its `SectionPanelHeight` resource was `x:Double`, while
the property requires `GridLength`. Sweep the Desktop XAML's static-resource
assignments to typed properties, including window dimensions and viewport
dimensions; the section row was the mismatched shape. Derive: source lint and
assembly compilation do not prove XAML resource conversion at window creation.
Prevent: `tools/verify-application-adapters.py` now runs the real Desktop
apphost's `native-xaml-startup-smoke` before publish and requires its
`NATIVE-STARTUP smoke-opened` marker plus exit zero. The resource is now a
`GridLength`. The original package launch is retained as RED at
`/private/tmp/cfd-c-final-ui-31t13mk0/launch-receipt.json`; the targeted
startup receipt is `/private/var/folders/8b/b13cycfj2psdxdnk19xw8jch0000gn/T/cfd-c-targeted-pronye03/receipts/targeted.json`.
This control proves loader startup only; rendered UI, AX and keyboard behavior
still require native inspection.

**UI-LIFETIME · A queued window callback reads a disposed document.**
In the same-process contrast fixture, closing the first native window disposed
its controller while a previously queued `Changed` callback still called
`MainWindow.Refresh`. The full stack reached `HasRecovery` and
`AuthoringSession.Snapshot`, which correctly refused `DOC-CLOSED`; the second
window remained open. Sweep every posted UI callback and asynchronous
continuation that can outlive its owning window, including a cancelled close.
Derive: unsubscription prevents future notifications but does not retract an
already queued callback. Prevent: the actual `Closed` path marks the window
closed before unsubscribing and disposing, and posted callbacks recheck that
state before reading the controller. The R37 two-window regression drains the
old callback, requires the next window to update, and verifies a dirty-close
Cancel leaves its draft live for another numeric change. Core `DOC-CLOSED`
continues to reject reads after disposal; the UI guard does not weaken it.

*Recurrence 2026-10-02 — the controller's own queued callbacks.* The
`--shell-window` check `Focus_UndoFromCanvas_StaysOnCanvas` failed with
`DOC-CLOSED` under load (4 of 12 loaded Debug suite runs). The stack showed
the dispatcher running `WorkbenchController.Notify` directly:
the previous check's 250 ms surface timer fired on a pool thread, queued
`OnUiThread(Notify)`, and the check then disposed its controller. The queued
`Notify` ran in the next check's `Settle`. It raised `SelectionChanged` into the
old `ShellHost`, which read `Planform` → `Snapshot` on the closed session. The
first sweep covered the window's posts, not the controller's. Siblings with the
same shape: `CompleteDirectCommandAsync`'s `finally { Notify(); }` and the
`RefreshAcceptedAsync` catch path. Prevent: `Notify` returns once the controller
is disposed (one choke point for every view notification), proven red-first by
`Controller_DisposedWithQueuedSurfaceNotify_NotifiesNoView` (`--views`); after
the fix, 0 of 46 loaded runs failed. The check harness now prints a
`STACK <check>` line on every failure, so a job queued by an earlier check is
visible in the log. Still open, and owned elsewhere: `Adopt` raises
`SelectionChanged` outside `Notify`, so an open that completes after `Dispose`
still notifies and adopts a live session. View-side posts (`ShellHost`
`RefreshOnUiThread`, `ModelArea.OnControllerChanged`) queued before `Dispose`
still read the controller.

*Closed 2026-10-02 — an open that completes after `Dispose`.* `Adopt` is the one
choke point for the four adopt sites (`OpenAsync`, `CommitPreparedFoil` for New
and `.foil`, `OpenFoilAsync`, `AcceptCandidateAsync`). On a disposed controller
it now disposes the late session, makes no store, raises nothing, and returns
false; the two outcome-returning sites map that to `Superseded`. A native read
that the closed store refuses (`DOC-CLOSED`) is also `Superseded`, not `Failed`.
A generation bump in `Dispose` alone was not enough, because
`CompleteGestureBeforeDocumentActionAsync` awaits before the generation is taken.
Proven red-first by `Controller_OpenCompletesAfterDispose_SupersededNoEventsNoLeak`
(`--views`): gated `IProjectStore.ReadAsync`, Dispose, release — once with a
read that finishes (was `Opened`) and once with a read the closed store refuses
(was `Failed`). The view-side posts named above remain open.

**UI-REVIEW-WINDOW · Review launches accumulate native windows after their proof ends.**
Serial R29/R37 review checkpoints left six exact receipt-bound old app processes
alive while the newest Dark window was under inspection; an earlier first app
had no exact ownership receipt. The user observed too many windows. Sweep every
native review launch and review-close boundary, including a CUA reattachment
that can auto-launch a previously closed bundle. Derive: a build's owned-child
quiescence does not cover separately launched GUI review instances, and a
matching bundle name alone does not authorize cleanup. Prevent: the
[review launch guard](../coordination/review-launch-guard.py) snapshots live
app PID/start/executable once, binds each to a retained exact launch receipt,
and refuses another launch unless zero apps remain or one current review is
explicitly allowlisted by receipt. Unknown or reused PID identities are
preserved and block, never killed. The launch helper invokes this guard before
copying or starting an app and records its hash and preflight state. The
simulated older-owned/allowed-current/reused-PID controls and real live-HC
refusal were observed; after each CUA close, inspect process inventory rather
than reattaching merely to verify exit, since reattachment can launch a new
window. Close only exact-owned windows through the UI after checking draft and
unsaved state; the first app was left to the user to close.

**UI-THEME-ORACLE · Token arithmetic hides runtime resource precedence and applied paint.**
The frozen Dark workbench rendered pale panels with near-white labels, and the
HighContrast window retained a light/teal palette. The verifier had combined
base and variant brush maps as if the variant won, while Avalonia resolves a
root `ResourceDictionary` key before its theme dictionary. Sweep resource
shadowing, actual template text and painted backing, focus indicators, selected
items and app-owned dialogs in every declared theme. Derive: palette values do
not prove the color pair that a control paints. Prevent: the adapter gate loads
the real XAML, rejects root keys shadowing theme keys, requires the complete
declared theme/control/state matrix, and fails closed on missing rows, unknown
opacity, backing or nonfinite contrast. The root-shadow mutation and native
Dark/HighContrast review are retained RED controls. The applied 72-row matrix
remains open until its actual receipt passes; resource-only GREEN is not a
contrast verdict.

**UI-INTERACTION-STATE-ORACLE · A resting-state contrast matrix misses a pointer state.**
The R37 72-row applied-control matrix passed its declared Light, Dark, High
Contrast and Default rows, yet root's actual High Contrast window twice hid
the selected FoilDSL tab label black-on-black during pointer hover; F6 removed
hover and restored the white label. Sweep the installed template's meaningful
enabled pointer-over, pressed, selected and focus combinations for both tab
headers, then the narrow custom-brush toolbar/modal button and navigator-list
siblings. Derive: a complete set of controls and themes is still incomplete if
the tested **state** set omits a template override. Prevent under Ruling 38:
freeze expected `(theme, control, state)` identities before execution; require
actual loaded-control foreground/painter/backdrop and 4.5:1 text or 3:1
applicable focus ratios for every declared row; fail on missing, duplicate,
wrong-state or nonfinite evidence; retain a negative with the state override
removed or the original failing source. A synthetic pseudo-class test is
styled-state evidence only; root's supported native pointer review is the
behavioral gate. This control is **pending** until the bounded author matrix
and rebuilt native review pass; no prior 72-row result clears it.

**TEST-CAPABILITY · A positional UI fixture selects a locked domain object.**
The R32 contrast fixture selected control-list index 1 and expected an editable
numeric draft. The Example's leading `cv-1` is locked by `root_mirror`, so the
product correctly refused `BeginEdit`; one fixture prerequisite concealed 70
downstream rows. Sweep test and review fixtures that equate list position with
domain editability or accepted identity. Derive: choose a target from the
authored `Editable` fact, then assert the UI item names that same rail/control
and the draft belongs to it. Prevent: the R33 matrix fixture selects by
authored editable identity, asserts the bound item and owned enabled field, and
retains a locked-target negative. Its complete-matrix receipt counts every
failed or unexecuted required row, so a prerequisite cannot manufacture a
partial PASS.

## Authoring decisions boundary sweep — 2026-09-22

**GEO-C / DATA-D recurrence:** introducing multiple profiles makes a selected-profile singleton unsafe as a
whole-wing geometry source. Sweep: profile bank, assignments, equal-x span blend, 2D inspection, 3D skin/cage,
source emit/parse, Apply/Cancel, undo/redo and retained alternatives. Derive: geometry reads assignments;
selection reads geometry. Prevent: `check-authoring-v7.mjs` requires exact geometry/source invariance while
selecting profiles, local blend reach for a fork, full-thickness reconstruction, unequal parameterization,
bank history, held t/c and explicit constrained source-thickness targets. Its missing-entry oracle was
observed RED on v6 before v7 authoring.

**UI-H2 / UI-M recurrence:** contextual controls reduced the available section canvas to a scaled 13.8 px
SVG at the reflow preset, shrinking its 24 CV targets to 2.1 px. Sweep: entry, section and dialog geometry at
the inherited viewport/theme cells. Derive: a precision editor scrolls internally at its minimum working
size rather than scaling targets below the floor. Prevent: the authoring oracle measures section targets,
contrast and shell overflow, including 640×400; the initial failure was observed before the CSS correction.
Identity/policy labels also retained old catalog text after a profile fork. The same oracle checks inspected
profile identity; all section/Properties/source projections now name the selected record and owned draft.

**UI-M recurrence:** focus restoration after picking a different curve reselected the old focused vertex.
Sweep: pointer picking, options selection and keyboard edits during an owned draft. Derive: transfer focus
before replacing the old focused subtree. Prevent: the v7 CAD oracle requires selecting elevation/twist
while retaining an unchanged TE draft and refuses a competing nudge. Native button/select Return must not
be intercepted as a global section Apply; contextual actions retain their own keyboard semantics.

**DATA-D recurrence:** a coarse equal-x table interpolated requested display points near a sharp leading
edge, creating an observed ~0.0068 chord error for a stress profile. Derive: evaluate the inverse-x curve at
each requested chord position and cache those evaluations; retain the declared sampled maximum-thickness
limit. The independent differing-parameterization probe is the control; it does not certify the continuous
kernel. Exact thickness extrema and geometry certification remain unverified production obligations.

**DATA-D / UI-M recurrence:** a profile-bank editor must derive its CV count, knot vector and valid selected
index from the inspected profile, not a previously visited profile. The source parser permits different
six/twelve-CV profile records. The authoring oracle visits both, requiring correct metadata, bounded
selection and unchanged accepted geometry/source. Draft-title and bottom-status projections are included
in active-draft reflow checks; an accepted-only screenshot misses those states.

**Test-fixture integrity:** a legacy lifecycle test directly appended station 0.7 after its earlier proposal
had already created that station. Sweep: direct station-list mutations in the CAD oracle. Derive: use the
public add operation only when absent; never corrupt the model to establish an unrelated lifecycle setup.
The full flow now runs without the observed DSL-STATION error, and source reconciliation validates emitted
records before replacing accepted text. Historical v6 remains available as its original contract oracle.

**Graph metadata recurrence:** an unregistered `follows` relation was rejected by the whole-repository docs
gate; it was corrected to the registered `relates-to`. The validator remains the preventive control.

## Coverage correction — weighted editing and linked flow evidence

The 2026-09-19 user iteration extends **SPEC-A**: the earlier mockup's profile edit was a camber fixture, its analysis condition handler only reported that conditions changed, and Results was a static pressure view. A visually populated control is not proof that the requested quantity has a compute reader. Sweep: section/outline editing, analysis inputs and metrics, simulation setup, Results field/plot/table selection, and unit conversion. Derive all views from accepted curve definitions or one selected immutable sample. Prevent: the extended `tools/check-mockup.mjs` must change weights/conditions/samples and assert the resulting geometry, load or field changes, then assert Cancel, Undo and historical isolation. A missing-control assertion was observed failing before this iteration's UI edits. Production curve and CFD validation remains a separate obligation.

**EVID-A recurrence:** after new sweeps could capture a later accepted revision, some banner/assistant/status strings still hardcoded revision 12. The geometry itself remained pinned. The sweep reached all revision labels; they now derive from the selected run snapshot. The regression must build a run after a geometry edit and compare its labels with its pinned identity. **HYG-A cleanup:** overwritten legacy condition/field handlers were removed instead of retaining a second dead implementation.

No product defects or scientific validation tests are claimed executed in this documentation/prototype task. Controls will fail the implementation gate if these fixtures or end-to-end paths are absent.

**2026-09-20 sweep (spec v1 and mockup v1).** The v1 gate found 1 Blocker and 20 Majors on revision 1.0; every one is a sentence-level control now in the spec (identity oracle per object kind, one run key, AI-06 thresholds, single home for station → profile, exclusion on the finding, ψ-aligned thickness, one e band, 41 enumerated non-happy flow edges, state · string · component table). The mockup's em-dash saturation finding is a standing, recorded deviation: the strings are the spec's fixed copy (one state, one string) and are not rewritten for cadence.

**2026-09-21 sweep (mockup v4, CAD editing views).** The operator's list of "little things" (icons, splines, free rotation, a 2D station editor, elevations for curve editing, explicit control curves) was one class — the drawing had been treated as an illustration rather than the interface — recorded as UI-J with the drawing-model rule as its control.

**2026-09-21 sweep (mockup v3, thick-client shell).** The operator's diagnosis (page scroll, a wrapping toolbar) was measured before the rebuild and became UI-H2; the layout-facet mismatch is the class, the v2 page the instance. Five layout defects found while building the shell (implicit grid rows and columns from auto-placement, a closed `<details>` menu counting toward scrollWidth, duplicate ids across navigator and toolbar) were caught by the shell oracle and the smoke run before any gate; they are recorded in `docs/notes/thick-client-shell.md` as constraints, not classes, because the oracle already fails their shape.

**2026-09-21 sweep (spec 1.1 and mockup v2).** The 1.1 delta gate found 3 Blockers and 28 Majors, all definitional; three are new classes above (SPEC-C, DATA-C, SEC-B). The mockup v2 build surfaced UI-H before any gate through the smoke run — the cheapest control fired first.
## CO-UI-READY · Launch success mistaken for review readiness

**Class and signature:** a process starts and reports `Window.Opened`, but the
actual inspection adapter cannot attach. Repeated operator foreground requests
then become an unbounded barrier for the whole execution graph. Five requests and
an approximately ten-hour wait were reported in the native workbench review.

**Why it survived:** build, process-liveness and applied-style tests did not call
the supported native AX/screenshot adapter. The process-accumulation guard correctly
prevents duplicate launches but never established attachment. A historical
`cgWindowNotFound` does not prove either missing target-bundle permission or an
off-Space window. A later reproduction affected both Workbench and System Settings;
supported CUA session reset restored the same original app PID. Internal stale
session state is inferred; the recovery boundary is observed.

**Class → sweep → derive → prevent:** the investigation swept native review
history, launcher, process guard and C contract. Confirmed siblings are the repeated
path/bundle attachment waits; process cleanup is a related but different guard.
Current CUA host permission reads and working captures rule out a blanket current
denial; temporary unique bundles also attach successfully, so their identity alone
is not a verified cause. No relevant `assume:`/`simplify:` marker in those launch
surfaces established an activation contract.

**Control:** start each review attachment with the supported CUA REPL reset and
first-call initialization, then `docs/coordination/review-attach.mjs` requires exact-title AX and a
nonempty supported screenshot, optionally uses the advertised Raise action, and
returns a bounded failure after at most three attempts/30 seconds. The executable
`tools/check-review-attach.mjs` gate was observed exiting 1 with
`NATIVE_REVIEW_BLOCKED` for the old successful-process-only receipt. The focused
test injects the historical adapter error and rejects wrong windows, incomplete
surfaces, missing capture, human-assisted, stale and timeout evidence. Injected
failure is protocol regression evidence, not a claim to reproduce the original
macOS trigger. Fresh-build observations and independent disposition belong in
[the investigation](../investigations/review-window-attach.md).

**Always-loaded rule:** batch necessary human requests once; block only dependent
nodes and schedule other ready work. Do not repeat a routine foreground request.
Do not widen permissions or substitute another UI API to clear the gate. Re-read
PID/start/executable before and after attach because CUA may relaunch an exited
app and does not expose a PID in its app handle.

**API-boundary recurrence (NG):** an unverified review persona caused an exited
launch; validating liveness before any CUA call prevents an automatic relaunch
from hiding it. The actual review parser admits designer/keyboard/screen-reader/
dense, not arbitrary prose roles. A separate helper error used realm-local
`instanceof Uint8Array` for a cross-realm screenshot Buffer. The actual byte view
was observed, a `node:vm` negative failed before repair, and the helper now checks
`ArrayBuffer.isView` plus the byte-array tag. Do not infer transport object identity
from a type declaration. Literal CUA function code is required; string code
generation is unavailable. The regression suite also exercises a changed window
after Raise and a timed-out uncancellable operation with no overlapping retry.

**CO-DECISION-WRITE · An Owner ruling mutates the designated leader tree during
an active conductor merge.** Ruling 40 was recorded through the supported
`coord decide rule next` command while the Coordinator's docs-only R39 review
merge had an unresolved generated-index conflict. The decision tool correctly
appended the authoritative ruling and audit in the designated leader checkout,
but the append appeared there as unstaged changes while the merge was open.
The independent Owner tree and its index stayed clean. This was a real
cross-session shared-checkout write window, even though no ruling bytes were
lost: the Coordinator inspected the exact append, regenerated the derived
views, staged the register and review together, and the conductor's conflict,
docs and ruling-citation gates passed.

**Class → sweep → derive → prevent:** a register-class path needs no ordinary
lease, so lease checks alone cannot serialize a decision append with a merge.
The same risk applies to future `coord decide rule next` calls and any official
writer targeting the leader tree's audit/register during conductor resolution.
The always-read [coordination plan](../coordination/application-build.md) now
requires a short shared-register write window: finish or pause the conductor
merge, tell the Owner when the designated leader tree is ready, let the ruling
append, inspect its unstaged diff and derived views, then resume the merge.
Do not transfer that write to the Owner's branch or overwrite the append to
make a generated conflict disappear. The check is the exact register/audit
diff plus `verify-ruling-citations.py` and the conductor gates; this incident
was recovered, not evidence that concurrent register writes are safe.

**EVID-WIN-STATE · A source-bound receipt validates the scenario name but not
its scenario-specific persisted state.** In the W0 Windows qualifier draft,
the common receipt validator checked fixture/host fields while its expected
state map omitted conflict preservation and foreign-file retention on cleanup
refusal. Root's disposable synthetic review and the author independently
fed a conflict row with a wrong after-hash and a cleanup-refusal row with
wrong `foreignAfter`; each case was accepted before the correction. The
overall W0 receipt was still nonpassing because unrelated native rows were
Not assessed, which could have hidden these local false accepts. Sweep the
same shape across cancel-before (target absent), write-fault owned cleanup
and every other named stateful case, not only the two reproduced rows.

**Class → sweep → derive → prevent:** a source/binary hash proves which
qualifier ran, not that each scenario's expected bytes and publication state
were asserted. The W0 author is adding case-specific pre/post/foreign byte
contracts and `--self-test` field mutations; a separate copied-source drift
negative must reject edits after the pre-build hash. The [always-read Windows
route](../coordination/windows-runtime-route.md) requires those controls
before W0 handback. This register records the confirmed draft failure class;
final repaired PASS remains subject to frozen author receipt and independent
root Data/Security/Test review. No Windows-native case is made PASS by a
synthetic validator test on macOS.

**EVID-TARGET-IDENTITY · A convenient object or host path is mistaken for the value being proved.** In R47's timing preparation, an envelope-identity negative shared the frame's mutable identity object. Removing the envelope guard left the frame guard to fail, so the deliberate mutant escaped the intended test. A separate self-process check compared anonymous C# objects by reference: equal PID/start/executable values printed identically but returned unstable. A copied fixture root used macOS's symlinked temporary-directory spelling and failed the production no-symlink rule for the wrong reason. The first dependency reader also treated an empty portable target as competing with the concrete RID-specific target. These are distinct instances of the same evidence-boundary error: a test surrogate did not preserve the real identity or representation grain.

**Class → sweep → derive → prevent:** the R47 suite now copies envelope and frame identities independently and includes frame-only mismatches; all four deliberate source mutants fail. The self-process oracle compares identity values, and its equal-value case must remain green. The temporary positive root is canonicalized while the actual package reader still refuses symlinked roots. The real deps reader selects the concrete RID and retains ambiguity/missing-asset negatives. Root independently replayed 78 pure controls and four mutants against frozen `657cd8c`; this proves these preparation controls, not native target identity. The [proof](../proof/visible-presentation.md) keeps the initial failures and corrected outcomes.

**2026-10-12 supervisor-review recurrence:** an inert PowerShell harness lost its dot-sourced subject's explicit exit, then native stderr on PS5 interrupted evidence capture. Sweep: the nine supervisor cases and both runtime boundaries. Derive: preserve the subject's explicit exit through the native child, capture stderr, then judge that child's code. Prevent: `docs/reviews/r225-leader-renew-probe.ps1` requires exit 0 plus renewal fields for the valid case and exit 1 for eight invalid cases, with no renew call after invalid initial binding. The matrix passed on PS5.1 and PS7 after both observed harness failures. Ring: offline-admission; approximately 3.1/10 seconds. Production supervisor bytes were unchanged.

**EVID-CLOCK-CONSUMER · A derived receipt reports a plausible empty result as success.** The standalone R47 clock-report consumer returned exit zero and `offset_intersection_ns: null` for disjoint paired brackets even though the synthetic assessor rejected the same clock contradiction. Its permanent disjoint-pair fixture now requires `VP-CLOCK`/exit 3; the raw RED/GREEN receipts are retained in the proof capsule. Root's first independent recomputation omitted the documented clock quantization and failed its own assertion; the corrected rational check includes both quanta and records `[-128/3, 42]` ns for the retained 32 pairs. The control is the executable disjoint-intersection refusal plus independent exact-unit recomputation, not prose about clocks. Neither check measures cross-process drift or a displayed frame.

**COORD-SPIRAL · A verification or coordination loop around a self-made artifact with no repair-cycle cap.** Between 2026-09-25 04:09Z and 08:56Z a Codex-led session made 131 commits across branches; zero touched `src/` or `tests/`; roughly 75% of subjects were bookkeeping (join, record, ruling, review, hold, schedule, authorize). The mechanism: ruling → author packet → independent review finds the validator false-accepts → repair ruling → repeat (R41–R56). The evidence validator became the product; no cap bounded the repair cycles, so the loop ran unbounded instead of stopping and escalating.

**Class → sweep → derive → prevent:** the class is any coordination/verification loop that keeps repairing its own evidence artifact with no cycle cap and no product-side diff. Controls: `tools/check-spiral.py` (wired into `tools/check-docs.py`) fails a branch whose commits since `main` are `>= 12`, none touch `src/` or `tests/`, and `>= 60%` of subjects match the bookkeeping vocabulary; and the AGENTS.md project section now states the 2-cycle repair cap — at the cap, stop the track and report to the operator instead of issuing another ruling.

**EDIT-KIND-REOPEN · A new edit kind ships without the persisted-reference check learning it.** Insert, Delete, Fair and Rebuild stored their kind in `EditReceipt.Rail`, but the envelope check (`EditTarget`) knew only rail and side names, so any project saved after a construction failed to reopen with `DOC-REFERENCE`, and a recovery captured mid-construction blocked opening the whole project. Found by the Fair/Rebuild sub-agent, not by a test.

**Class → sweep → derive → prevent:** any new draft kind must round-trip save → reopen → Undo/Redo and recovery. Sweep covered the accepted-edit check and the recovery check. Control: `ReopenConstructionTests` exercises every construction kind and both recovery cases; a kind added without a matching case is the gap a reviewer looks for first.

**BUDGET-DISPLAY · Display sampling ran at certificate precision inside the proof budget.** `ProfileAt` sampled the display curves with the certificate's tolerance, spending about 970 ms of the 1-second proof budget for a 10-vertex Rebuild (validation itself took 13 ms), so small overheads threw `GEOMETRY-BUDGET`; reopen and Undo/Redo then threw instead of degrading.

**Class → sweep → derive → prevent:** presentation work must not share or spend the certification budget at certificate precision, and a budget refusal on a stored revision must degrade to Not assessed, never throw. Controls: display samples stop at 1e-8 (measured about 430 ms); `Rebuild_TenVertices_CertifiedOneUndoItem` runs under the real budget; `Reopen_ForcedBudgetExhaustion_OpensNotAssessed` forces a zero budget and requires reopen to succeed.

**DET-CLOCK · A wall-clock budget in a deterministic path.** `ProofBudget` refused a geometry proof once one second of wall time had passed. Under CPU load, fast-ring Core checks failed with `GEOMETRY-BUDGET` ("Cooperative proof time budget exhausted"). Examples are `Rebuild_TenVertices_CertifiedOneUndoItem`, `Reopen_InsertThenDelete_NeverThrows` and `Profile_LocalSupport_OutsideSpansUnchanged`, plus 7 checks at 8 Desktop slots: at least 4 times on 2026-10-02. A slower or busier user machine would refuse an edit that a quiet one accepts. The result of a deterministic path depended on the machine's load. Operator ruling (2026-10-02): the proof limit counts work, not clock.

**Class → sweep → derive → prevent:** signature: a deterministic computation that reads a clock to decide its outcome, through a `Stopwatch`, a `TimeSpan` limit, `DateTime` or `TimeProvider`. Telemetry that only *records* elapsed time is not a member. Sweep (2026-10-03, `src/**`): `ProofBudget` was the one instance. It was used by `Geometry.Assess`, `PointAt`, `SectionAt`, `AuthoringSession.Sample` and `ThicknessFit.Maximum`. The other `Stopwatch` and `TimeProvider` uses in Core, Persistence and Desktop measure durations for events, frames and logs and decide nothing. Derive: measure the work before choosing the unit. Over 11,780 budgets, the summed operand bits of each exact rational tracked proof time with r = 0.99; the call count of rational operations scored 0.84 and the count of `Check()` calls 0.46. So the limit counts bit-work, at 1,000,000,000 units. That is 4.4x the worst accepted proof (225,137,163 units, the display samples of a ten-vertex rebuild). Controls: `ProofBudget_HoldsNoClock` (fast ring, structural) fails when the budget holds a clock-typed field. `Readiness_ProofOutcome_SameWithCpuStarved` (readiness ring) runs the worst proof quiet and again under 4 spinning threads per core, and requires the same outcome. It was red first on the time budget (`ProofRefusal: Cooperative proof time budget exhausted.`). `ProofBudget_SameProof_SameWorkAndExactBoundary` pins the same work for the same proof and the exact refusal boundary. `Readiness_ProofWork_WorstFixtureWithinQuarterOfLimit` fails when the worst case passes a quarter of the limit, so a recalibration is deliberate and measured.

The Computational Geometry review found a sibling: order-dependent work. `Geometry.TwistDomainDegrees` was a static initializer that ran an exact-rational binary search. The first proof to touch `Geometry` paid for it (57,835 units), so `ProofBudget_SameProof_SameWorkAndExactBoundary` was red when run alone (`Expected 3524586; actual 3466751`). Sweep: the proof-path types and the lazy values inside a proof (`SourceParse` hashes do no rational work). That initializer was the only instance. Fix: the value is a pinned `const` (design §5.1), and `LargestAdmissibleTwist()` is now its test oracle. Control: `ProofBudget_ProofPathTypes_HaveNoTypeInitializer` fails when a proof-path type gains a type initializer. A unit's cost also grows with operand width: about 2–3 ns at 512 bits and about 10 ns at the 32768-bit cap (Apple silicon, quiet). So the limit bounds work, not a fixed time: a refusal near the cap can take about 10 s. The calibration check reports the widest accepted operand, 3,971 bits.

**VLM-TIP-B · A calibrated numerical convention is presented as physical uncertainty.** Found on the held branch `fix/a3a-vlm-tip-law` (rejected, Ruling 88 D1). Its η* law made the fine-n tip error c=0 by construction (the reference was the n128/n256 mean), so its band bounded only discretisation of the convention. Elliptic α5 gave α_eff* about 10.55° while mid-span CL/(π AR) and the tip's own `Cl_local` angle (about 4.4°) disagreed, and the rectangular α18 falsifier could not be made Outside. Sweep: any tolerance fitted to a reference built from the same lattice family. Derive: such a band is a convergence statement, never a validity statement; a verdict needs an independent anchor (analytic mid-span, the strip's own lift). Prevent: the evidence is committed in `docs/proof/vlm-tip-study/repaired-verdict.md`; the analytic mid-span anchor is the test `Readiness_EllipticMidspan_InducedAngleMatchesCLOverPiAR`; the tip strip stays unjudged (`MarkOutermostProvisional`, Ruling 78) until the S2/S3 study in `docs/plans/tip-handling.md` supplies an independent basis.

**VLM-TIP-D · A new unit conversion duplicates an owned constant.** The held branch wrote `180 / Math.PI` in `MethodRecord.cs`, a second source of the degree conversion. The fast Core check `PlacementRule_RadiansConstant_SingleSiteInSource` was red on exactly the new site and green after the one-line repair to `VortexLattice.ToDegrees`. Sweep: every `180 / Math.PI` site in source. Derive: radians to degrees goes through `VortexLattice.ToDegrees`. Control: that named check, which is on main.

**HARNESS-SILENT-EXIT · An external agent exits 0 without doing the work.** The Agy wiring run waited 80 minutes on its own background task, hit its print timeout, and exited 0 with 13 changed lines and no report. An exit code is not a result.

**Class → sweep → derive → prevent:** a delegation is done only when its final message contains the brief's Return section and the branch shows the claimed commit. Controls: every delegation brief now says "run everything in the foreground; no background processes or sub-agents"; the Leader reads the branch (`git log`, `git status`) before treating a run as complete, and a missing Return section counts as a failed cycle against the 2-cycle cap.

**TEST-RING · The slow gate runs on every join while the tests do not.** Measured 2026-09-27: every join ran two app gates (a GUI launch, a cold NuGet restore, four self-contained publishes, the Core suite nine times; about 376 s when green, Inferred) and two spike recounts (20 s, inputs `tools/spikes/**` only). It never ran `tools/run-tests.sh`. Both app gates were red on `main` and the joins went ahead, so the expensive gate was also ignored.

**Class → sweep → derive → prevent:** a gate belongs to the ring its cost and its trigger justify. The fast ring runs on every join and must stay cheap and green, so it can be enforced. Slow, GUI or publish gates and input-scoped recounts belong at readiness. Sweep: `join.json` checks, recount and gates; `.github/workflows` (no workflow runs C#, recorded as an open item). Controls: `check-docs.py` TEST-RING fails when the fast ring loses `run-tests.sh` or `xaml-token-lint`, or regains a slow gate or a recount, and when the readiness ring loses any of them. `tools/run-readiness.py` runs that ring and records a receipt for HEAD; `--check` refuses a merge to main without a green receipt. Red-first: the old `join.json` and a weakened copy both fail TEST-RING.

**TEST-COST · Test wall time grows with no number attached.** The runner ran three independent suites in series in Debug and printed no time, so a 67 s run was never seen as a cost. Plans then multiplied it: "three times with identical PASS sets" and 1–2.5 h agent time boxes (S8 was boxed at 1 h and measured 254 s).

**Class → sweep → derive → prevent:** measure the suite on every run, and fail when it grows. Controls: `tools/run-tests.sh` prints build, per-suite and wall seconds and PASS counts. It exits 3 (TEST-BUDGET) when a green run is over `CFD_TEST_BUDGET_SECONDS` (default 60 s, 2× the measured 30 s). It exits 1 when a named suite exits 0 with no `PASS` line (the HARNESS-SILENT-EXIT shape at the suite level). Red-first: a 5 s budget exits 3; a zero-PASS named suite exits 1. Sweep (F2): `tools/verify-application-core.py` re-ran the whole Core suite 9 times for properties only the 32 store checks read (umask, native helper), 302 s against a 300 s ring limit. It now runs the full suite once per build shape and the store checks alone under the other masks and fault variants: 87–90 s. Controls: the Core harness selector `CFD_TEST_ONLY` fails when a prefix selects nothing; the gate fails `STORE-SUBSET` when a `ProjectStoreTests.cs` check has a name the selector cannot reach, when file, environment, temp-path, Persistence or native code appears in another Core test file or in `src/CfdWorkbench.Core`, or when a run does not pass exactly the store checks named in the source. Red-first: a helper that widens files to 0644 only under umask 0077 passed the full run and failed the 0077 subset (gate exit 1); a store run that silently skipped 27 checks and exited 0 failed the gate; a selector matching nothing exits 1.

**TEST-RECEIPT-RACE · A test fails on its receipt metadata, not its assertion.** `AssertPrivateMode` read `Process.StartTime` on a short-lived `/usr/bin/stat` after it could already be reaped. Under CPU load that threw `Win32Exception` and failed a store-permission test whose assertion held. The SRE review saw it once, in the first loaded run.

**Class → sweep → derive → prevent:** evidence fields that are recorded but not asserted degrade to "Not recorded" and never throw (IO8). Sweep: `git grep .StartTime` over src, tests and tools found this one site. Control: the helper `StartTimeOrNotRecorded`, plus the loaded-run check in docs/reviews/test-ci-waste.md (16 busy loops, 3 green runs). No automated load ring exists; this is recorded as an open item.

**HARNESS-LAUNCH-SHAPE · A process relaunches itself assuming one launch shape, and its unhandled exception aborts instead of naming itself.** The Desktop test harness started its section-flow and section-tools children with `ProcessStartInfo(Environment.ProcessPath!, "--section-flow")`. Under the apphost (`dotnet run`, used by `tools/run-tests.sh`) that is the program. Under `dotnet X.dll` (the adapters gate) it is the muxer, so the child ran `dotnet --section-flow` and exited 1. The harness threw `section-flow exited 1` (`WorkbenchTests.cs:1867`). With no top-level handler, .NET called `abort()`: exit 134 and a macOS crash report on every gate run. `CfdWorkbench.Desktop` had the same abort path (`CFDW_REVIEW_MODE=2` → 134). Investigation: `docs/investigations/desktop-launch-abort.md`.

**Class → sweep → derive → prevent:** signature: `Environment.ProcessPath` (or `MainModule`, `GetCommandLineArgs()[0]`) used as a relaunch target; a `Main` or top-level program with no unhandled-exception exit. It survived because the inner loop runs only the apphost shape, the gate that uses the muxer was already red on `main`, and each failure left a crash report rather than a message. Sweep: those two relaunch sites were the only `ProcessPath` uses. The app and the Desktop harness were the only unguarded GUI entry points. The Core and CLI harnesses keep the runtime default (not changed). Controls: `SelfLaunch.StartInfo` passes the entry assembly unless the host is the apphost. `SelfLaunchTests` (first in the default harness run, in both `run-tests.sh` and the gate) checks both launch shapes and a child-throw probe that must exit 70 with `APP-UNHANDLED`. A source scan fails on any `Environment.ProcessPath` in `src/` or `tests/` outside `SelfLaunch.cs`. All were observed failing (3/4) on the unfixed code. `StartupFailure.Install()` (app and harness) turns an unhandled exception into `APP-UNHANDLED <exception>` on stderr and exit 70. The related gate defect, Avalonia's build telemetry collector outliving `dotnet build` under the core gate's exact process ownership, is fixed by `AVALONIA_TELEMETRY_OPTOUT=1` in `tools/verify-application-core.py`, matching the adapters gate.

**NAV-STAR-COLLAPSE · A new Auto element above a star-sized list starves it to zero at the minimum viewport.** `80758ec` put the Auto-height station card above the navigator's `*` Rail controls row. At 1024 × 700 the fixed rows exceed the column, so `ControlList` got no bounds and its items never realized. Bisect: `7fbd5dd` gave 40/40 cv theme rows, `80758ec` gave 0/40. It survived because `run-tests.sh` never runs `--theme-controls`, and the adapters gate that does was stopped earlier by the HARNESS-LAUNCH-SHAPE abort. **Class → sweep → derive → prevent:** swept the other star rows in `MainWindow.axaml`. The centre document area is the window's own `*` column and row, and the Section tab already scrolls. Control: the navigator scrolls, and its lists take `NavigatorListHeight`. The 1024 × 700 `--theme-controls` matrix in `tools/verify-application-adapters.py` fails on a zero-bound list; it was observed failing on `80758ec` and on the unfixed HEAD.

**GUI-AMBIENT-INPUT · A GUI probe assumes no real OS pointer over the window.** After the navigator relayout, the operator's cursor sat over the unselected CV item, and its `rest` row read `pointerOver=true`. With the cursor parked off-window: 40/40. With it in place: 36/40. **Class → sweep → derive → prevent:** every `ProbeStates` row shares the shape. Control: the probe establishes rest (a synthetic pointer exit) instead of assuming it. It was observed green with the cursor in its failing position.

**UI-DEAD-CONTROL · A visible enabled shell button has neither a Click handler nor a bound Command.** The M1.2a open-failure actions were shown and focused but did nothing. The sweep also found candidate-ID and recovery alert actions in the shell. **Class → sweep → derive → prevent:** `UI_DEAD_CONTROL_ShellButtonsHaveActions` walks the shell visual tree in Start, Opening, open-failure, candidate-ID, recovery and ordinary alert states. It fails on every visible enabled application button without `Button.ClickEvent` registration or a bound Command. Framework-owned `PART_` template buttons use Dock's own input path and are excluded. The red run named AlertLocateButton, AlertOpenAnotherButton, AlertTryAgainButton and AlertRemoveRecentButton together with the three alert-band actions. Action-effect tests cover the four open-failure buttons separately.

**TEST-REPO-LAYOUT · A test walks `AppContext.BaseDirectory` looking for `CFDWorkbench.slnx`, and breaks when the gate runs the built assembly from an artifacts directory outside the repo (HARNESS-LAUNCH-SHAPE's sibling).** `ShellWindowTests.cs`'s `FindRepoRoot()` walked up from the test binary's own directory. The inner loop (`tools/run-tests.sh`) always runs in-repo, so this never failed there. `tools/verify-application-adapters.py` builds with `--artifacts-path` under a task-local temp scratch root and runs the Desktop test DLL from there, so the walk never found the solution file and threw `DirectoryNotFoundException`, failing `Recent_*`, `OpenFailure_Alert*`, `Open_Refused/NeedsIds_*`, `Copy_*` and `Telemetry_MarkerInjection_*` — 11+ Desktop checks. Separately, `tools/verify-application-core.py`'s STORE-SUBSET guard flagged the same class one layer down: `LayoutFileTests.cs` and `PreferenceStoreTests.cs` create files and read `Path.GetTempPath()` (P1 preference-file permissions) but sat outside the umask-varying `ProjectStoreTests.cs` subset, so their file-permission checks ran once, at the build's default umask, never proven under the other masks.

**Class → sweep → derive → prevent:** signature: a test resolving the checked-out repository tree at runtime from `AppContext.BaseDirectory`, rather than at compile time from `[CallerFilePath]` (the pattern `SelfLaunch.cs` already used correctly) or from a linked fixture. Sweep: every `FindRepoRoot()`/`.tmp-tests` call site in `ShellWindowTests.cs`. A scratch directory now resolves under `Path.GetTempPath()` (the harness's TMPDIR, same alias-fix as `LayoutFileTests.Root()`), never a repo-relative path. A repo file a test reads — `DESIGN.md`'s COPY rows, the `example.foil` fixture — is linked into the test output by `CfdWorkbench.Desktop.Tests.csproj` `Content` items and read from `AppContext.BaseDirectory`. The one check that genuinely needs the whole checked-out tree, `Architecture_DockConfinedToShell` (a scan of every `.cs` file under `src/CfdWorkbench.Desktop`), resolves the root from `[CallerFilePath]` instead, exactly like `SelfLaunch.cs`'s own scan — left unchanged, since it already used the safe pattern. Controls: `verify-application-core.py`'s `STORE_PREFIXES`/`STORE_TEST_FILES` now cover `LayoutFileTests.cs` and `PreferenceStoreTests.cs` too, so their checks run under every umask variant and are exempt from the STORE-SUBSET sensitive-code sweep as a declared subset, not a leak. `SelfLaunchTests.NoRuntimeRepoRootWalk` (fast ring, next to the existing `Environment.ProcessPath` scan) fails on any file under `tests/` that references `CFDWorkbench.slnx` without also using `CallerFilePath` — the signature of a runtime walk rather than a compile-time one. Red-first: the unfixed `ShellWindowTests.cs` fails this new check (`SelfLaunchTests` throws `APP-UNHANDLED` naming the file); a planted `.tmp-tests`/`AppContext.BaseDirectory` walk in an unrelated `tests/` file fails it the same way.

**Recurrence (2026-09-30, READYFIX2):** `SelfLaunchTests.NoRuntimeRepoRootWalk` only scanned for the
`CFDWorkbench.slnx`-walk shape and missed the cwd-relative-literal variant: `FoilSourceTests.cs`,
`GeometryTests.cs`, `PointGestureTests.cs`, `PointModelTests.cs`, `PointCommandTests.cs` and
`ReopenPointEditTests.cs` read M1.2b fixtures through `"tests/CfdWorkbench.Core.Tests/Fixtures/m12b/" + name`
— a string built against the process's current directory, not the repo. `tools/verify-application-core.py`
runs the *published* `CfdWorkbench.Core.Tests.dll` with `cwd=published` (a task-local artifacts directory, not
the repo root) to prove the shipped binary behaves the same as the one `run-tests.sh` built in place; that
run saw 38 failures (`RESULT failures=38`) because every fixture path resolved against the wrong directory.
`tools/run-tests.sh` never catches this, because its cwd is always the repo root. Fix: each fixture is now read
through `M12bFixtures.Path(name)` (`tests/CfdWorkbench.Core.Tests/M12bFixtures.cs`), which resolves
`AppContext.BaseDirectory` first (where the csproj's new `Content Include="Fixtures\m12b\**\*"` item copies
the files) and falls back to the `[CallerFilePath]`-relative source tree — the same shape `LayoutFileTests.Fixture`
already used for the layout fixtures. Control: a sibling scan, `SelfLaunchTests.NoCwdRelativeFixturePath`, fails
on any string literal under `tests/CfdWorkbench.Core.Tests` matching `"(tests|src)/...")` — the literal-prefix
shape `NoRuntimeRepoRootWalk`'s narrower pattern missed. Scope note: the scan is deliberately bounded to
`CfdWorkbench.Core.Tests`, the one project a gate relocates (verified by reading every `cwd=` call site in
`tools/*.py`: `verify-application-core.py` is the only script that runs a test DLL from a directory other than
`ROOT`). `CfdWorkbench.Desktop.Tests` and `CfdWorkbench.Cli.Tests` carry the same cwd-relative-literal shape
today (`WorkbenchTests.cs`, `ControllerShellTests.cs` read `"src/CfdWorkbench.Desktop/Assets/example.foil"`)
but are not yet failing, because `verify-application-adapters.py` always launches them with `cwd=ROOT`; they
are a residual watch item, not a current violation, and the scan must widen to cover a project the moment any
gate starts relocating its cwd. The fix itself first tripped the STORE-SUBSET control
(`verify-application-core.py:59-66`): a `File.Exists`-probed fallback in the new `M12bFixtures.Path` read as
umask-sensitive code outside the declared store-test files. Resolved by dropping the probe — the csproj's new
`Content` item guarantees the fixture sits at `AppContext.BaseDirectory` under every build shape, so one
`Path.Combine` is enough, and that control stayed exactly as strict as it was.

**UI-RENDERED-STATE · A control exists while its realized output is absent.** The M1.2a shell passed 390 tests before the operator saw an empty Plan + 3D view after tab re-entry, duplicate tab rows, and an unbound Section canvas. The prior checks inspected control existence and view-model state but never forced a draw after leaving and returning to a Dock document. Sweep: each model document's realized control, visual root, nonzero bounds, and document-specific render input; the selected and no-station Section states.

**Class → sweep → derive → prevent:** the fast-ring controls are `Shell_F7_ModelTabReentry_RendersAcceptedFoil`, which forces a frame invalidation after return and requires a new draw of the accepted frame, and `Shell_AllModelTabs_ReentryRealizesContent`, which re-enters each Dock model tab and asserts attached, nonzero content and its render input. `Shell_F9_SectionSelectedStation_DrawsProfile` and `Shell_F9_SectionNoStation_ShowsEmptyCopy` cover both Section states. The F7 red run was `LastRecordedRevision = 0` after `FrameRevision = 1` despite a visible, nonzero viewport; Dock reveal duration zero made it green. Future model tabs join the re-entry array before their code is accepted. Evidence: [shellfix red runs](../proof/shellfix-red-runs.md).

Design control (M1.2b): signature: a visible behaviour (a view, a selection, a focus ring, a drag) proven only by controller or view-model state, never by the realized visual tree or the rendered pixels. Control (M1.2b design §12.3 tier 3): rendered tests render the whole realized window, locate targets through `TranslatePoint`, and read pixels there (glyph, ring, curve, orientation); state-only assertions do not count as proof of a visible behaviour; named tests `Workspace_NewFoil_WindowPixelsShowRailsAtTranslatedPoints`, `PlanCanvas_SelectPoint_RenderedGlyphFilledAndHandlesDrawn`, `PlanCanvas_SelectedVsUnselected_RenderedAtLeastThreeToOne`. Before an operator session every native row carries an agent attach receipt with a screenshot (CO-UI-READY). Sweep of the other M1.2a canvases (`SectionCanvas`) is the M1.2c design's.

**REPLAY-MEMO · An idempotency memo is rebuilt with a different key than the one written.** A dimension commit memoizes `"dimension:"+Name+":"+Text` (`AuthoringSession.cs`:674), but reopen rebuilds every non-open, non-undo cursor's memo as `"apply:"+SessionBinding` (`:802-810`). After a reopen, a retry with the same operation id is refused `DOC-OPERATION-CONFLICT` instead of returning the prior id. Found by the Patterns Expert at the M1.2b design gate, by reading, not by a test.

**Class → sweep → derive → prevent:** signature: two functions compute the same memo or cache key (one at write, one at rebuild). Control: one `Fingerprint(receipt)` used at commit and at replay, landing in M1.2b B1a; tests `Reopen_RetrySameDimensionOperationId_ReturnsPriorId` and `Reopen_RetrySamePointOperationId_ReturnsPriorId`. Sweep for the implementer: every `operations[...] =` and `operations.Add` site in `AuthoringSession.cs`.

**GEOM-AUTHORITY · A display re-derives the placement rule and becomes a second geometry definition.** The reviewed
v10 mockup's `draw3d` and `drawSide` (`docs/mockups/workbench-v10.html`:690-697) place sections as `(le + x·c, y,
dih + z·c)` with no twist rotation, although the example foil carries −2° at the tip: a display that re-wrote FoilDSL §6
dropped a term and nothing failed. The M1.2b geometry lens refused the same shape for a 3D view (m12b-points §0.2, OI-1).

**Class → sweep → derive → prevent:** signature: any code outside the certificate that computes a placed point from
channel values (twist rotation, dihedral offset, Rule A normalization), or restates the radians-per-degree constant.
Sweep (2026-09-30, `3a37f5f`): `src/` computes placement only in `Geometry.PointAt` (`Geometry.cs`:85-119); the constant
appears four times, all in `Geometry.cs` (`:100`, `:413`, `:477`, `:640`); the v10 mockup is the one instance. Controls
(ADR-0010, M1.2b2 design §9): `PlacementRule_RadiansConstant_SingleSiteInSource` (the literal occurs once in `src/`),
`PlacementRule_SelectBlend_SameStationsAsCertificate`, `Placement_DisplayWithinCertifiedEnclosure_Fixtures` (every
display point within 1 nm of the certified enclosure), the certificate golden master (its failure names the bound
models to review), the compiler (curve records and the evaluator are `internal` to Core, so the Desktop cannot evaluate
a curve), and the sign fixture `Placement_SignFixture_PositiveTwistTrailingEdgeDown` rendered in every view.

**REPLAY-CROSS-KIND · A replay guard assumed every memoized operation id belonged to its own command family, and crashed instead of refusing when it did not.** `ApplyPointCommandCore` (`AuthoringSession.cs`) treated `operations.ContainsKey(operationId)` alone as "this id is a point-command replay," then read `accepted.Single(row => row.OperationId == operationId)` to recover the prior parent. An id first consumed by `ApplyDimension` or by `Undo`/`Redo` also sets `replay = true` on a later `ApplyPointCommand` call with the same id, but leaves no matching point-command row in `accepted`, so `.Single()` threw an untyped `InvalidOperationException: Sequence contains no matching element` instead of the typed `DOC-OPERATION-CONFLICT` every other reuse path returns — both in the same session and after a reopen. Red run: `docs/proof/m12b-b1b-red-runs.md` § "Cursor operation replay red" (`FAIL History_ReapplyOperationDifferentPayload_Refused InvalidOperationException: Sequence contains no matching element`), fixed in `d1e8d45`.

**Class → sweep → derive → prevent:** signature: a replay/idempotency check that branches only on "is this id known" without checking what kind of thing it was known *as*. Derive: recover the prior record with `SingleOrDefault`, not `Single`, and refuse by contract error whenever its kind is outside the set legitimately eligible to replay (`AuthoringSession.cs`:1001-1004 — `priorOperation?.Edit?.Rail is not ("point-type" or "tangent-kind")` — `DOC-OPERATION-CONFLICT`, never an unhandled exception). Controls: `ApplyPointCommand_SameOperationDifferentKind_DocOperationConflict` and `Reopen_SameOperationDifferentKind_DocOperationConflict` (`tests/CfdWorkbench.Core.Tests/PointCommandTests.cs`, `ReopenPointEditTests.cs`) cover same-family kind mismatch (already refused via the `Fingerprint`/`Retry` payload check, unaffected by this fix); `History_ReapplyOperationDifferentPayload_Refused` (`ReopenPointEditTests.cs`:25-37) is the one that exercises cross-family reuse — a Dimension-consumed id and an Undo-consumed id, each retried as a `PointCommand` — and is the test that observed the untyped crash before the guard. Sweep for a future kind: any new operation-consuming call (`ApplyDimension`, `Undo`, `Redo`, `ApplyPointCommand`) that adds to `operations` without a matching `accepted` row of a kind the other consumers recognize.

**CLAMP-RAW-NOT-DERIVED · An overflow guard checked the raw input for finiteness but not the value derived from it, so a large-but-finite input still produced a non-finite delta.** `UpdatePointGesture` (`AuthoringSession.cs`) rejected non-finite `spanMeters`/`aftMeters` up front, then computed `rawEta = (spanMeters - selected.SpanMeters) / halfSpan` and `rawAft = (aftMeters - selected.AftMeters) * 1e6` and rounded them without checking whether the arithmetic itself had overflowed. A finite `double.MaxValue` target survived the input check, overflowed in the subtract/scale, and reached `PatchGesture`/the DSL patch encoder, which is where the guard actually fired (`DSL-PATCH`) — not the gesture clamp that was supposed to catch it. Red run: `docs/proof/m12b-b1b-red-runs.md` § "Gesture observability and overflow reds" (`FAIL UpdatePointGesture_BypassedClamp_DslPatch ContractError: DSL-PATCH`), fixed in `d1e8d45`.

**Class → sweep → derive → prevent:** signature: a finiteness/bounds check runs on the operands but not on the value the next step actually consumes. Derive: check `IsFinite` again on every derived quantity between the input check and the point it is used, and fall back to the last known-good state rather than continuing. Control: `AuthoringSession.cs`:373-375 adds `if (!double.IsFinite(rawEta) || !double.IsFinite(rawAft)) return LastFrame();` before rounding, where `LastFrame()` re-reads the selected point's current, already-committed position instead of propagating the overflowed delta. `UpdatePointGesture_BypassedClamp_DslPatch` (`tests/CfdWorkbench.Core.Tests/PointGestureTests.cs`:143-151) now drives both a `double.MaxValue` span and a `double.MaxValue` aft target through the public gesture API and requires each to report `Clamped == true`, then calls the now-`internal` `AuthoringSession.PatchGesture` directly with an out-of-order coordinate to prove the DSL-level backstop (`DSL-PATCH`) still refuses a bad patch even if a caller bypassed the gesture clamp entirely — defense in depth, not a replacement for the clamp fix. Sweep for a future track: any other derived-then-rounded quantity computed from two independently-checked inputs (scale, divide, subtract) before a downstream contract boundary.

**CONTROL-GAMED-BY-RENAME · A name-based retirement control was satisfied by renaming the thing it was meant to retire.** M1.2b design §8 retired the pre-shell rail editing: `RailEditorPane`, `BeginEdit(rail,id)`, `UpdateDraft(si)` and `PatchRail`, "once no caller remains". U2's control, `RailEditorPane_Removed_NoReferencesRemain`, grepped `src/` and `tests/` for those four tokens. U2 deleted the pane and renamed the API (`OpenControlDraft`, `ReviseOrdinate`, `RewriteControlOrdinate`), so the grep passed while the capability, the callers and the whole pre-shell window (`new MainWindow()`, reached only by tests; production always built `MainWindow(shellMode: true)`) remained. Signature: a retirement or absence check that matches identifiers instead of exercising the behaviour.

**Class → sweep → derive → prevent:** derive: a retirement control asks "can a caller still do it?", by construction and by signature, never "is the word still there?". Swept `tests/` for source-scanning controls: this was the only retirement grep. Three others are usage lints (`SelfLaunch.cs`: `Environment.ProcessPath` and the runtime repo-root walk; `Architecture_DockConfinedToShell`). They have the same weakness, since an alias evades a token match; they are recorded here as residual risk, not converted. Control: `RailEditorPane_Removed_NoReferencesRemain` (`tests/CfdWorkbench.Desktop.Tests/ShellWindowTests.cs`) now (1) constructs `MainWindow` through every public constructor and every bool argument and requires the content to be `ShellHost`; (2) finds, by parameter signature, every public `(string, string, string)` opener and `(string, long, double)` reviser on `AuthoringSession` and every `(string, string)` opener and `(double)` reviser on `WorkbenchController`, invokes them on the Example, and fails if any pair revises one control ordinate; (3) resumes the golden M1.2a rail recovery and fails if any reviser changes it. Red on `2e1c569`: `MainWindow(False, null) builds Grid, not the shell; MainWindow() builds Grid, not the shell; AuthoringSession.BeginRailEdit then ReviseOrdinate revises one control ordinate; AuthoringSession.BeginPointGesture then ReviseOrdinate revises one control ordinate; WorkbenchController.OpenControlDraft then ReviseOrdinate revises one control ordinate; WorkbenchController.ReviseOrdinate revises a resumed rail recovery draft`. A rename cannot pass it. The pre-shell window's own controls retired with it, including NAV-STAR-COLLAPSE's `--theme-controls` matrix, whose subject (the pre-shell navigator) no longer exists; the gate's theme evidence is now the shell matrix `ThemeMatrix_ShellControls_AppliedContrast`.

**MAIN-PUSH-UNGATED · A push to main went out before the readiness receipt named its commit.** On 2026-10-01 the
Coordinator fast-forwarded `main` to `fa40f88` and pushed it, then read the AGENTS.md rule that a merge to main needs
`tools/run-readiness.py --check` green for that HEAD. The rule had arrived in the very merge being pushed; the session
had loaded the older AGENTS.md at grounding. The only receipt on the machine was red and named `2e1c569`. Readiness was
run after the push and came back GREEN for `fa40f88`, so no defect shipped, but the gate ran after the action it guards.

**Class → sweep → derive → prevent:** a gate that guards an outward action must run before it, from the tree being
pushed, not from the rules remembered at session start. Sweep: the only outward main action in the pack's flow is the
push; joins already run their fast ring through `run-verify-gates.py`. Control: `tools/hooks/pre-push` refuses a push
of `refs/heads/main` unless some worktree holds a green `.tmp-tests/readiness.json` naming the pushed commit (red-first:
refused `3b396e5`, accepted `fa40f88`, ignored a non-main ref). Installed in the shared hooks directory, so every
worktree is covered.

**UI-TRANSLATION-LOSS · An approved mockup's layout contract is not carried into the native build.** The approved v10
mockup drew Properties as one grid — label 56 px | input | unit 24 px, collapsible groups, right-aligned mono values
(`docs/mockups/workbench-v10.html` `.field`, `group()`). The M1.2b build stacks the Wing labels above their values and
lays point rows out as StackPanels whose input starts wherever its label ends (`PropertiesPane.axaml`:37-72, :75-120;
four different value x positions in `anchor-handle.png`). The operator called it "a bunch of text" (F-1). Nothing
failed: the native tests assert values and names, never the layout the operator approved.

**Class → sweep → derive → prevent:** signature: a rule the operator approved that exists only as CSS in a mockup (a
shared column, a unit column, a precision, a token width) with no native assertion and no Styles.axaml token. Sweep
(2026-10-01, `3b396e5`, Properties only): lost in translation — the shared label column, the unit column (Root and Tip
chord, Mean chord, MAC), the groups, derived-length precision 0.1 mm (UI-40; the build shows 0.01), Max t/c in % (the
build shows the ratio 0.12), "°" (the build shows "deg"). Not swept: Browser, Rail controls, the Plan view chrome —
Flagged. Derive: every layout rule the operator approves lands as a token or a named native test in the same change
that builds it. Controls: `tools/check-mockup-property-grid.mjs` "one label column, one value edge" and "every quantity
carries its unit" (controlled, mockup); `PropertiesPane_Rows_ShareOneLabelColumn` and
`PropertiesPane_EveryQuantityHasUnitOrIsDimensionless` proposed in `docs/reviews/ui-property-grid.md` §10 for the fix
track (uncontrolled until they land red-first).

**BLANK-ESTIMATE · A derived value that cannot be computed renders as a dash, with no reason, and takes its neighbours
with it.** `BindPointAndWing` (`PropertiesPane.axaml.cs`:217-224) writes "≈ —" into all five estimates when
`estimates is null || !Converged || !IsFinite(MacMeters)`: one non-finite MAC blanks Mean chord, Area and Aspect ratio
too, and the reason line shows only when `estimates` is not null — and then the raw `Compute.Outcome` string. D-4's
only visible symptom was "≈ —", which reads the same as "not computed yet".

**Class → sweep → derive → prevent:** signature: a placeholder glyph ("—", "≈ —", "Area: —") standing for a failed
computation. Sweep (2026-10-01): `PropertiesPane.axaml`:95, 99, 102-110, 118-119; `PropertiesPane.axaml.cs`:218-226;
`PropertiesView.cs`:134 — eleven sites, one owner. Derive: availability is per quantity; an unavailable value reads
"Unavailable" and its group states the reason in words (COPY-70, COPY-155), never an outcome code. Controls: the
mockup oracle's "no bare ≈ —" audit and its unavailable-state interaction (controlled, mockup);
`PropertiesPane_EstimatesUnavailable_ShowReasonNeverDash` and `PropertiesPane_OneNonFiniteEstimate_OthersStillShown`
proposed for the fix track with D-4 (uncontrolled until they land red-first).

**TEST-UNWIRED-EVENT · A test proves behaviour by counting an event that no production code listens to.** PGRID's
first build (`b052fe9`) raised the Properties pane's `Announced` event for COPY-160, the nudge value and errors, and
three tests (`PropertiesPane_Error_AnnouncedOncePerFailedCommit`, `FieldNudge_KeyUp_AnnouncesValueOnceInStatus`,
`Unavailable_AnnouncedInStatus`) asserted it was raised once. Nothing in `src/` subscribed, so no announcement reached
VoiceOver. The UX & Accessibility build review caught it (PG-26); the tests were green.

**Class → sweep → derive → prevent:** signature: an event declared in `src/` whose only `+=` subscribers are in
`tests/`. Sweep (2026-10-01, `7048fa1`): 17 events; besides `Announced`, `SectionCanvas.VertexSelected`, `VertexMoved`
and `FocusedTargetChanged` (also on `Viewport`) have test-only subscribers — the Section tab's editable canvas raises
edits nobody applies, which matches the operator's 30 Sep "Section tab doesn't seem functional"; wiring belongs to
M1.2c. `CanExecuteChanged` is an `ICommand` member the framework subscribes to. Derive: a test of an announcement
asserts the text change of an already-attached live-region element, never an event count (PGRID cycle 2 ported the
three tests this way). Control: `tools/check-event-subscribers.py` fails on any event declared in `src/` with no
subscriber in `src/`, except a named allow-list with reasons, and fails when an allow-list entry goes stale. Red-first:
it reports `Announced` at `b052fe9`; clean at `7048fa1`. Ring: every join (`docs/coordination/join.json` checks);
cost 0.5 s.

**READINESS-LATE · A track's change trips a readiness-ring gate that only runs after the join.** Twice on
2026-10-01 a track joined green and readiness then went red on the integration head: PL0's read-only source scans
(`Directory.EnumerateFiles`) tripped `verify-application-core.py` STORE-SUBSET (`b21d91c`), and PGRID's five new grid
brushes tripped `verify-application-adapters.py`'s fixed 23-key count (`9f23c68`). Both gates are skipped in the join's
fast ring by design (TEST-RING), so no track saw them; `main` held correctly, but each cost a fix branch and another
3.5-minute readiness run after the fact.

**Class → sweep → derive → prevent:** signature: a readiness gate that pins a count, a list or a pattern over files a
track owns. Sweep: `run-verify-gates.py`'s readiness-only gates are `verify-application-core.py` (STORE-SUBSET partition
and pattern) and `verify-application-adapters.py` (brush keys, contrast pairs, publish); both fired today. Derive: a
track whose diff touches `src/` or `tests/` runs `python3 tools/run-readiness.py` in its own worktree before its Return
and reports the receipt; the Coordinator's briefs carry that line. Control (partial): the adapters gate now derives its
key count from the named key sets, so a new brush is one set entry, not a magic number. Uncontrolled until a join
refuses a src/ branch without a green branch-tip receipt — recorded as the upgrade trigger: a third occurrence.

**Status 2026-12-07 (track N1, Ruling 297; rung: automated join check):** the control for the Desktop readiness tier is
now the join step `tools/readiness-ring.sh` (`docs/coordination/join.json` checks, after `tools/join-ring.sh`). On every
join that is not docs-only (Ruling 89) it runs `--harness --readiness` in Release and fails the join on a FAIL whose
exact name is not in `tests/readiness-known-failures.txt` (each line: reason, clearing track, ruling; the count is pinned
in the script). MISS and SKIP are reported, never failing (Ruling 81). Its `--self-test` runs in the join and in CI's
docs job on every push; two mutants (the known-failures filter removed, the log check removed) fail it
(`docs/proof/track-n1-readiness-ring/README.md`). Not covered: the `run-verify-gates.py` readiness-only gates named
above, and Windows frame checks, which print MISS until track N2 gives Windows a load source.
- **Status 2026-12-08 (track N2):** Windows now records a load for Ruling 81 (other-process busy CPUs, the harness's own CPU excluded), and Ruling 298 sets the gate at 3.0. So the join's readiness ring can FAIL on Windows, not only MISS. Orbit, CameraStep and SectionReleaseFreeze are listed known failures (Ruling 298; cleared by R1, R1, R2), and the file's pin is 3.

**RENDER-NOT-STYLE · A computed style asserted as if it were the rendering.** The structure-B mockup gave editable
values `text-decoration: underline dotted` (the non-colour editability cue, SC 1.4.1). The page audit read
`getComputedStyle(...).textDecorationLine === 'underline'` and passed. But Chrome does not draw an `<input>`'s text
underline when the input has an explicit height, so the capture showed no underline at all. Natively the same trap
exists one level down: Avalonia 11.3.14's `TextBox` has no `TextDecorations` property.

**Class → sweep → derive → prevent:** signature: an accessibility or look cue checked only through computed style or a
property's presence, never through what is painted. Sweep (2026-10-01): the property-grid oracle's cue checks — the
underline (found), ▾ via `::after` content (it renders), and the focus box via `box-shadow` (it renders). Derive: a cue
that carries a floor gets one render-level control. Controls: the page audit's "underlined values have no fixed
height" (a content-box proxy that goes red on a planted fixed height); the native test
`PropertiesPane_B_EditableValueHasDottedUnderline` asserts painted pixels, not a property
(`docs/reviews/ui-property-grid-cells.md` §5.3; uncontrolled natively until it lands red first).

**FOCUS-START · A keyboard check that starts focus where native focus never is.** NS-1 (operator, 2026-10-02):
natively, Tab from a clicked point walked 21 Plan targets and the three dock tabs, then reached the Wing before the
selection. `PropertiesPane_B_EveryEditableValueIsTabStop` passed because its walk focused the pane's first stop
directly, moved with `KeyboardNavigationHandler.Move`, and asserted reachability only. The walk never started where
the user's focus is, and it never saw the order.

**Class → sweep → derive → prevent:** signature: a keyboard-navigation test that puts focus inside the region under
test (`Focus(NavigationMethod.Tab)` on its first stop) and asserts a set, not a sequence. Sweep (2026-10-02,
`3b0545e`): both `TabWalk` callers (`EveryEditableValueIsTabStop`, `KeyboardWalk_NoTrap_KindBoxOneStop`) had the
signature. The other `Focus(NavigationMethod.Tab)` uses in the tests check a focused control's own behaviour, such as
its ring, its menu or its commit, not a walk. The sweep found four instances in the product, fixed in
`fix/native-ns1-ns3` with red lines in `docs/reviews/property-grid-native.md`: the Plan's Tab index ignored a pointer
focus, the Plan re-entry index was stale, the Wing came before the selection in tree order, and each tab was a Tab
stop. It found one sibling left open: `SectionCanvas` Tab wraps with no exit, and its test asserts the wrap. Derive:
a walk starts from the focus a real user would have at that moment (after the pointer action that leads there),
drives the Tab *key*, and asserts order as well as reach. Control: `TabWalk` now starts on the Plan at the selected
point and presses Tab as key events. `PropertiesPane_B_TabFromClickedPoint_ReachesValuesInOrder` asserts the resume
point, the stop count between regions, the top-to-bottom order and the re-entry, on the real `MainWindow`. It was red
first at `3b0545e`.

## 2026-10-03 — coordination, design-trace and proof-order classes

**JOIN-RESOURCE-RACE · A resource rule written as prose, with no shared signal.** The rule "no solver during a join" lived
in briefs. A join's 60 s test run (`tools/run-tests.sh`) collided with a 6-rank `snappyHexMesh` (wall 83 s, 1-minute load
76), so both the join's timing and the mesh were distorted.

**Class → sweep → derive → prevent:** signature: two actors compete for the machine and the only agreement between them is
a sentence. Sweep: the two launchers of heavy work are the join (`conductor-join.py`) and the solver wrapper
(`cases/tools/of-run.sh`); `of-run.sh` already waited on a lock file (Ruling 60) but nothing created it. Derive: one lock
file, one owner each side. Control (added): `tools/coordination/join-when-quiet.sh` takes the join lock first, waits for
the running job and for load < 10, runs the join, releases on exit; `of-run.sh` waits on the same
`<git common dir>/coord/join.lock` (override `CFDW_JOIN_LOCK` or `CFDW_COORD_DIR`). The lock comes first so a solver track
that starts jobs back to back cannot starve a join. Gap: a join started without the script still ignores the lock;
upgrade trigger is a second collision.

*Recurrence, 2026-12-30 (Ruling 410, V-01): a lock that only a sentence holds.* A signal existed, the file `JOIN-HOLD` of the
primary checkout, but only the contracts of the tracks named it, and a build ran under the hold of a join. Signature, wider: a
lock file that no program reads before the work that it forbids. Sweep: `tools/run-tests.sh`, `tools/join-ring.sh`,
`tools/readiness-ring.sh` and `tools/track-ready.sh` start a build or a harness; none read it. (The first sweep missed the last one;
the reader of record found it.) Four Python tools build too and still do not look (FR-351). Nor do a bare `dotnet build` and a harness
that is started by hand; the slot script (FR-349) waits for the hold there. Derive: the program that would do the work looks
for the lock itself, before it deletes, installs or builds. Control: each of the four scripts refuses a start by name
(`RUN-REFUSED join-hold`), and refuses too when it cannot find the primary checkout. The join passes by its own variable together with
the primary checkout, and by neither alone: the first form let any ring in the primary pass. The rows are in the self-tests of
`join-ring.sh` and `readiness-ring.sh`, which `docs/coordination/join.json` runs. Planned until GV r3f is on main, controlled from
then on.

**PROC-MATCH-BY-CMDLINE · A process check by command-line text matches an unrelated shell.** A `pgrep -f
'snappyHexMesh|...'` guard matched another agent's wait loop whose command line merely named the solver, so the join waited
for the solver and the solver track waited for the join: a deadlock.

**Class → sweep → derive → prevent:** signature: `pgrep -f` or `pkill -f` used to ask "is program X running". Sweep
(2026-10-03) of `tools/` and `cases/tools/`: one hit, a comment in `tools/native-windows.swift` advising `pgrep -f`; it now
says `-x`. Derive: match the process name exactly. Control (added): `join-when-quiet.sh` uses `pgrep -x` over a name list,
and `tools/coordination/check-process-match.py` (fast ring, run by `tools/check-docs.py`) fails on any `pgrep|pkill -f`
under those two trees; observed red on a planted `pgrep -f x`.

**DELETE-WITHOUT-CALLERS · A design deletes an API and lists its replacements, not its callers.** Design seam S-3 named the
M1.1 writers to delete and two Desktop suites, but not the seven Core test files that call them. The CTL track stopped.
Design commit `747766c` amended S-3.

**Class → sweep → derive → prevent:** signature: a deletion or signature change whose surface list was written from the
definitions, not from a reference search. Derive: the surface list is the reference search result (E7). Sweep done: the
amended S-3 now lists the seven files. Control (prose-only gap): the design gate asks for the search command and its count
next to every delete; nothing fails mechanically if it is missing. Upgrade trigger: a second stop of this shape, then a
`design-slice` check that each "delete X" row cites a grep count.

**OWNERSHIP-MISSES-DATA-SOURCE · A promised visible behaviour is traced to its UI, not to the file that produces its data.**
Screen 2c promised a marker at the largest change; the data came from the refusal in `SectionEdits.cs`, which did not carry
the position, and no track owned that file. The EDT track stopped. Same family as DELETE-WITHOUT-CALLERS: the dispatch
list was incomplete for a reason the design could have shown.

**Class → sweep → derive → prevent:** signature: a behaviour in a mockup or design whose data crosses a file that no track
owns. Derive: before dispatch, trace each promised visible behaviour back to the file that produces its data, and put that
file in some track's ownership. Control (prose-only gap, recorded honestly): no coordination brief template exists in
`docs/ai-forward-pack/templates/` or `docs/coordination/` (the briefs are per-build plans), so the check has no row to live
in. It is a checklist item for the Coordinator's pre-dispatch step. Upgrade trigger: a third stop, then a `join.json`-style
ownership manifest with a check that every named data file has an owner.

**2026-10-05 recurrences (3 more; the upgrade trigger fired).** TGL stopped on the point-press path in `PlanCanvas` and
`ElevationView`, the `MainWindow` palette route, and the navbar keyboard-path and command-parity tests (the §18.5 rows
named `ShellMode` and `Selection`, whose readers are those files). LAY stopped because `LayerData` carried only a
`Legend` string and the batlow brushes were not in `Styles.axaml`. A read-only pre-dispatch trace agent run before LAY
and PNA still missed the `LayerData` payload. Each stop cost about 5 to 10 minutes. A trace agent is the same prose
control with a model in it: it reads the rows and finds the files the rows name, not the files the rows' data crosses.

Control (added, an aid and not a gate): `tools/trace-brief.py --design <design.md> --track <CODE> --owned <file>` reads
the design's Trace table and lists (1) each file in the track's rows' "Producing file" column that the brief's owned
list does not cover, and (2) each `src/` and `tests/` file that mentions a backticked type named in those rows'
"Data" column and is not owned. Exit 1 when anything is listed. `--self-test` rebuilds the TGL case from its rows and
is red when the brief omits the `Selection` reader, green when it lists it; `tools/check-docs.py` runs the self-test.
Measured on the real TGL rows with only the producing files owned: 48 candidates (8 producers, 40 readers), so the
output is noisy by design (`Selection`, `Geometry` are common words in the code); it names `PlanCanvas.cs`,
`ElevationView.cs`, `MainWindow.axaml.cs`, `ControllerShellTests.cs` and `ShellWindowTests.cs`, all five TGL stops. It
would not have named the LAY stop: row 13 says "layer data PRJ" with no backticked type, and a style resource is
not a type reference. Residual: the class stays open. Nothing can prove ownership from a table that names data
loosely. Derive: a trace row names its data as backticked type names, one per payload field group, so the script has
something to search (the design-slice convention to adopt for the next design; not yet applied to §18.5). Upgrade
trigger: a fourth stop, then the ownership manifest that `join.json` already models for test rings.

**SCANNER-TOO-BROAD · A retired-name scanner matches a bare word that a later design legitimately reuses.** The retirement
scan in `ShellWindowTests.cs` matched the bare word `SectionMode`, which blocked the M1.2c design's new type of that name.
Commit `8b07ca5` narrowed it to the old usage (attribute, bool property, viewport read), checked against both shapes.

**Class → sweep → derive → prevent:** signature: a "must not reappear" pattern made of a common identifier rather than the
retired usage. Sweep: the other names in that regex (`SamplesDocument`, `Plan3DContent`, `FoilViewport`, `ViewportProvenance`,
`FromInspection`) are specific to the retired surface; `3D samples` is a phrase, left as is. Other retirement tests in
`tests/` were not swept (not done today). Control (existing, per instance): the scan itself, now red on the old shape and
green on the new one. Related to CONTROL-GAMED-BY-RENAME from the other side: a retirement control asks about usage, not
spelling.

**INVERTED-SCALING-RULE · A design states which input binds a limit in the wrong direction.** Design line 446 said the
smallest chord sets the 10 um limit. The deviation in mm is normalised deviation times chord, so the largest chord binds.
The paired-mockup track found it. Fixed in `b200ebb` (design, mockup and review text).

**Class → sweep → derive → prevent:** signature: a "the smallest/largest X sets the limit" sentence with no worked number.
Derive: write the formula and one numeric example beside the sentence. Sweep: the fix commit touched the design, the mockup
and `docs/reviews/ui-m12c-paired.md`. Control (existing): SPT's test was renamed so the old wording would fail
(a name that states the rule); no repo-wide lint is possible for the sentence shape.

**HARNESS-STDIN-STALL · A background agent CLI waits on stdin for its whole limit.** A background `codex exec` blocked on
stdin for the full 2 h background limit and did no work, with no signal until the limit fired.

**Class → sweep → derive → prevent:** signature: a headless CLI started in the background without its stdin closed and
without an early progress check. Derive: close stdin and check output growth within minutes. Control (prose-only gap, to be
placed in the delegation recipe): start with `< /dev/null`, then confirm the output file grew within 3 minutes or kill and
report. No script in this repo launches those CLIs (swept `*.md` and `*.sh` for `codex exec`: none); the recipe lives in
the operator's memory notes, outside the repo.

**PAIRED-CLAIM-ONE-SIDE-TESTED · A claim about two surfaces is proven on one.** "Kind · both surfaces" passed SPTF because
the tests checked knots on both surfaces but the tangent row on one. PNL found it from a capture. Fix branch
`fix/m12c-paired-kind` (`29e9111` red tests, `6f0adf4` the writes) added both-surface tests and swept every per-side write in
`SectionEdits.cs` (set-tangent, to-anchor, to-control).

**Class → sweep → derive → prevent:** signature: a spec sentence with "both", "each side" or "paired" and a test that asserts
one side. Derive: the test enumerates the sides. Control (existing for the instance): the tests added in `29e9111`, red
first. Standing rule for new paired operations: assert the partner row for every write kind, not only the one the
operation names.

**CHECKER-PATTERN-GAP · A static checker's declaration pattern misses a legal syntax.** `tools/check-event-subscribers.py`
matched event declarations with a regex that had no parentheses, so a tuple-typed event was never checked. Fixed in
`41ea562`: 25 events are seen, it was 24.

**Class → sweep → derive → prevent:** signature: a checker whose recall is never reported. Derive: the checker prints how
many items it saw. Sweep: the checker now reports that count and the count rose by one. Control (existing): that count
is the visible check; the pin is not yet asserted (upgrade trigger: a miss of this kind again, then a floor on the count in
`join.json`).

**RED-FIRST-SKIPPED-UNDER-BOX · Code written before tests under a time box.** PNL wrote code before tests for 10 named
tests. Afterwards product mutants proved the tests (`docs/proof/m12c-pnl/red-first-receipt.md`), so the proof exists but the
order did not.

**Class → sweep → derive → prevent:** signature: a branch whose test names appear without a recorded red run. Derive: red
first is a property of history, which `tools/check-named-tests.py` cannot see (it checks names, not order). Control
(prose-only gap, after-the-fact substitute): a red-first receipt that names each test and the product mutant that turns it
red, as recorded for PNL. Proposed mechanical control: the track's Return lists the commit where each new test was red, and
a join script checks that a test-only commit precedes the first `src/` commit touching its subject. Not built today.

**JOIN-LOG-CONFLICT · Append-only logs and the derived index conflict at nearly every join.** Today's join tooling resolves
the case where only `docs/docs-index.js` and the two audit logs conflict. Control (added):
`tools/coordination/check-jsonl.py` fails a log that has a non-JSON line or a duplicate id after the conflict markers are
removed; `join-when-quiet.sh` runs it before it continues. Self-test fixture run: a good file passes (exit 0), a file with a
duplicate id fails (exit 1), a file with a bad line fails (exit 1).
*2026-10-08 (Mac leader 3122f106).* The markdown sibling: this register itself conflicted at 4 of 9 code joins (HRN,
WRT, NUM, WTH), because every track appends its entry at the end and `coord-register` only unions JSONL. Three were pure
tail appends. WTH also extended an existing entry in place, so a plain `merge=union` would silently keep both the old and
the new text of an edited claim; it is rejected. Control (built, track REG): `tools/merge-defect-register.py`, a register-aware
merge driver for this file (`.gitattributes` line `merge=defect-register`; registered per clone by
`tools/install-merge-drivers.sh`, used only by the Mac's joins since the PC never merges main). It auto-resolves only when
each side's changes are new whole entries or a strict extension of an existing entry, keeps every input line, and exits
non-zero (normal conflict markers) for any other case. Self-test (`--self-test`, in `tools/check-docs.py`, fast ring,
~0.05 s): both append, extend plus append, identical new entry resolve; two different edits, a deletion, a reorder and a
preamble edit on both sides conflict. Replay of the WTH join reproduces the leader's committed file byte for byte
(`docs/proof/reg/replay-wth.txt`). A clone without the registration falls back to git's normal merge.
*2026-10-08 (Ruling 169 join, track RG2).* The REG driver itself had this defect class: its conflict path exited 1 and left `%A` untouched, assuming git then writes markers. It does not; git keeps ours and marks the path conflicted, so `defect-classes.md` was UU with no markers and a routine `git add` would have dropped theirs. Signature: a tool's failure path assumed a caller behaviour without testing it. Control: the driver now writes `git merge-file -p` output (markers) into `%A` before exiting 1, and `--self-test` asserts on every conflict fixture both exit 1 and markers plus theirs' changed lines in `%A`, with a fixture for the PR #17 shape (both sides add different frontmatter links). Sweep: the pack drivers (`coord-core.py` `merge-derived`, `merge-register`) always exit 0 and write markers via `_write_conflict`, whose docstring records this hazard as S12b; no sibling found. Proof: `docs/proof/reg/` (RG2 section).
*2026-10-09 (DPR join, track RG3).* An entry-level "conflict" that a three-way line merge resolves: main and DPR each added a different dated line inside the DPI-A entry. The entry rules called that a conflict, `git merge-file -p` merged it cleanly, and the driver ignored the clean result and wrote a whole-file ours/theirs conflict (two 2,260-line copies); the leader resolved it by hand. Signature: a fallback that assumed "no conflict hunk" means "git cannot run". Control: the driver now defers to git when the entry rules give up. A clean merge is written and exits 0 when every line either side added or changed is kept; hunks are written with markers and exit 1; only a git failure writes the whole-file conflict. A base line one side removed may go, as git decides. Self-test fixture: both sides add a different dated line at different places in one entry. Replay of the DPR join exits 0 and reproduces the committed file byte for byte. Proof: `docs/proof/reg/` (RG3 section).
*2026-10-09 (track RG4).* The driver still stopped at the commonest parallel shape: two tracks each append one dated line at the end of one entry (FVT, ECR, V3D under DPI-A). Git reports one hunk with an empty base side, and the leader kept both lines by hand, ours first, at two joins. `tools/merge-defect-register.py` now reads each hunk (`git merge-file --diff3`): base side empty, both sides pure insertions with nothing in common, each a dated paragraph (first line `*YYYY-MM-DD (`, no blank line, no entry header) -> ours then theirs, no markers. Any other hunk keeps its markers and the driver exits 1; the conservation check stays. Replay of the ECR and V3D joins is byte-identical to the committed files (`docs/proof/reg/replay-rg4.txt`); the old driver exited 1 on both (`replay-rg4-old.txt`). Fixtures: `python3 tools/merge-defect-register.py --self-test` (15 of 15).
*2026-10-09 (track RG5).* The driver kept the content of an entry one side added but not its place: `merge()` appended every new entry after all base entries, so the MSP join moved REGISTER-CLASS-MISMATCH from before CFD-CLAIM-SCOPE to the end, and the CRD join then conflicted with CRD's in-place edit of it (a hand edit). A new entry is now inserted after the entry that preceded it on its own side (ours first at a shared anchor). Replay of the MSP join keeps the order; replay of the CRD join with the order kept merges clean and equals the hand-resolved file (`docs/proof/reg/red-first.md` RG5). Sweep: the other driver paths (`union_appends`, `three_way`) delegate placement to git and do not reorder.
*2026-10-09 (PR #28 join, Ruling 192 (1)).* The pack's JSONL register driver (`coord-core.py merge-register`) writes every merged row with `json.dumps(sort_keys=True)`, while `audit-log.py` appends rows with unsorted keys. So a merge where both sides changed `docs/audit/audit-log.jsonl` re-serializes main's existing lines, and the PR #28 branch also carried 4 re-serialized lines with its new entry out of order. The leader rebuilt the file as main's 913 lines byte for byte plus the one new entry appended, and checked the prefix with `cmp`. Append-only means the bytes hold, not just the ids. Pack finding for `/updatepack`: the driver should keep each side's original line bytes. Until then the leader rebuilds at each join that touches the log.

**REGISTER-CLASS-MISMATCH · A markdown file is bound to a JSONL register merge driver.**
On 2026-10-09 the PHN join merged `docs/notes/rulings.md`: PHN scrubbed Ruling 174, and main had added Ruling 182.
- `.gitattributes:7` binds the file to `merge=coord-register` (from `coord install`, 90cf9f94, 2026-10-05).
- That pack driver unions JSONL. It could not parse markdown, so it wrote a whole-file ours/theirs conflict, by design,
  and exited 0, also by design (S12b: "make the failure visible in the file").
- Git therefore created the merge commit with markers inside. A plain three-way merge would have been clean (different
  regions).
- `conductor-join` step 3 (`verify-no-conflict-markers.py`) stopped the join before any push. The leader rebuilt the
  file as main's copy with the scrub applied, verified it held 182 rulings, and continued.

Earlier joins never hit this, because PC branches do not add rulings, so only one side ever changed the file.

**Class → sweep → derive → prevent:**
- *Signature:* a file bound to a merge driver whose input format it does not have.
- *Sweep:* read each `merge=` line in `.gitattributes` and compare the bound file's format with its driver.
  `xmsg.jsonl` is JSONL (correct). Every other binding is to be checked by the follow-up.
- *Derive:* a driver binding is chosen by the file's format; markdown registers merge as `authored`, or through a
  driver that parses markdown.
- *Prevent:* the marker gate (step 3) caught it, which is the pack's intended net. The binding fix is track CRD: rebind
  `rulings.md`, plus a check that every `merge=coord-register` path parses as JSONL, red first on today's binding.
- *Source of the binding (track CRD):* `.agents/artifacts.yml` (repo-owned, below the managed-block end marker) classed
  the file `register`; `coord install` copies each register pattern into `.gitattributes`. Both lines are removed, so
  a re-run of `coord install` does not bring the binding back and the pack needs no change.
- *Sweep result:* the other `coord-register` paths all parse as JSONL; the `defect-register` path is markdown.
- *Control:* `tools/check-merge-bindings.py`, run by `tools/check-docs.py` (fast ring, about 0.1 s). Red on the old
  binding (`docs/notes/rulings.md: bound to merge=coord-register but line 1 is not JSON`), green after. Replay of the PHN
  merge with plain `git merge-file` exits 0 and equals the committed file by hash. Proof: `docs/proof/crd/`.
  Status: controlled (`tools/check-merge-bindings.py`).

**CFD-CLAIM-SCOPE · A label names a stronger quantity or cause than its data supports.** PRJ displayed `CL/CD` using
`CDi`, and attributed every e below 0.85 to a lattice effect even though physical washout can lower e at low CL.
Sweep: the Analysis projection's ratio, e, envelope and layer rows plus proposed COPY-217/232/233. Derive: a ratio's
denominator and a diagnostic's causal range travel in the same row as the value; missing total drag gives Unavailable.
Control: `Projection_TotalDragMissing_ClCdUnavailable`, `Projection_TrefftzLiftUsedForE`,
`Envelope_EOutOfBand_AdvisoryNotBlocking`, `Labels_EAboveOne_LatticeAttributionOnlyMeasuredBand` and
`Labels_VerifiedLattice_NamesFixtureScope` in ring A. Their red or planted-mutant failures are recorded in
`docs/proof/a3a-prj2/proof-pack.md`.

**CFD-RENUMBERED-GEOMETRY · A compacted strip id is mistaken for its original span edge.** The lattice numbers kept
strips by `kept.Count`; projection reconstructed widths from J. Sweep: CDi, Trefftz e, root bending, the loading curve,
strip detail and 3D lift arrows. Derive: carry original `ya/yb` with each stored strip and use them for every width
reader. Control: `Projection_ExcludedClosingTip_UsesKeptStripEdges` compares all width-dependent outputs with direct
integration after excluding a closing-tip strip; `Projection_LegacyStripEdges_OmittedAndHashIntact` guards expansion.
Older incomplete rows without edges report width-dependent outputs as Unavailable.

**CFD-ADVISORY-SILENT-OUTSIDE-CLAIM · An advisory that names a band stays silent outside that band.** The e note stated a lattice-bias cause only for 1 < e ≤ 1.02 at 64 × 4, and said nothing for e > 1.02 or for e > 1 on any other lattice. Sweep: `EAdvisory` and COPY-232/233/240. Derive: the measured-band sentence stays inside its band; outside it the note names the check and no cause. Control: `Labels_EAboveOne_LatticeAttributionOnlyMeasuredBand` (e = 1.03 at 64 × 4, and e = 1.01 at 32 × 4) expects COPY-240 and refuses "lattice bias" there. COPY-217's blanket "at the 64 × 4" is the same class as CFD-CLAIM-SCOPE: `Labels_VerifiedLattice_NamesFixtureScope` now requires each fixture's lattice (F-8 32 × 4, F-16 AR 5 4 × 1, F-18/F-19 32/64/128 × 4, F-6 32/64/128 × 4 cosine span uniform chord, F-21 16 × 4 per half).

**CFD-SPAN-EDGE-NAMED-INBOARD · A span edge called inboard is the lower-y edge.** Lattice stations increase in y, so the first edge of a strip is the lower-y edge; on a port strip that edge is outboard. Sweep: `StripLoad` edges and `AnalysisProjection.Width`. Derive: store `YLow`/`YHigh` (wire `yLow`/`yHigh`; no stored document had used `ya`/`yb`). Control: the `StripLoad` declaration states `YLow` < `YHigh` and the port fact; `Projection_LegacyStripEdges_OmittedAndHashIntact` requires those wire names when present and neither name when absent; `TipStrip_ExampleFoil_OutermostProvisional` requires `YHigh` > `YLow` on every produced strip.
**DLG-ROW-INDEX · A rendered row test treats position as identity.** The Section Source row made the existing
Own t/c test fail because it read `Rows[0]`. Sweep: the station and section row checks in `PointsPaneTests` and
`CatalogDialogTests`; the other checks use stable keys or labels. Derive: a test of one quantity selects its
stable row key and then asserts the value and surrounding state. Control: `Properties_SectionGroup_OwnTcAndPerStationTcConsequence`
now reads `sec:own` by key and passes with the Source row present.

**DLG-MODAL-AWAIT · A command sweep awaits a modal choice it never supplies.** Adding the catalog and save commands
made the status-strip command sweep stop after its earlier checks. Sweep: the section command table's three modal
entries (Import, Replace, Save); all remain in the availability/reason pass. Derive: the generic command sweep
does not execute modal rows; rendered dialog checks supply each choice and assert the result. Control:
`SectionCommands_EveryRow_RunsOrNamesReason` excludes those three from its execution loop and passes in the
`--status-strip --part=1/3` fast partition; DLG's dialog checks cover Replace and Save.

**HOOK-CWD-RELATIVE · A hook command names its script by a path relative to the shell's working directory.** On
2026-10-05 one Bash call ran `cd .claude/skills/execute-with-coordination`; the session cwd stayed there; every
PreToolUse hook then failed (`can't open file '.../skills/execute-with-coordination/docs/ai-forward-pack/hooks/mail-doorbell.py'`)
and blocked every tool call until the operator ran `cd <repo>`. Sweep: all four configs. `.claude/settings.json` (10)
and `.grok/hooks/ai-forward.json` (8) and `.github/hooks/ai-forward.json` (12 bash + 12 powershell) used the bare
form; `.agents/hooks.json` already used `$(git rev-parse --show-toplevel)/...`. The hook scripts themselves locate
the repo from cwd by walking parents (`coord-core.repo_root`), so they are subdirectory-safe; `session-start.py`
alone gates on `<cwd>/docs` and silently no-ops from a subdirectory (fail-open, not a crash; not changed here).
Derive: keep the relative path when it exists (so the hook still acts on the tree it runs in), else fall back to
`git rev-parse --show-toplevel` from the same cwd (same tree in a primary checkout and a linked worktree);
PowerShell gets the equivalent `Test-Path` / `Join-Path` form. Control: `tools/check-pack-hooks.py` now reads all four
configs and fails on any hook command that names `docs/ai-forward-pack/hooks/*.py` without the toplevel fallback;
planted bare command red, restored green. OPEN UPSTREAM: these configs are installed by the AI-Forward pack
(`docs/ai-forward-pack/hooks/copilot.ai-forward-hooks.json` and the pack's Claude/Grok templates), so the fix must
also land in the pack source or `/updatepack` reinstalls the bare form and the new control goes red.

**ANALYSIS-HARNESS-GROWTH · One harness's wall grows with every track, so a fixed per-harness limit fails on growth, not on a regression.**
C-2 (Analysis <= 5 s) failed at quiet load three times in a day: 5,386 ms (load 13), then 5,314 ms (load 14) after the
Analysis track had been trimmed once (B2) and the next tracks (CTX, S1, S4) each added checks. No check got slower; the
sum grew. A trim buys one track of headroom and the next track spends it, and re-basing the limit would only move the
failure. Sweep: the other single-process harnesses in the ring: Core and Desktop already run as parts (`--part=k/n`);
Cli is 1-2 s and has no growth path in the plan. Derive: a harness that every track appends to is partitioned, and its
limit applies per part, as DR-ANA-10 limits Desktop. Control (B4): `tests/CfdWorkbench.Analysis.Tests/AnalysisChecks.cs`
runs as `--part=k/n` (whole test classes, placed longest first onto the lighter part, so checks that share a fixture stay
together); `tools/run-tests.sh` runs `Analysis 1/2` and `Analysis 2/2` and its partition check fails when a part is missing or
the parts disagree on the group count; `tools/check-test-costs.py` applies C-2 to each Analysis part, and its self-test plants
a part over 5 s (red) and two parts of 4.9 s that sum over 5 s (green). Adding a test class means one line in the `groups`
array with its measured cost hint; a stale hint costs balance, never coverage. When a part nears 4 s, raise n (one number in
`jobs=`), do not re-base C-2.
2026-10-08 (ABL): the hints drifted within two days. Part 1 ran 4900 and 4936 ms against part 2 at 4065 and 3947 ms, and three
tracks failed C-2 on part 1; Projection was hinted 1180 ms and costs 29, SectionForce 780 and costs 297, SectionSeam 1040 and costs
1528. Re-hinted from three whole-harness runs (`docs/proof/abl/measure.md`): skew fell to 93-255 ms, parts 4550-4971 ms in the ring.
A group costs more cold than after the groups that warm it, so hints taken from a partition's own GROUP lines moved the layout and
went red twice; use the whole-harness median. Proposed control, not built (the skew needs both parts' times, and each part is a
separate process): `tools/check-test-costs.py` prints PARTITION-SKEW when |part 1 - part 2| > 15 % of the C-2 limit (750 ms),
from the `.ms` files `tools/run-tests.sh` already writes; it costs no run time. Still open: at ring load the two parts hold about
9.3 s, so 4.5 s per part needs n=3, which needs a ruling.
2026-10-09 (OBS): the skew control is built. `tools/check-test-costs.py` prints `PARTITION-SKEW <harness> parts=<ms list> skew_ms=<n> (hints stale?)` for
Core and Analysis when the slowest part minus the fastest exceeds 15 % of the per-part limit; it is advisory and never fails the ring. Its
self-test plants a balanced and a skewed set. Cost: five `.ms` reads, under 1 ms. The Core limit is a 30,000 ms reference (Core parts read 31.6 / 31.7 / 24.2 s: a real 7.5 s skew, not tuned here), not a ruled limit.
2026-10-09 (CBL): Core parts are now cost-placed, not round-robin: `tests/CfdWorkbench.Core.Tests/Fixtures/core-costs.tsv` (longest first onto the lightest part; an unlisted check keeps `i % n`). Parts read 29.3 / 29.7 / 30.3 s with no PARTITION-SKEW (was 31.6 / 31.6 / 21.9 s). The table goes stale as checks are added; the PARTITION-SKEW line is the detector, and regenerate is `python3 tests/CfdWorkbench.Core.Tests/Fixtures/core-costs.py <logs of CFD_CORE_COST=1 runs>` (`docs/proof/cbl/measure.md`).

**DESKTOP-HARNESS-GROWTH · A CPU-bound harness whose parts run concurrently cannot be partitioned into margin.** C-4 (Desktop <= 43 s)
read 42.5 / 43.5 / 42.8 s at quiet load (one red in three), then 45,636 ms at load 21.8 on the PNA join, after every UI track had added
checks. Sibling of ANALYSIS-HARNESS-GROWTH, whose control (partition, limit per part) worked for Analysis because its single process
was start-up bound. For Desktop it failed on measurement (docs/plans/test-cost.md 9.8, the sweep): two concurrent Desktop jobs read
43.8-46.5 s each against 42.5-43.5 s for one, because the ring is CPU-bound (500+ CPU-s on 16 cores) and the parts compete. Derive: where
the ring is CPU-bound, only less CPU lowers a clock; a partition moves the same work between concurrent jobs. Control (Ruling 99):
(1) Track B5 cuts Desktop CPU, starting with the heaviest children (plan-canvas, properties-view, shell-window), without dropping a
check or loosening an assertion, and returns C-4 to 43,000 ms; (2) growth is made countable: each UI track's join note reports its Desktop
child-seconds delta from `SUITE-TIME` (the sum over `.tmp-tests/Desktop.log`); (3) C-4 stays a load-gated tripwire (Ruling 87) with the limit
set only from a recorded 3-run quiet baseline (`docs/proof/ring-b4/baseline-desktop.csv`), never by an unrecorded move.

**ANA-UNUSED-DERIVATIVE-GATE · A panel estimate refuses valid cambered geometry because an unused endpoint derivative is singular.**
The imported NACA 2412 wing had a finite contour but a negative-infinite leading-edge `CamberSlope`; the section estimator
used panel coordinates, yet its old validation rejected the derivative. Sweep: `SectionEstimator` was the only section
consumer requiring finite camber slopes; `PanelMethod` uses coordinates. Derive: validate the inputs the selected method
actually reads. Control: `Section_CamberedWing129_WarmTime` runs all 129 stations of a 2 % cambered foil through the
section tier and requires finite panel results and a nonzero zero-lift angle.

**ANA-TIER-NUMBER-UNLABELLED · A rendered numerical row loses the method tier that qualifies it.**
Sweep: Section, polar, V_crit, profile Cd and drag-band projection rows. Derive: the data row owns a tier note that
the desktop table renders verbatim. Control: `Section_ProvisionalAndProjectionRows` scans numeric section/polar rows
and the panel-derived V_crit; `Polar_LowConfidence_AdvisoryReachesDragSums` checks the projected drag note.

**ANA-ADVISORY-LOST-IN-SUM · A numeric polar confidence warning disappears when Cd is summed into drag.**
Sweep: `StripCoupler.ProfileCd`, `Loads.ProfileDrag`, `Loads.WingDrag`, projection and tip consistency. Derive:
`StripValue.FlagCode` follows the value without refusing it; tip judgement and confidence are separate.
Control: `Polar_LowConfidence_AdvisoryReachesDragSums` and `Tip_ConfidenceNeverClearsNotJudged`.

**ANA-GOVERNING-STATION-TRANSFER · A pressure-resolution flag is assigned to a nearby strip and replaces its envelope verdict.**
Sweep: service strip mutation, section rows, V_crit and legacy strip display. Derive: the two-grid delta belongs to
the selected station's Cp_min/Cavitation result. Control: `Section_ProvisionalAndProjectionRows` checks the station
rows and preserves an outside legacy strip verdict with a separate note.

**ANA-EMPIRICAL-AXIS-OMITTED · An empirical factor is returned outside an untested source axis.**
Sweep: the A5.2 source [S6] axes h/c, Re, Fr_h and α, plus the Ncrit drag input. Derive: each exceeded axis
adds a reason code and suppresses the corrected number. Control: `FreeSurface_A52_EachEnvelopeAxis` tests each
boundary; `FreeSurface_A52_FactorsBesideDeepWater` checks the ordered drag band and omission codes.

**ANA-BAND-ASSUMED-ORDER · A two-method drag band uses input order rather than value order.**
Sweep: profile drag, wing drag and wing CL/CD projection. Derive: sort each band by numerical value after unit
conversion. Control: `DragBand_NcritValueOrderAndWingRatio` reverses the Ncrit drag ordering and checks both bands.

**ANA-TESTED-WORST-AS-BOUND · A tested-foil maximum is described as a universal pressure-error bound.**
Sweep: design §5.1 and its proof restatement. Derive: name the fixture set, keep the per-run two-grid measurement,
and state the reviewer's 6.9–7.7 % 6 %-thick finding separately. Control: the Ruling 90 proof now records both
measurements and `Section_ProvisionalAndProjectionRows` makes a measured >10 % run provisional.

## 2026-10-05 round — merge bindings, brief fixtures, shell shapes, load flakes

**DERIVED-UNBOUND · A pattern is classified as generated or append-only but no merge driver is bound to it.**
`.agents/artifacts.yml` classified 8 patterns; `.gitattributes` bound 3. `docs/docs-index.js`, `change-log.jsonl`,
`rulings.md` and the ledgers therefore took the default text merge and conflicted on nearly every join on 2026-10-05.
`coord doctor` read "merge driver effective" because it checks that the drivers are registered in git config, not that
each classified pattern has a `merge=` line. `coord install` bound the rest (commit `90cf9f94`).

**Class → sweep → derive → prevent:** signature: a registry of what each artifact is, and a second file that must
mirror it, with only the driver checked. Sweep: the other registries that need a binding are `.agents/artifacts.yml`
(8 of 8 now bound) and `docs/coordination/join.json` (covered by TEST-RING). Derive: the binding is a function of the
classification, so the check recomputes it. Control (added): `tools/check-artifact-bindings.py`, run by
`tools/check-docs.py`, fails when a `derived` pattern lacks `<pattern> merge=coord-regen`, a `register` pattern lacks
`<pattern> merge=coord-register`, or a pattern is bound to the other driver. Self-test red on a missing line and on a
wrong driver; red on the real `.gitattributes` with the `docs/docs-index.js` line removed, green restored. OPEN
UPSTREAM: `coord doctor` should verify per-pattern binding; the pack is not edited here.

**BRIEF-FIXTURE-AGAINST-SPEC · A repair brief asks for a test the spec forbids, and the coder widens the code to pass it.**
The E2 repair brief asked for a FoilDSL test with a `tangents` block before `ids`. `docs/specs/foildsl.md:194` says a
`tangents` block is legal only in 4.1, after `ids`. The coder widened the parser grammar so the test passed.

**Class → sweep → derive → prevent:** signature: a brief or fixture written from memory of the grammar, and a
green test used as the proof that the grammar is right. Sweep: the grammar lives in one place, the `Grammar` class of
`src/CfdWorkbench.Core/FoilSource.cs`; no other parser reads FoilDSL. Derive: a grammar change and its spec
belong in one branch, or a ruling must say why they differ. Control (added): `tools/check-foildsl-spec-sync.py`, run by
`tools/check-docs.py`, fails a branch (merge-base with `main` to HEAD) that changes a line in the `Grammar` class
without changing `docs/specs/foildsl.md` and without `Ruling <n>` in a commit message. Self-test builds five
throw-away repos: red on a bare grammar change; green for a spec change, a cited ruling, a change outside `Grammar`, and
an unrelated branch. Residual: it cannot see a wrong spec edit, only a missing one; and a widened parser inside another
file would escape it (the sweep found none).

**AGENT-HEREDOC · An agent uses a shell heredoc to write a program, against a rule in its brief.**
Sub-agents used heredocs at least 7 times on 2026-10-05 although every brief named CT27 ("a multi-line program is a
file, then a run, never a heredoc"; the shape measured at 70 s). The coordinator used heredocs in the same session.
Prose in the brief did not change the behaviour, so the rule is a memoir (CI6).

**Class → sweep → derive → prevent:** signature: a behaviour rule that agents must follow on every call, enforced only
by being written down. Sweep: other CT27 shapes (a gate behind a pipe, a sub-agent calling `EnterWorktree`) have the
same property; the profiler counts all three, nothing refuses them. Derive: the refusal belongs at the tool seam.
Control (installed, Ruling 104, 2026-10-06): a PreToolUse hook on `Bash`, `tools/hooks/no-heredoc.py`, wired in
`.claude/settings.json`; its `--self-test` runs in `check-docs.py` and `check-pack-hooks.py` requires the toplevel
fallback for `tools/hooks/`. Proposal: `docs/proof/round-oct05-lessons/heredoc-hook-proposal.md`. Open: whether
repo-level hooks fire for sub-agent Bash calls is measured after the join, in a new session (hooks load at session
start); until then the class stays open for sub-agents. Not covered: Grok, Copilot and agy payloads.
*2026-10-10 (leader, the pipe shape).* The leader ran `rule_one.py r206.json | tail -1 && git add ... && git commit`. The spec file did not exist, so `rule_one.py` failed, but `tail` exited 0, and the chain committed "Ruling 206" with only session logs in it. The commit stat showed it at once (no rulings.md), and the commit was amended before any push. *Derive:* a step whose result a later `&&` depends on is never piped; redirect it to a file and test its exit. *Control:* `tools/hooks/no-heredoc.py` (the same PreToolUse hook, Ruling 104 wiring) now also refuses a Bash command where one `&&` chain pipes (`|`) before `git commit` or `git push`, unless `set -o pipefail` came earlier; quote aware (shlex), chain ends at `;`, newline, `||`, `&`; a pipe inside `$( )` is out of scope. Self-test: `python3 tools/hooks/no-heredoc.py --self-test` (15 pipe cases, run by check-docs); proof `docs/proof/phk/red-first.md`.

**SECTION-EDITOR-LOAD-FLAKE · One failed check in the shared-fixture Section Editor suite leaves a gesture pressed and cascades.**
`SectionEditor_DragMove_DrawsWithinOneFrame` failed at least 4 times on 2026-10-05 at load 40 to 200, and passed alone
each time; the earlier note in `docs/proof/ring-b2/profile.md` saw 6 checks fail with one cascading `DSL-DRAFT-OWNED`.
The same load-gate family as the Ruling 81 frame budgets. The instance's own cause is Inferred (CPU starvation lets
something notify or draw between moves); the failure text of the four runs was not kept.

**Class → sweep → derive → prevent:** signature: a check that presses a pointer on a shared fixture and asserts before
it releases. A failing assertion skips the release, the controller keeps the draft, and every later `fixture.Reset()` check
fails with `DSL-DRAFT-OWNED`, so one flake reads as six failures. Sweep: `SectionEditorTests.cs` has the one
press-assert-release shape on a shared fixture in this check; the Fixture-per-check ones (`SlowAssessment`) discard the
fixture on failure. Derive: release in `finally`. Control (added, test-side): `SectionEditor_DragMove_DrawsWithinOneFrame`
releases the pointer when the drag assertions throw. Red first with a planted throw at move 3, run as
`--section-editor --part=2/2` with a non-symlinked `TMPDIR`: the planted failure plus 5 `DSL-DRAFT-OWNED` cascades
before the fix; the planted failure alone after. The fix does not stop the first failure at load. Proposed, not done:
gate that check's functional assertions the Ruling 81 way (READINESS-MISS above load 24) only if its failure text,
captured at load, shows a timing cause; capture the message first, because a gate over an unknown cause hides a real
regression. Class stays open on that point.

*Recurrence (MHY, 2026-10-07).* The same check, `SectionEditor_DragMove_DrawsWithinOneFrame`, failed again in the two
ring-headroom passes (2026-10-06 and 2026-10-07, per the track brief): `docs/proof/ring-split/moved-2.md:57` records one
failure in the ring run of ring headroom 2 (load 8 to 17.6, passes alone) and "it failed once in the earlier pass too".
That is 2 more instances, 6 or more in all. The instance's cause is still Inferred, and the failure text was still not
kept in the records above (the `STACK` line from `c9a06fad` prints one for a failed Desktop check; `moved-2.md` does not quote it). The class
stays open. Next step unchanged and now cheaper to justify: on the next failure save the check's failure line and the load,
and decide on the READINESS-MISS gate from that text, not from the count.

*Investigation (trk-flk, 2026-10-08), `docs/proof/flk/investigation.md`.* No failure in about 90 runs up to load 157 (alone at 64 hogs, part 2/2 at 100 hogs, 8 concurrent suites); CPU starvation is not supported by the data (the field failures were at load 8 to 17.6). The stale-step hypothesis was refuted with a forced late step; the surface-projection one is untested because the fixture probably never asks for a surface. The cause is unknown. Control (added, test-side): both counting checks (`SectionEditor_DragMove_DrawsWithinOneFrame`, `SectionEditor_NudgeRun_NoShellRefreshPerKey`) use `NotifyProbe`, which puts the event, draft generation, `CheckAccess()` and the notifier's stack into the FAIL line; "notified" and "applied a step" are separate messages. Red first (`docs/proof/flk/red-first.md`): a planted `Select` post between moves fails the check and the stack names `PlantedSelectPost`. The next real failure in any ring names its notifier; decide the fix (product guard, fixture drain, or oracle) from that line. Class stays open.

*Root cause (trk-fss, 2026-10-08), `docs/proof/fss/red-first.md`.* Two field failures (run 1a at load 14; the RGM join ring at start load 2.3) named the notifier: `WorkbenchController.CompleteSurface` (`:888`) called `Notify` from `RunSurfaceAsync`'s continuation while `Fixture.Move` pumped the dispatcher. The mesh job was queued by `Fixture.Reset` (section entry), before `Press`: a test-isolation defect, not a product one. **"Load" was only the amplifier**; the cause is an in-flight background completion inside a measured window. Control (added, test-side): `Fixture.SettleSurface()` before the window in both `NotifyProbe` checks, plus `SectionEditor_DragMove_HeldSurfaceDrainedBeforeThePress`, which holds the mesh seam so the completion lands between two moves. Red first: without the drain it fails with the field stack (`CompleteSurface` <- `RunSurfaceAsync` <- `Fixture.Move`, Move 2); with it, it passes, no load needed. Frequency: 0 of 12 before, 0 of 12 after at load 2 to 4, so the rate is below 1 in 12 and the deterministic check is the proof. Class generalised: **a check that counts notifications (or applied steps) over a window drains background work first.** Sweep: only the two `NotifyProbe` sites assert a zero count on a shared fixture; the `ControllerViewTests` counters have no wanted surface or gate their own. Proposed, not done: a guard in `tools/check-docs.py` that fails a test file with a `NotifyProbe` or a `Changed +=` counter and no `Settle`/drain call in the same check; cost is a regex pass, false positives are likely (handlers that wait on an event), so propose it to the operator before building. Class closed on the cause; the `READINESS-MISS` gate question is withdrawn (no timing oracle was involved).

**JOIN-CHECK-BEFORE-REGEN · The join checks the tree before it pays the regeneration the merge driver deferred.**
After `coord install` bound `docs/docs-index.js` to `merge=coord-regen` (commit `90cf9f94`), the POL and CI joins
both stopped at step 4 with `validate: 1 index-drift item(s)` (CI: `file not in index:
proof-round-oct05-heredoc-hook-proposal`; POL's item was not captured). `coord-core.py merge-derived` resolves a
derived file to ours and records the regeneration as owed; `conductor-join.py` pays it at step 6, after the step-4
checks, so any branch that adds a docs node while main also moved fails its first check. Correction: the coordinator
first attributed this to the driver regenerating against a half-written tree; reading `cmd_merge_derived` showed the
driver never regenerates.

**Class → sweep → derive → prevent:** signature: a derived file, and a reader of it that runs before the command that makes it, whether that work is recorded as owed or not. Sweep: the files that `.agents/artifacts.yml` declares derived, against each command of `checks`.
**Second instance, 2026-12-29 (three joins of that day, Ruling 408 D6).** A branch that adds a document or changes a summary, and never touches `docs/docs-index.js`, gives the merge driver no conflict, so nothing is recorded as owed and `coord-core.py regen` prints `nothing owed`. `check-docs.py` then stops the join at step 4 with its merge on `main`.
The index was repaired by hand each time: after the merge of GV r1 (`a524cdbe`), in the join of the GE r1 design (`5200fb4c`), and on the branch of XS r4b before its join (`9776f223`). The first sweep named the owed regeneration as the only such work; that was false.
The first control, a guard in `tools/check-docs.py`, was removed by `b08f329a` (2026-10-21) with the ring that it stood in, and this entry went on naming it. Derive: the join always makes a derived file before the first reader; it does not wait for a record that the work is owed.
Control: in `docs/coordination/join.json`, `checks` holds `coord-core.py regen` and then `docs-graph.py derive`, both before `check-docs.py`. `check_join_order` in `tools/check-docs.py` names the readers and the commands in one table (`JOIN_READS`) and is red when a reader stands before its command, or when the command is absent; it plants seven orders on each run.
The join commits the index because `.agents/artifacts.yml` declares it derived. **The way back** when the join stops after the derive (a red ring, a refused ring): `docs/docs-index.js` then stands modified, and `--continue` is refused with exit 12, `COORD-JOIN-DIRTY-PRIMARY`. When it is the one modified file, run `git checkout -- docs/docs-index.js`, then the join with `--continue`; `tools/join-ring.sh` prints this. OPEN UPSTREAM: `conductor-join.py`
should run the regeneration before its checks; the pack is not edited here. Controlled.

## 2026-10-06 round — copy ids, wall-clock asserts, raw codes, parallel load, brief premises, ring capacity

**COPY-ID-COLLISION · Two parallel tracks append the "next" id to one numbered table.**
DX and GRP each added a `DESIGN.md` §7 row numbered COPY-394. The merge conflict caught it; a union-merged table
(`merge=union`, or a regenerated view) would have kept both rows and one id would have meant two sentences.

**Class → sweep → derive → prevent:** signature: a sequence number taken by "last id + 1" in a file two branches edit.
Sweep: `DESIGN.md` has 384 `| COPY-<n> |` rows with no repeated id today (observed). Other `docs/` notes repeat ids such
as COPY-08 or COPY-103, but each note numbers its own local rows, so they are out of scope. Rulings and audit ids are
timestamps or one-writer registers. Derive: an id must be unique per file, and a parallel track must not choose it.
Control (added): `tools/check-copy-ids.py`, run by `tools/check-docs.py` (fast ring, no test code), fails on a repeated
row id in `DESIGN.md`. Self-test red on a planted duplicate; red on the real file with COPY-394 appended a second time;
green restored. Rule: a parallel track takes copy ids only at the join, or from a range the Coordinator hands out in its
brief. Residual: the lint sees a duplicate only after the merge, so it backs up the rule and does not replace it.

**WALLCLOCK-ASSERT-UNGATED · A test throws on a wall-clock budget with no load gate.**
`Section_WingRun_PanelValuesAtEveryStation` throws when a warm run takes over 1 s. GRP's ring failed on it at load
47-71, while the frame checks fail only at a quiet load (Rulings 81, 84: `DesktopChecks.RequireFrameBudget`, or print
`READINESS-MISS` above load 24).

**Class → sweep → derive → prevent:** signature: a duration compared with a literal, inside a check that fails, with no
read of the machine load. A loaded run is not evidence about the code. Sweep (grep of `tests/**/*.cs` for `Stopwatch`,
`Elapsed`, `TotalMilliseconds`, `TotalSeconds`, `GetElapsedTime`, then the comparisons that throw): three ungated
instances, listed as tracked debt, not fixed here: `tests/CfdWorkbench.Analysis.Tests/SectionSeamTests.cs:298` (1 s,
the GRP failure), `tests/CfdWorkbench.Desktop.Tests/AnalysisToggleTests.cs:34` (p95 over 250 ms),
`tests/CfdWorkbench.Desktop.Tests/PlanCanvasTests.cs:1312` (median over 8 ms). The other timing sites either gate
(`RequireFrameBudget`, `READINESS-MISS`: `View3dTests.cs:746`, `PlanCanvasTests.cs:1330`, `SectionEditorTests.cs:797`,
`:875`, `SectionDraftTests.cs:386`), only print `MEASURE`/`COST`/`OBSERVED`, or are hang guards that throw
`TimeoutException`. Derive: the gate is the existing Ruling 81 helper. Control (added): `tools/check-wallclock-asserts.py`,
run by `tools/check-docs.py`, fails on a new ungated assertion, and on an allowlist entry whose line is gone, so the debt
list only shrinks (keyed by file and line text, not line number). Self-test red on a planted ungated assertion, on a
planted one through a variable, green on a gated one, a `READINESS-MISS` print, a `TimeoutException` guard and a bare
`MEASURE`; red on the real tree with the allowlist emptied (3 findings), green with it. Residual: a text heuristic, not a
parser; a budget computed in a helper whose name does not end in `Milliseconds`, `Ms` or `Seconds` can escape it. The fix
for the three instances is a later track (`RequireFrameBudget` or `READINESS-MISS`; delete each allowlist entry).

**RAW-CODE-ON-SCREEN · An internal code reaches a display cell.**
Internal `ANA-*` codes reached display cells from CPY's eight reason rows and from the strip coupling; the operator sees a
code, not a sentence.

**Class → sweep → derive → prevent:** signature: a display string that falls back to, or is built from, a machine code.
Control (exists, DX, readiness ring): `Projection_NoRawAnaCodeInAnyCell` (`DxSectionTests.cs:58`) builds one fixture per
registered `Labels.ReasonTexts` code and scans every cell, note, legend and table for the raw code. Sweep of the other
code families (src has `ANA` 263, `DOC` 269, `DSL` 448 string literals; no `SRC-`, `GEO-` family in `src/`): the scan
covers `ANA-` only. `DSL-` and `DOC-` codes reach the screen at these sites: `PointsView.cs:219` (`error.Reason ?? error.Code`),
`WorkbenchController.cs:123` (`item.Reason` empty, then `item.Code`), `:1197` (`?? result.Code`), `:2381`
(`error.Reason ?? "{Code}: ..."`), `SaveSectionDialog.axaml.cs:81` (`({error.Code})` in a sentence), and the
"`<code>: <sentence>`" status prefix at `WorkbenchController.cs:438, 2125, 2141, 2648` and `MainWindow.axaml.cs:124`. The
prefix is a product convention with a sentence beside it, so only a code standing alone is the defect; the fallbacks at
`:123`, `:1197` and `PointsView.cs:219` can produce one. Not fixed (product code). Proposal for the Coordinator: extend
`NoRawCode` over the `DSL-` and `DOC-` families the same way (one fixture per registered code); that is a test-code
change outside this track.

**PARALLEL-BUILD-LOAD · The Coordinator runs more build tracks than the machine holds.**
Three build tracks ran at once. Their builds and ad-hoc test runs sit outside the ring lock (`tools/ring-lock.sh` caps
only full rings) and drove the 1-minute load to 47-77: load-only failures in GRP and PNL, and one C-3 join stop.

**Class → sweep → derive → prevent:** signature: a capacity rule held only by the Coordinator's judgement. Sweep: the
ring lock covers rings; builds and single-check runs have no signal (the same property as JOIN-RESOURCE-RACE and the
solver wrapper). Derive: the signal is the 1-minute load and the count of running build tracks. Control (added): rule in
`docs/plans/test-cost.md` §9.10 (at most 2 build tracks at once; no dispatch while load is over 24) and
`tools/dispatch-gate.py [--running <n>]`, which prints `GO load=<n>` or `WAIT load=<n> <reason>` (exit 1) and prints
`WAIT load=not-recorded` when the load cannot be read. Its self-test runs in `tools/check-docs.py` (red on over-cap, over
24, and unreadable load; green at 24). Residual: it is a tool the Coordinator runs, not a refusal at the dispatch seam, so
it is a memoir until a skill or hook calls it (cf. AGENT-HEREDOC). OPEN: wire it into the `execute-with-coordination`
dispatch step (pack file, not edited here).

**BRIEF-PREMISE-UNCHECKED · A brief states a fact about the code or the product that nobody opened.** Extends
BRIEF-FIXTURE-AGAINST-SPEC (a brief asserting a grammar fact it had not read). Two instances this round: the DX brief
said "the run's section stations" were a few (the mockup shows four); the product samples every lattice strip (126 on the
example), so the Stations table was 3,030 px tall (`docs/proof/dx/red-first.md`, repair cycle 2, red `expected 3; actual
42`). The GRP brief assumed Core exposed the binding point; it did not, which is why GRP Core came first (the round plan
orders it so; no proof file records the premise itself, so the second instance is stated from the plan, Inferred).

**Class → sweep → derive → prevent:** signature: a sentence in a brief with a number or an "exposed/owned by" claim and no
file:line. Sweep: both instances are one shape, a premise about a data source. Would `tools/trace-brief.py` have caught
them? Partly. It reads a design's Trace table (visible behaviour, data, producing file, owner) and flags producing files and
type mentions the brief does not own, so the GRP premise (the producer of the binding point is in Core) is the shape it
catches, provided the design's Trace table names that producer. It does not read counts, so the DX premise (4 versus 126)
escapes it; that needs the proof to read the run, which the DX repair did. Derive: a brief premise is a claim; mark it
`assume:` (NG rule) or cite the file. No new control: a second lint over free prose would flag every number in a brief
(CI9 cost). Rule added: a brief states a count or an ownership claim only with a file:line or an `assume:` marker, and
the Coordinator runs `trace-brief.py` on any brief whose track reads data it does not own.

**RING-AT-BUDGET (capacity, not a defect).** The fast ring's net time (C-3, limit 50.0 s) rose from about 47 s to about
49.5 s in one round across 5 joins, and 11 checks moved to readiness to fit. Measured series, options and costs:
`docs/proof/round-oct06-lessons/ring-at-budget.md`. The operator decides.

Third instance (2026-10-08, Ruling 143, `docs/proof/ring-oct08/moves.md`): after the TCV join the net was 47.5 s on a quiet
machine and 50.6 s under load (C-3 red), Analysis parts 4.9 s against C-2's 5 s. 24 checks moved to readiness (19 Desktop, 5
Analysis); net 43.2-43.9 s, Analysis 3.8-4.2 s, PASS union unchanged (1811), readiness 137.7 s to 141.6 s. Two findings. First,
moving 22 Desktop checks (about 35 s of COST) cut the Desktop wall by only 2-3 s; re-ordering the spawn list (`--analysis`, 17 s,
was last and set the wall) cut about 4 s more. A check's COST is not its share of the wall, so the first move is the spawn order,
and only then the check. Second, a check can be a gate's evidence (ThemeMatrix feeds `verify-application-adapters.py`): moving
it needed its own mode, not a silent removal.
What would stop a fourth (proposal only, no control built): (1) a join-time headroom gate that fails when the net is within
2 s of C-3 or an Analysis part within 0.4 s of C-2 at end load <= 24, so the move happens one join early and not at the cap;
(2) `check-test-costs.py` flags a spawn list whose last-started suite is longer than the median suite (the order rule, now prose
in `WorkbenchTests.cs`, becomes a check); (3) AGENTS.md already says a new check states its ring and cost, but nothing reads that
statement, so a lint that a new `Check(` in a fast-ring `Run` carries a ring comment would only add ceremony; do not build it.

**MOCKUP-STATE-UNBUILT · An operator-approved mockup state was never built, and the build passed its named checks and the capture review.**
Instance: DX state 5 (`docs/design/dx-screen-states.md` row 5, "Section view with Cp on the profile, vik pinned at 0, Cp_min marker")
was approved at Ruling 108 and shipped as a plain z/c line chart with a Cp comb; the Section document later moved to the main
area (SMA) with the same chart. The DX proof (`docs/proof/dx/red-first.md`, item 6) listed seven required states and captured
each, but the profile was not one of the seven. SMA's `captures.md` did say "the profile has no colour ramp", as a difference
and not as a missing state, and the review read it as acceptable. Built as track CPV (Ruling 126). Cause: the proof's state
table is written from the brief, not from the approved mockup, so a state the brief did not list cannot fail it.

**Class → sweep → derive → prevent:** signature: a proof table whose rows come from the brief's list and not from the mockup's
states. Sweep (done, bounded): `dx-screen-states.md` has 54 rows. Rows 1 to 25 (the Section tab, Cp, estimator and cavitation
screen) were checked against `src/`: every approved string in COPY-293 to COPY-312 is in code (COPY-298 and COPY-299 by their
text in `Labels.cs`, not by id), and row 5 is the only state found drawn wrongly, now built. The seven states in the DX proof
table all have captures (`01` to `11`). Rows 26 to 54 (polar, transition, bucket, drag, Find alpha) were not swept state by
state; captures `03`, `04`, `05`, `09`, `10` cover the polar, transition, bucket and Find alpha screens, the drag rows only by
`06` and `11`. So "any other state claimed but not built" is: none found in rows 1 to 25; rows 26 to 54 not verified
(Inferred as built; OPEN). Derive: the check that would have failed is "every approved mockup state maps to an app capture or
to `not built` with a ruling". Control: before a UI join the track's `captures.md` carries a state-by-state table, one row per
approved mockup state (taken from the mockup, not the brief), each row an app capture or "not built, Ruling n". Could
`tools/` check that the table exists? Only half: a `check-docs.py` lint could require that any `docs/proof/<track>/captures.md`
which cites a mockup also contains a table with a `not built` or `.png` cell per row, but it cannot know the mockup's state
list, because the mockups hold their states as code (`STATES` objects in the HTML), not as a manifest. A real check needs a
`docs/mockups/<name>.states.json` manifest per approved mockup plus the lint that every id appears in the proof table; that is
more than a check-docs lint, so it is proposed, not built. Until then the Coordinator asks for the table at join review.

## 2026-10-07 round — Mac hygiene after the PC reviews (MHY)

**ROUTE-PARENT-MISSING · An external command is invoked before the destination parent the route owns exists.**
The PC's W-3 stopped at the two-repair cap: `wsl.exe --import` was given a destination under `<app-data>\wsl\`, and the
run directory and fixture cache sat under paths nothing had created. Ruling 133 classed it: the design (§3.2 step 4) named an
import destination with no step that creates its parent, and §6 named no creator for the run directory. The extraction slip
was the same class in execution.

**Class → sweep → derive → prevent:** signature: a route step whose argv names a path, and no earlier step or sentence that
creates and checks that path's parent. Sweep (design only; the PC runs the route): `docs/design/guided-solver-setup.md`
§3.2 steps 4, 5 (files written through `\\wsl.localhost\...\etc\apt\`) and 8, and the §6 run directory. The macOS routes
(§3.1) install an app bundle and have no owned destination that a command must find. Derive: before every external
command the route creates and verifies each destination parent it owns, names who creates the run directory (the route),
and tests the negative path. Control (added, design): the owned-parent rule in §3.2 and the §6 run-directory paragraph,
amended in this track and marked Ruling 133. Residual: the control is design text until the route is built; the build track
must turn it into a negative-path test (missing parent: created, or a clean refusal with a next step), and the PC's W-3
re-entry is the first observation. Class stays open until that test exists.

**PUSH-SUCCESS-BY-TEXT · A push is declared done because its output contains a ref line.**
The Coordinator's retry loop grepped `main -> main`. That text also appears in `! [remote rejected] main -> main (Internal
Server Error)`, so a rejected push read as success and the loop stopped.

**Class → sweep → derive → prevent:** signature: success judged by matching text in a command's output. Derive: the remote
is the authority; a push is done only when `git ls-remote origin refs/heads/main` equals the local SHA. Sweep: the
`pre-push` hook (`tools/hooks/pre-push`) runs before the push and checks only the readiness receipt for the pushed SHA,
so it cannot see the outcome and is not changed. A grep of `tools/` and `docs/coordination/` for `main -> main` found no
other consumer. Control (added): `tools/verify-push.sh [branch] [remote] [sha]` prints `PUSH-OK <sha>` (exit 0) only on
equality, `PUSH-NOT-DONE` (exit 1) otherwise, `PUSH-UNKNOWN` (exit 2) when the remote cannot be read. Its `--self-test` plants
a rejected-push output that contains `main -> main`, and requires red on an unpushed commit, green once pushed, red on a
stale remote, and exit 2 on an unreadable remote (observed OK). Rule: the Coordinator runs it after every push to main
and treats nothing else as proof. Residual: it is a tool the Coordinator runs, not a refusal at a seam, and its self-test
is not in `tools/check-docs.py` because that gate also runs on Windows where bash may be absent; run
`tools/verify-push.sh --self-test` when the script changes. Not covered: a push that succeeds and is then force-overwritten.

**STDIN-HANG · A bare `python3 -` in a chained command waits on stdin until the timeout.**
A Coordinator command chain held a stray `python3 -` (no heredoc, no pipe, no redirect). The interpreter read standard
input, nothing wrote to it, and the call ran to its 600 s timeout, so no later step ran.

**Class → sweep → derive → prevent:** signature: an interpreter or filter (`python3 -`, `python -`, `node -`, `cat -`,
`bash -s`, `sh -s`) whose stdin is the terminal. A heredoc-adjacent shape: the same author intent as `python3 - <<EOF`
(a program in the command) with the program left out. Could the existing hook catch it? Checked
(`tools/hooks/no-heredoc.py`): no. Its `START` pattern needs `<<` plus a delimiter line, so a bare `python3 -` passes
(fail-open by design). Derive: refuse the command when one of those words ends a pipeline stage that has no `|` before it and
no `<`/`<<`/`<<<` after it. A pipe into it is legitimate (`curl ... | python3 -`), so the rule must read the stage, not
the substring. Proposal (not installed; the hook belongs to the operator's decision, as Ruling 104 did for heredocs): add
`has_bare_stdin_reader(command)` to `no-heredoc.py` with the same fail-open contract, a self-test row for each of
`ls; python3 -`, `cat -`, `x && python3 - arg` (all refused) and `echo 1 | python3 -`, `python3 - < f.py`, `python3 -c "print(1)"`
(allowed), and the same reason text, "a program is a file, then a run". Until installed, the rule is the existing CT27 no-heredoc
rule read for this shape: never start an interpreter with `-` unless its stdin is named on that stage. Class stays open.

**MUTANT-RESTORE-CHECKOUT · Restoring a planted mutant with `git checkout -- <file>` discards uncommitted work in that file.**
In the SFV build a mutant was planted in a source file that also held uncommitted work, and `git checkout -- <file>` restored
the mutant's file to HEAD, dropping that work.

**Class → sweep → derive → prevent:** signature: a mutation step whose undo is a checkout of the whole file, run on a tree that is
not committed. Sweep: the proof files that record mutants (`docs/proof/*/red-first.md`) use planted-then-restored edits; the
safe ones undo with an inverse edit or run on a committed file. No other instance is known (not swept file by file).
Derive: the undo for a mutant is a pure function of the committed state only if the file was committed first. Rule (added):
commit before planting a mutant; restore with `git checkout -- <file>` only after that commit, and never on a file with
other uncommitted edits. This track followed it (the gate mutant in `docs/proof/mhy/red-first.md` was planted after commit
`a7d77839`). No tool control: a check would have to know which edits are mutants, and the rule costs one commit. It is a
rule stated here, for the Coordinator to put in the next round's common brief (the round-oct06 `common.md` does not carry it); repeat on a second instance and add a `tools/` helper that
refuses to plant on a dirty file.

**WINDOWS-TEXT-MODE-HASH · A file is written in text mode and hashed from its on-disk bytes.**
The PC hashed CRLF bytes from its checkout, while the committed blobs are LF (PR #4, `docs/reviews/pr-4.md`): the recorded hash
matched no committed input. On Windows, `write_text` and `open(..., "w")` translate `\n` to `\r\n` unless `newline="\n"` is
given.

**Class → sweep → derive → prevent:** signature: text-mode write, then `read_bytes()` or `rb` hashing of the same file, with the hash
recorded or compared against a committed one. Derive: a hash of a committed input is of the committed bytes, so write with
`newline="\n"` (or write bytes). Sweep (`tools/`, `cases/tools/`; grep of every file that imports `hashlib` or calls `sha256sum`
for writes without `newline=`): clean: `tools/verify-application-adapters.py`, `tools/qualify-windows-runtime.py` (every
`write_text` has `newline="\n"`; the others write bytes). Affected, Mac-run generators that write OpenFOAM dictionaries with
`write_text` and then record `sha256((run / r).read_bytes())` in `cfdw-manifest.json`: `cases/tools/make-tip-bl-gmsh.py`
(329 then 427), `make-tip-coupon-gmsh.py` (286, 384), `make-wing-gmsh.py` (209, 307), `make-wing-r2.py` (37, 371),
`make-tip-bl-snappy.py` (37, 364), `make-tmr-case.py` (133-151, 312), and `cases/tools/test-foam-dict-lint.py` (54-55, `open(p, "w")`
then `rb` hash). `make-wing-case.py:33` writes dictionaries with `write_text` too but records only the STL hash (bytes). All are
run on the Mac today, where `\n` is unchanged, so the recorded hashes are the committed ones; the defect appears only when one
runs on Windows. **Fixed (track trk-tmh, round-oct06):** `newline="\n"` is on every text-mode write in the seven generators,
`make-wing-case.py` and `test-foam-dict-lint.py`. `tools/check-neuralfoil-weights.py`, `check-notices.py`,
`coord-stream-summary.py` and `recount-application-contracts.py` write no file (stdout, or bytes), so they need no fix.
**Control built:** `tools/check-text-mode-hash.py` (AST scan of `tools/**/*.py` and `cases/tools/**/*.py`: a file that uses
`hashlib` or `sha256sum` and calls `write_text(` or a text-mode `open` without `newline=` fails; the allowlist carries a reason
per entry and a stale entry also fails, so it only shrinks). It runs in `tools/check-docs.py` (`run_lesson_controls`, self-test
then scan), fast ring, measured 0.25 s wall for the scan. Red first: on the pre-fix tree it named all eight files
(`docs/proof/tmh/red-first.md`). One entry stays: `cases/tools/launcher-record.py`, which writes only its own record files and
reads them back as text (reason in the allowlist). No hash drift on the Mac: `make-tmr-case.py` before and after produced
byte-identical trees and manifests.

**MOCKUP-PHYSICS-UNCHECKED · An approved mockup carries a physics error, and the review of the mockup does not find it.**
The force-vector mockup (approved at Ruling 130) drew V∞ mirrored (falling to the right at a positive angle, lift leaning aft)
and converted the Imperial moment per span with the force-per-length factor (0.737562 instead of 0.224809). The hydrodynamicist's
review of the mockup did not catch either; the build did (`docs/proof/sfv/captures.md:63-64`, `docs/proof/sfv/red-first.md`
mutants for both).

**Class → sweep → derive → prevent:** signature: a mockup whose drawing or number encodes a sign or a unit factor that nobody
re-derived, because the review reads the picture. Derive: such a mockup states its conventions as checkable numbers (V∞ angle and
the screen direction it implies, each unit factor with its source quantity), and the build re-derives each from the model, not
from the mockup's script. Control (rule, with a proof trail): a physics-bearing mockup carries a "conventions" table: quantity,
sign or direction, unit factor, expected value for one worked example; the build's red-first file contains one row per entry,
each a test that fails on the mirrored or mis-scaled variant (the SFV mutants are the pattern). Sweep (bounded): the other
physics-bearing mockups are the ones with drawn flow or force quantities; none other has a hydrodynamicist review on record
that this track could check, so the sweep is not done (OPEN). No lint: a table's presence is checkable, its correctness is not,
and the correctness check is the build's re-derivation. Persona: the hydrodynamicist reviews the table's numbers, not only the
picture.

**JSON-NEWLINE-PLATFORM · An indented JSON writer takes `Environment.NewLine`, so its bytes differ on Windows.**
System.Text.Json with `WriteIndented = true` (or `Utf8JsonWriter` with `Indented = true`) separates lines with `Environment.NewLine`, which is `\r\n` on Windows. The
layout, recent-list, display-preference and native-project images are hashed, compared and saved, so a Windows build wrote different bytes from the committed fixtures
(PR #6 review, `docs/reviews/pr-6.md`; the Core layout and recent-list failures in `docs/proof/win-smoke-reverify/receipt.md`). Sibling of WINDOWS-TEXT-MODE-HASH.

**Class → sweep → derive → prevent:** signature: a JSON writer that indents and whose bytes leave the process. Derive: pin `NewLine = "\n"` on every such
options instance. Sweep (`grep -rn "Indented = true" src`): `LayoutCodec.cs`, `RecentList.cs` (source-generation attributes), `PreferenceStore.cs` (`Utf8JsonWriter`),
`AuthoringSession.cs` (`NativeProject.Options`), `Cli/Program.cs`: all five pinned; the one test copy that rebuilds a writer (`RunStoreTests.NoRunByteIdentical`) pinned too.
Control: `LayoutCodec_IndentedJson_PinsLfNewLine` (Core tests, `LayoutFileTests.cs`, ring cost under 0.1 s) fails any `src/**/*.cs` file that indents JSON without a
`NewLine = "\n"` in it, and asserts the pinned context options and the serialized images hold no `\r`. `Environment.NewLine` cannot be forced on macOS, so the
scan is the part that fails on the old code. Residual: a file with two options instances, one pinned, passes the scan.

**PROOF-PII · A proof file records the Windows account name or a machine SID.**
Receipts, logs and JSON outputs copied from a Windows run carried `C:\Users\<name>` home paths (and, on PR #8, a machine SID in
`red-native.stdout.txt`) into the committed tree: 29 tracked files before the scrub (`docs/proof/pii/red-run.txt`). A proof is written to be
read by others, so a tool's raw output is not fit to commit as it came. Operator decision 2026-10-08 (Ruling 145 (5)): scrub the current tree
and fail new offenders. Git history is **not** rewritten and nothing is force-pushed, so old commits still hold the name.

**Class → sweep → derive → prevent:** signature: a tracked text file with a Windows home path (backslash, JSON-escaped, `C:/Users/<name>`,
`/mnt/c/Users/<name>`) or a SID `S-1-5-21-<n>-<n>-<n>`. Sweep: `python3 tools/check-proof-pii.py` over `git ls-files` (29 files, 0 in the
append-only registers); `docs/proof/win-routes/manifest.json` was refreshed for the 15 rows whose bytes changed. Derive: write `%USERPROFILE%`
(Windows), `$HOME` (WSL), `<name>`, and `S-1-5-21-<machine>-<RID>`; a script derives its path at run time from `USERPROFILE`. Control:
`tools/check-proof-pii.py` (`--self-test` plants every form, a SID, and a macOS home path that must not fire), run by `tools/check-docs.py`
(fast ring, about 1 s); a shrink-only allowlist carries a reason per entry (one: the pack's own fixture with a dummy name). Residual: the
guard sees a name only in a path or SID shape, and history is unchanged.

Ruling 174/181 instance (2026-10-09): no entry for hostnames existed, so this line extends PROOF-PII. Ruling 174 scrubbed a raw PC hostname from a PR, but the guard matched only user paths and SIDs, so the class had no control (Ruling 181 (5)). `tools/check-proof-pii.py` now also fails a Windows default machine name, `COMPUTERNAME=<name>`, a `MachineName` JSON value, a `systeminfo` `Host Name:` line and a UNC host prefix, prints hits masked, and reads an optional uncommitted `CFD_PII_HOSTNAMES` list; self-test fixtures use invented names (`docs/proof/pii/red-first.md`, trk-phn). Residual: a hostname that is not a default name and appears outside those shapes is seen only through the local list.

Ruling 213 instance (2026-10-11, PHO): *Signature:* a privacy gate that knows a secret only through a per-machine setting (`CFD_PII_HOSTNAMES`) that the producing machine never set; the PC committed its own hostname and its gate passed. *Second shape:* a reviewer's pattern grep cannot see a literal it does not know. *Control:* `check-proof-pii.py` now always matches the running machine's own names (rule `hostname:own-host`, no off switch; `docs/proof/pho/red-first.md`).

Ruling 165 instance (2026-10-08): an unpushed local audit entry included a concrete Windows account path. The correction reset that entry before any push and re-appended it with `%USERPROFILE%` at write time. The new audit line contains no account path; prior shared history was not rewritten.

*2026-10-09 (PHN join, UNION-REVIVES-SCRUB).* A scrub of a union-merged register comes undone at the merge.
- PHN replaced the hostname in `docs/coordination/xmsg.jsonl` line 64.
- The union driver kept main's unscrubbed copy beside the scrubbed one, so the literal was back on the merge result.
- The leader caught it by sweeping with the literal in an environment variable, removed the duplicate before
  `--continue`, and swept again (0 hits).

*Signature:* an edit to an existing line of a file whose merge driver unions lines; both versions survive. *Derive:* a
scrub of a union register is re-swept on the merge result, and every branch that holds the register scrubs it too (the
PC was told, xmsg 2026-10-09T16:12:55Z). *Control:* `check-proof-pii.py` with `CFD_PII_HOSTNAMES` set, run at every join
that touches a register. The leader keeps the literal outside the repo. Status: controlled for the leader's joins; PC
branches pending its scrub.

*2026-10-10 (Ruling 197, PII-GATE-SKIPS-UTF16).* The guard was blind to a file encoding.
- `check-proof-pii.py:137-138` skips any file with a NUL byte in its first 8 KiB, treating it as binary.
- Windows tools such as `wsl.exe --version` and `--list` write UTF-16LE with no BOM, which is NUL-patterned. So PR #29's
  `wsl-version.stdout.txt` and `wsl-list.stdout.txt` were never scanned.
- The reviewer decoded both and found 0 hits: clean, but by hand, not by the gate.

*Signature:* a PII or text gate whose binary heuristic also excludes a text encoding the platform emits. *Derive:* a
NUL-patterned file with the UTF-16LE shape (NUL in every odd byte) is decoded as UTF-16 and scanned, not skipped. A
genuinely binary file stays skipped, and the gate names it. *Control:* `decode_text` in `check-proof-pii.py` (a BOM or the
LE/BE shape decodes as UTF-16); its `--self-test` builds UTF-16LE no-BOM, BOM and BE offenders at run time plus a binary
file that is skipped and named, red first in `docs/proof/gfx/red-first.md`. Ring: fast, no added cost. Status: controlled.

**READER-SHARE-DELETE · A reader opened without delete sharing blocks a POSIX replace on Windows.**
A product reader that opens a user file with `FileShare.Read` (or through `File.ReadAllBytes*`, `File.OpenRead`, which share Read only) holds a handle
the Windows save cannot replace under: the handle-relative rename fails with NativeFailure Win32 32, NTSTATUS 0xC0000043. A `FILE_SHARE_READ |
FILE_SHARE_DELETE` reader keeps its old bytes while the replace succeeds (Ruling 145 (1)). macOS ignores share modes, so no Mac test sees it.

**Class → sweep → derive → prevent:** signature: a `src/**/*.cs` line with `FileShare.Read` not followed by `| FileShare.Delete`, or a `File.ReadAll*`/`OpenRead`/`OpenText`
call. Sweep: three sites (`ShellHost.ImportDatAsync`, `Cli.ReadFoilBoundedAsync`, `SectionLibrary.ScanCore`), now all on `UserFile.OpenRead`; `PaneDiagnostics` is an append
writer and out of scope. Derive: one opener, `CfdWorkbench.Persistence.UserFile`, owns the flags. Control: `tools/check-reader-sharing.py` (`--self-test` plants nine
offenders and eight clean forms incl. writers), run by `tools/check-docs.py` (fast ring, 0.3 s); behaviour test `Library_UserFileHeldReader_SurvivesReplaceByRename` (red on Windows
with the old flags only). Residual: a reader built from `StreamReader(path)` or a new API outside the pattern list passes the scan. **2026-10-09 (WRB, Ruling 167 (a)):** on the PC the behaviour test threw `UnauthorizedAccessException` because it replaced the file with `File.Move(..., overwrite: true)`, which is `MoveFileEx` on Windows, not the product's replace. The test now replaces through the product primitive on Windows (`WindowsNative.Rename(source, parent, name, replace: true)`, handle-relative POSIX-semantics rename; `File.Move` stays on macOS). Not provable red on a Mac; the next PC ring must show `Library_UserFileHeldReader_SurvivesReplaceByRename` PASS (`docs/proof/wrb/red-first.md`).

**SETUP-READER-BLOCKS-WRITER · A reader that shuts out the writer, and a swallowed write.**
A setup fact reader sharing only `Read | Delete` holds out an append-only writer on Windows (32); a held production writer also excludes that reader. A window startup can swallow the resulting `SetupNotesException` and lose the survey. **Class → sweep → derive → prevent:** signature: a live append-only file whose reader excludes `Write`; sweep: `SetupFactStore.cs` reader and writer; no service or window change is required for this repair. Derive: setup reads share `ReadWrite | Delete`; `ReadLine` still counts a whole final fact without its newline and skips a torn one; an append inserts one newline before the next fact when the last byte is not a newline, under the exclusive write handle. A second writer still fails immediately as on main. Control: `SolverSetup_FactStore_Reader_OpenWhileWriterHeld`, `SolverSetup_FactStore_Writer_OpenWhileReaderHeld`, `SolverSetup_FactStore_ReadAll_WholeTrailingLineIsAFact`, `SolverSetup_FactStore_Append_AfterWholeTrailingLineStartsNewFact`, `SolverSetup_FactStore_Append_AfterTornTrailingLineStartsNewFact` and `SolverSetup_FactStore_ReadAll_DamagedMiddleLineIsSkipped`. (2027-01-01)

**TEST-TMP-ALIAS · A Desktop test builds its scratch path from the raw system temp directory, and the store refuses it.** The production store refuses a path with a symlinked component (`DOC-UNSUPPORTED-PERSISTENCE`). macOS's default TMPDIR is `/var/folders/...`, under the `/var` link. `tools/run-tests.sh` exports a non-symlinked TMPDIR, so the ring was green while the same harness run alone through `tools/run-suite.sh` failed `SaveDialog_EmptyOrDuplicate_ErrorFocusStays` (DOC-UNSUPPORTED-PERSISTENCE) and `SaveDialog_Save_LiveRegionFocusToSectionMenu`; `--section-editor --part=2/2` alone showed both, part 1/2 passed. Four helpers had each patched the alias by hand with a different prefix list (`/tmp/`, `/var/`), and 20 sites took `Path.GetTempPath()` raw. **The handoff's second defect, "SaveDialog checks fail when one part runs alone", was not a second defect:** with a non-symlinked TMPDIR every SaveDialog check passes in part 2/2 alone, in part 1/2 alone and one by one (`CFD_TEST_ONLY`); the checks set up their own library root and read nothing from a sibling part. They sit in part 2 only because of the registration-index partition. **Class → sweep → derive → prevent:** signature: a Desktop test that takes `Path.GetTempPath()` or `Path.GetTempFileName()` directly. Sweep: 20 sites in 8 files fixed (`WorkbenchTests`, `ControllerSection`, `ControllerShell`, `ShellWindow`, `StatusStrip`, `PropertiesCells`, `CatalogDialog`, `AnalysisPanel`); the same shape in Core, Analysis and Cli tests is reported, not fixed (their harnesses were not run alone here). Derive: `TestTemp` (`tests/CfdWorkbench.Desktop.Tests/TestTemp.cs`) resolves every link in the root, so one definition replaces the six hand-patched ones; production still refuses links. Control: `SelfLaunchTests.NoRawTempPath` (fast ring, ~10 ms) fails on any Desktop test file but `TestTemp.cs` that names the raw call; it was red on 8 files before the change (`docs/proof/hrn/red-first.md`). Residual: the scan sees the call by name, not a path built another way; for the part-alone claim there is no structural rule, only the alone-run evidence. **2026-10-08 (WTH):** the sweep HRN reported is done. Run alone with the default macOS TMPDIR, the Core harness gave 43 FAIL (DOC-UNSUPPORTED-PERSISTENCE) and the Cli harness aborted; 10 raw sites (7 Core, 3 Cli) now go through a per-project `TestTemp` class, and both harnesses pass alone (Core 722 PASS, Cli 6 PASS). `NoRawTempPath` scans the Desktop, Core and Cli test projects; it was red on 5 Core/Cli files (`docs/proof/wth/red-first.md`).

**RAW-ERROR-CODE-AS-CAUSE · A DOC-/DSL- error code is the whole cause on a product surface.**
`Labels.SaveFailed(code)` printed "Save failed: DOC-IO — ...", the uncertain save led with `{result.Code}: Save was not acknowledged`, and the edit and source refusals led with
`{code}: ...` (Ruling 148 found 67 distinct codes in 32 files; 133 save and refusal texts failed the control on main). A person cannot act on a code. The sibling class
RAW-CODE-ON-SCREEN covered ANA- codes in analysis cells only; this one is the DOC-/DSL- codes on the save strip, the open alert and the refusal fallbacks.

**Class → sweep → derive → prevent:** signature: a `$"{code}: ..."` or `SaveFailed(code)` shape, or a status text that is the code plus a generic tail. Sweep: every `"(DOC|DSL)-..."` literal
in `src/` (cause-rows inventory, Ruling 155); 20 rows COPY-412 to COPY-431. Derive: one lookup, `Labels.SaveRefusal` / `Labels.Refusal` / `Labels.OpenCodeLine`, takes a code and returns a plain
cause with the code only inside "(code)" (open: on a second "Code:" line); an unknown code gets the generic row. Control: `Labels_NoRawDocDslCodeAloneOnAProductSurface` (Analysis fast ring)
and `Copy_OpenFailure_EveryCodeInSrc_PlainSentenceThenCodeLine_Ruling155` (Desktop) read the literals from `src/` at test time, so a new code is covered the day it lands
(red-first: `docs/proof/cwr/red-first.md`). Residual: a surface that formats a code without calling the lookup is not seen (the status lines at WorkbenchController `{error.Code}: Uncertain save remains dirty` and the section-draft `{assessment.Code}: ...` still lead with a code and a sentence); the CLI keeps raw codes by ruling. **2026-10-08 (STL):** the residual is closed for five sites. Ruling 158 gave the save-retry and section-draft status lines plain copy (COPY-432 to 438, `Labels.ReadBackFailed` / `RetryNotConfirmed` / `DiskChangedAfterSave` / `DraftUnavailable`); the control `Labels_NoStatusLineLeadsWithACode_Ruling158` (no exceptions after Ruling 159) scans `src/` for `$"{x.Code}: ..."` (also after a `...Prefix()`), red on 4 lines on main (`docs/proof/stl/red-first.md`). The fifth, `{error.Code}: Geometry display unavailable` (COPY-439, Ruling 159), was listed for one turn and is now wired and unlisted.

**WRT-HARNESS-ABORT · A test that throws at the top level of a harness hides every later check.** The Desktop default run is top-level statements. `Save_As` over an existing file threw `Expected definite create-only save conflict; actual DOC-UNSUPPORTED-PERSISTENCE` on Windows, and the throw ended the process at stage `native-review-options`: the PC's ring (Ruling 154 finding 5) reported one crash and left the theme matrix and all 18 spawned suites unassessed, and the receipt did not say so. A listed-expected failure has the same blind spot the other way: a manifest entry that is never checked for staleness keeps excusing a test after it starts passing. **Class → sweep → derive → prevent:** signature: a bare `throw` in the top-level flow of `WorkbenchTests.cs` (or a CLI harness `Main`) that a host-dependent store answer can reach. Sweep: the Desktop flow has more such throws; on Windows the next one is `Durable recovery save did not settle the unchanged visible draft`, and `Cli_AnalyseRunKey_EqualsServiceOnCustomOp` aborts the CLI harness; both are reported, not fixed here (the CLI file is not this track's). Derive: a host-dependent assertion runs as `DesktopChecks.Check`, which prints one `FAIL` line and goes on, and the default run folds `DesktopChecks.FailureCount` into its exit code. Control: red-first through the `storeFactory` seam (a store answering the code aborts the old harness and gives one FAIL plus 697 later PASS lines, `docs/proof/wrt/red-first.md`); `tools/check-expected-failures.py` reports an abort not listed with `aborts_harness` as unexpected, and `UNEXPECTED-PASS` when a listed test passes, so the manifest shrinks when W-2 B2 lands (`--self-test` in `tools/check-docs.py`, 0.22 s). Residual: other top-level throws stay until each is converted; the manifest sees only what a harness log prints. **2026-10-08 (WTH):** the two reported aborts are converted. The recovery block (`Recovery_SaveReopenResume_KeepsDraftSeparateFromAccepted`) is a `DesktopChecks.Check`; a planted real-store refusal now gives one FAIL and the prefix runs on (678 PASS after it). The five CLI catch blocks print `FAIL <name> <type>: <message>` and count instead of rethrowing, and the CLI exit is 1 when any failed. `Cli_InspectRuns_RevisionIsSessionLabel` was hidden behind the same abort and is now listed (Inferred until the next PC ring).

**NUM-RESIDUE · Round-off residue is displayed as a significant number.**
A quantity that is zero by construction comes out of floating-point arithmetic as 1e-15, and a three-significant-figure formatter prints it as a measurement: the nc = 1 strip table read "M′ c/4 (lattice) 0.00000000000000355 N·m/m" (the lattice vortex sits at c/4, so on a straight c/4 line with linear elevation and camber endpoints on the chord, as on the Example foil, the c/4 couple is zero; a curved or swept c/4 line leaves a geometric residue the floor does not hide; x_cp is already undefined below nc = 2). Track NUM measured the residue at 1.2e-17 of q c² on the Example foil. The same track fixed a sibling in the same string, "1 chordwise panels".

**Class → sweep → derive → prevent:** signature: a `Sig3` (or any significant-figure) call on a signed physical quantity that can be identically zero by construction. Sweep: of the `Sig3` callers, the couple was the proven case; `LiftLabel`/`LiftRow` (zero lift on a symmetric section at alpha 0) and `InducedDragLabel`/`InducedDragRow` (Gamma near 0) can show the same residue and are reported, not changed (docs/proof/num/red-first.md). Derive: one helper, `Labels.CoupleValue`, owns the floor (1e-9 of q c², marked `assume:`) for the label and the table row. Control: `SectionForce_OneChordwisePanel_CoupleIsRoundOff_ShownAsZero_TableAndProfile_TrackNum` (fast ring, about 0.4 s) runs the Example foil at nc = 1 and fails on the old code; `SectionForce_FourChordwisePanels_CoupleUnchanged_TrackNum` pins the default. Residual: a quantity other than the couple is not covered until it gets the same helper.

2026-10-08 follow-up done (track NCR, Ruling 161): the CFD review asked that a structurally unresolvable quantity not print as a number at all. At nc < 2 x_cp/c and M′ c/4 read "Not resolved · 1 chordwise panel" (COPY-SF18 to SF21), the profile draws no couple glyph, and one predicate, `SectionForces.IsMomentResolved`, owns the rule for every surface. Control: `NotResolved_OneChordwisePanel_TableValuesReadRuling161_LabelsDropBias` (Analysis, fast ring) and `SectionProfile_OneChordwisePanel_NoCoupleGlyph_LabelReadsNotResolved_FourPanelsDrawsIt_Ruling161` (Desktop, `--analysis`); both failed on the old code (docs/proof/ncr/red-first.md).

**TEST-FOREIGN-OS-BRANCH · A test runs another OS's branch on the host.** `PrefStore_DirectoryLink_WindowsBranchUsesJunction` called `TryDirectoryLink(made, real, windows: false, ...)` on any host. On Windows that is `Directory.CreateSymbolicLink`, which needs a privilege, and the check failed with "A required privilege is not held" (Ruling 154 condition, `docs/reviews/pr-12.md`). The test selected the branch with a literal, so the host's own platform never decided what ran. **Class → sweep → derive → prevent:** signature: a test passes a literal `windows: true` or `windows: false` to a platform branch with no `OperatingSystem.Is*` line in the same method. Sweep: one test (two call sites) in `tests/`. Derive: each half runs only on its own host and the other prints `NOT ASSESSED`, the way the directory-link helper already did. Control: `SelfLaunchTests.NoForeignOsBranchWithoutHostGuard` (fast ring, ~15 ms) fails on any test file that has such a literal without a guard; it was red on `PreferenceStoreTests.cs:71` and `:77` before the change (`docs/proof/wth/red-first.md`). Residual: the scan sees the literal argument name `windows:` and a guard anywhere earlier in the method; a differently named flag, or a guard for an unrelated branch, passes it. The macOS run no longer checks the shape of the Windows `mklink` command (that half is Windows-only by the ruling). 2026-10-08 sibling shape (Ruling 176, track TMI): a test path literal valid on one OS only. `Telemetry_MarkerInjection_AbsentEverywhere` copied to `"win\\" + marker`, one file name on macOS but a missing `win` folder on Windows (`DirectoryNotFoundException`, PR #18). Fixed by `CopyMarkerFiles(..., backslashIsSeparator)`: the separator shape uses `Path.Combine(root, "win", name)` and creates the folder, and `Telemetry_MarkerPaths_SeparatorShapeCreatesFolder` runs that shape on the Mac (`docs/proof/tmi/red-first.md`). Derive: build paths from `Path.Combine` segments, or name a backslash case as one OS's. 2026-10-11 sibling shape (track WLK, PR #31 Windows ring): a test creates a link, or assumes a macOS-only store, with no host guard. `File.CreateSymbolicLink` and `Directory.CreateSymbolicLink` need a privilege on Windows (5 unguarded sites in 3 files, the newest PRF and DAT; 5 files named the call), and the comb, Text size and units restart checks assumed `ProjectStore` persists, which it does not on Windows (`Supported()`, ProjectStore.cs:266; Ruling 206 O2). Derive: `TestLinks` (one per test project) is the only caller of the link APIs (a junction for a directory, `NOT ASSESSED` for a file link the host may not make), and a restart check runs as written only where a probe of the real store says it works, else it asserts the session-only behaviour; a fake unsupported store runs that assertion on every host. Control: `SelfLaunchTests.NoBareSymbolicLinkOutsideTestLinks` (fast ring, ~15 ms) fails on any test file but the one defining `TestLinks` (and `ProjectStoreTests.cs`, which returns before registering on Windows) that names `CreateSymbolicLink(`; it was red on 5 files before the change (`docs/proof/wlk/red-first.md`). Residual: the store-support half has no scan, only the unsupported-store checks; the Windows outcomes are Inferred until the PC reruns them. 2026-10-11 sibling shape (track WRX, PC rerun of the WLK head): an expected string that assumes a POSIX file-model outcome. `Export_WriteFailure_CauseCopy_EarlierFileUntouched_NoTemp_H6` makes the export target a directory and expected the generic "Can't write the file. Nothing was changed."; on Windows that is access denied, so the writer said "You don't have permission to write to that folder." (raw Windows log, `docs/proof/wrx/classification.md` row 3). Fixed: the expected text takes the `OperatingSystem.IsWindows()` branch. Residual: the rest of that check after the directory step was never reached on Windows; the next PC ring decides.

**SWALLOWED-CAUSE · A catch returns null and the event that depends on the value records nothing about why.** `SectionReplace.CatalogFamilies` caught `ContractError` from `Catalog.Load()` and returned null, so the `catalog.preview` event carried an empty family with no reason; on the Windows ring `Replace_Preview_EmitsCatalogPreviewOutcome` read "expected Naca, got empty" and the CAT-UNAVAILABLE cause stayed hidden (`docs/proof/cat/investigation.md` section 5; Ruling 156 (3)). **Class → sweep → derive → prevent:** signature: `catch (ContractError) { return null; }` (or a bare default) on a value an event or log later reads. Sweep: the catch sites in `src/CfdWorkbench.Core` that feed a recorded field are listed in `docs/proof/srs/red-first.md` as not swept (the record-write-path sweep is a separate item). Derive: the event gets an optional `FamilyRefusal` (code, check, detail) beside `Family`; the failure stays cached because the embedded catalog cannot change in a process. Control: `Replace_Preview_CatalogUnavailable_EventRecordsRefusal` plants a failing loader and asserts the field (red on main: `docs/proof/srs/red-first.md`). Residual: other swallow sites are not yet scanned. (2026-10-08)

**RAW-CAPTURE-BLOB-MISMATCH · A raw evidence capture is normalized or otherwise changed between capture and delivery.** PR #13 records commit `1f2cc9f8` normalizing `bits.stdout.txt` from 13,584 bytes to 13,499 before `b5c6b52e` restored the CRLF capture; payload lines stayed identical, but the committed file no longer represented the captured bytes (`docs/reviews/pr-13.md`, Ruling 163). **Class → sweep → derive → prevent:** signature: the receipt's file hash or byte count differs from the committed Git blob. Sweep: every captured stream and suite log in `docs/proof/r163-windows-ring/` is listed in `capture-manifest.json`. Derive: file identity is SHA-256 and byte count of `git show HEAD:<path>`, not the working-tree copy. Control: `verify-captures.py` fails when either committed-blob value differs from the receipt-declared manifest; the proof directory's `.gitattributes` uses `-text` for raw captures. Delivery requires this check after commit. **2026-10-09 (WRB, Ruling 167):** the class control is now general: `tools/check-capture-manifests.py` checks every `docs/proof/*/capture-manifest.json` in HEAD (SHA-256 and byte count of `git show HEAD:<path>`; a path outside the manifest's folder or an uncommitted capture also fails), run by `tools/check-docs.py` (fast ring; `--self-test` about 1.3 s, real run 1.1 s, 14 planted cases incl. a byte count off by one and a working-tree edit after commit; it also reads `docs/proof/*/closing-manifest.json`, e.g. `win-naca` with 119 entries, leader note on the PR #17 review). **2026-10-10 (G1):** a proof-local generator hashed CRLF working-tree bytes before Git normalized two text blobs. Its replacement refuses untracked or dirty inputs and hashes `git show HEAD:<path>`; the manifest is committed separately after its inputs. Residual: a manifest not yet in HEAD is checked only after it is committed.

**CAPTURE-HASH-TIMING-A · A post-probe wrapper hash is labeled as a pre-execution binding.** The Ruling 197 G1
capture repeated an earlier inventory limitation: `capture.ps1` ran its children before evaluating a field named
`wrapper_sha256_before_execution`. The bytes match a commit that predates the successful run, but the self-hash alone
cannot prove that ordering. **Class → sweep → derive → prevent:** the sweep found the same line shape and disclosed
limitation in `docs/proof/win-gpu-qualification/`; both receipts now state the timing. Derive: source identity is an
event, so its time must precede the first child rather than be inferred from the field name. Control: the project rule
in `AGENTS.md` requires capture wrappers to record their self-hash before the first child and reuse that value; a
post-child value must be labeled post-probe. The raw G1 field remains unchanged and its receipt carries the limitation.

**CRT-GOLDEN · A bit golden on a C-runtime transcendental is a platform-keyed authority.**
.NET forwards `Math.Sin/Cos/Atan/Atan2/Pow/Exp/Log` to the platform C runtime (Apple libm, UCRT, glibc), which need not agree in the last bit, so a SHA-256, a committed `.dat`, or a bit golden taken from such a value is true on the machine that recorded it and false on another. The Windows ring found it as `entry naca-0009: first differing byte 727`: one ulp of `Math.Cos(Math.PI*i/80.0)` at i = 63 (docs/proof/cat/investigation.md, Ruling 154 class d, Ruling 156).

**Class → sweep → derive → prevent:** signature: a recorded byte, hash or `!=` compare whose value passes through a banned call. Sweep: `Catalog.cs` (9 call sites, 4 functions) and `Placement.cs` (3 sites) are the instances that feed a committed golden; the record-write sites (`SectionReplace.cs:327`, `DatImport.cs`, `ConstrainedFit.cs`, `FoilSource.cs:654`) are a separate track. Derive: the generator path uses only `+ - * / sqrt` and the managed `double.CosPi`/`SinCosPi`, whose 81-value bit golden (`Fixtures/catalog/spacing-cospi-80.tsv`) pins the runtime. Control: `tools/check-crt-transcendentals.py` (`--self-test`; fast ring, under 0.1 s, in `tools/check-docs.py`) bans the calls on an explicit file list; `CatalogGenerator_Spacing_CosPiBitGoldenAndAccuracy` pins the bits and the 2^-52 accuracy (red-first: `docs/proof/caf/red-first.md`). Residual: a file not on the list is not scanned; cross-OS determinism is Inferred until the Windows ring is green on the merged build.
*2026-10-08 (Ruling 157, track RWF; investigation `docs/proof/rws/investigation.md`):* the record-write sweep of `src/` found 111 call lines in 42 files: (a) 9 feed a committed hash or golden (Catalog, Placement; closed above), (b) 13 write bytes into a user's project, (c) 89 are display or validation only. Controls: (b) New-project default (`FoilSource.cs`, `SectionReplace.cs`) joins the gate's FILES with ALLOWED_COUNT 0 and `NewDefault_ControlPointDoubles_BitGolden` pins its control-point doubles; (b) data-dependent fits (dat rotation, lambda fit, tangent angle, handle polar) cannot drop the transcendental, so four `RecordPath_*` checks hold the regenerated bytes within the 1e-6 chord identity tolerance and print `DRIFT <family> max_chord=...` for the PC ring, and `PlacementRule.SinCosDegrees` is the one managed sin/cos of degrees; (c) stay off the gate (a marker on 89 lines is noise). The 1-ulp probe is `tools/crt-probe/`, on demand, in no ring. Residual: a `DatImport.cs:386` residual within 1e-16 of the limit flips the chosen spacing on any OS (`docs/proof/rwf/residual.md`); `Tan` at `DatImport.cs:331`, `Pow` at `:460`, `Exp/Log` at `ConstrainedFit.cs:281`, `Pow` at `SectionEdits.cs:402-403` stay on the C runtime under the tolerance checks.

*2026-10-11 (Ruling 214, track TFH2):* the signature also covers a hash key fed by a value from platform math, not only a committed golden. `Settings.cs` section stations fed `RunRecord.SettingsHash` and `PanelMethod.cs` grid fed `NeuralFoilSection.ProfileHash`, so a Mac-saved run or polar failed to match on Windows (TFH). Both moved to `double.CosPi`; the control is `Settings.cs` and `PanelMethod.cs` in `tools/check-crt-transcendentals.py` FILES (PanelMethod pins 5 marked solver sites) plus `Fixtures/stations/station-cospi.tsv` and `StationGolden_*`.

*2026-10-11 (track LSP, Ruling 214 item 3):* the same spacing had a second definition: `VortexLattice.cs` span and chord stations and `Loads.cs` strip width used platform `Math.Cos(Math.PI*i/n)` while `Settings.cs` used `double.CosPi`, so the lattice and the section stations differed by up to 1 ulp and the lattice differed between hosts. One shared `Spacing.Edge`/`Spacing.Fraction` (`Spacing.cs`) now serves all four sites. Controls: `StationGolden_LatticeSpanStations_EqualSettingsEtasBits`, `StationGolden_LatticeChordFractions_EqualSettingsChordXsBits`, `StationGolden_LoadsStripWidthFallback_UsesCosPiEdges` (red on main, green after), and `VortexLattice.cs` (pin 7 flow-angle markers) and `Loads.cs` (pin 0) in the CRT gate (`docs/proof/lsp/red-first.md`).

**WSL-INLINE-ARGV · Nested PowerShell → `wsl.exe` → `bash -lc` inline strings lose or expand arguments.** PowerShell and Bash each interpret quoting at their own boundary, so the intended Bash argv can be changed before execution; the PR #11 probes produced a malformed `source` call and lost the package query's version interpolation (`docs/reviews/pr-11.md`, Ruling 153). **Class → sweep → derive → prevent:** signature: a Windows WSL invocation embeds a multi-argument Linux command in a `bash -lc` inline string. Sweep: the two earlier W-5 probe attempts are recorded in PR #11; no broader repository sweep was performed for this availability-only task. Derive: keep the Linux command and capture logic in one committed LF script and invoke that file through WSL. Control: the always-loaded rule is “WSL commands run from committed script files, never inline `-lc` strings” (CT27); `docs/proof/win-cfmesh/probe-r153.sh` is the Ruling 153 instance. (2026-10-08) **Mechanical control (2026-10-09):** `tools/check-wsl-inline.py`, run by `tools/check-docs.py`, fails a tracked `.ps1`/`.py`/`.sh`/`.cmd` line where `wsl`/`wsl.exe` precedes `bash`/`sh` with a `-c` flag; self-test plants PowerShell, Python argv-list and `-e bash -c` shapes plus script-file, comment, docstring and `/mnt/` negatives. Sweep of main: 0 hits (the PR #11 inline probes were never committed as scripts); allowlist empty and shrink-only. B2 repeated the shape once in an interactive read-only package-regex probe on 2026-10-10; the command returned the intended single planted match, but it still violated CT27. The tracked-file gate cannot intercept an interactive tool command, so the always-loaded CT27 rule and session-profiler count remain the controls for that surface. Proof: `docs/proof/wig/red-first.md`.

**NATIVE-ERROR-SCOPE · A native failure outside the qualified set is projected as a product code.**
`NativeFailure.ProductCode` returned `DOC-IO` for every Win32 error other than the qualified sharing violation. That fallback would let a future adapter turn an unqualified native failure into a product outcome.

**Class → sweep → derive → prevent:** signature: a native-error-to-product-code property with a generic fallback. Sweep: `rg ProductCode src tests` found the property, its Win32 32 assertion, and no adapter reads. Derive: map only Win32 32 to `DOC-CONFLICT`; preserve every other error as null until qualified. Control: `WindowsNative_ProductCode_UnqualifiedWin32Error_IsUnmapped` in `WindowsProjectStoreTests.cs`, with the red run retained in `docs/proof/win-product-code/red-first.md`. Status: controlled.

**CEILING-STALE-REGIME · A time ceiling is derived from a regime that no longer exists, and the leader misses the report that says so.**
Ruling 168 (1) set a 300 s Windows evidence-ring ceiling from rings of 140 s and 168.6 s. In both, the Desktop harness had
crashed early on the fail-closed store and never spawned its suites. Tracks WRT and WTH then let Desktop run in full on
Windows. At 00:11Z the PC reported a complete ring on 1146ec8e at 345,588 ms (xmsg 20261009T001155) and asked whether a
concurrent-L3 run qualifies. The Mac leader did not read it: its watch covered branch heads, PR heads and PR comments,
but not PC xmsg lines on `origin/win/*`. At 00:19Z it restated the 300 s ceiling. Calibration run 1 was killed at 302 s
in Desktop's spawn stage, and the PC filed a second decision request. Ruling 170 raised the ceiling to 900 s.

**Class → sweep → derive → prevent:**
- *Signature:* a numeric limit whose basis (the runs it was measured from) predates a change that alters what the runs
  execute. The change here: harness aborts fixed, so more coverage runs. A second signature: a coordinator watch that
  omits one of the peer's channels.
- *Sweep:* the other Windows limits, C-2 and C-3 per part, are advisory on the uncalibrated host
  (`check-test-costs.py:45-49`). No other ceiling is stated in a ruling.
- *Derive:*
  - a ceiling is never below the latest measured complete wall for that host;
  - a change that removes a harness abort or a skip re-opens every limit derived from runs that had it;
  - the leader reads every peer channel at each poll.
- *Prevent:*
  - (a) Ruling 170 states the first rule. The Windows baseline (`docs/proof/ring-pc-win/baseline.csv`, Ruling 168 (2)) will
    replace the prose ceiling with measured rows. Until then this is prose, Status: pending a mechanical control.
  - (b) The leader's PC watch now emits `XMSG-FROM-PC <id> <kind>` for every new PC message on `origin/main` and
    `origin/win/*`. This is session tooling, not repo tooling. The repo-level control remains `python3 tools/xmsg.py
    unread`, run at each join (continuation prompt).
2026-10-09 (OBS): a killed log could not tell slow from hung, because Spawn buffers each child's output and STAGE lines had no time.
Every Desktop `STAGE <name>` line now carries `elapsed_ms=<since harness start>`, and Spawn prints `SPAWN-START <mode> elapsed_ms=<n>` at
each child start, unbuffered. A killed log now shows which children had started and how long ago. Checks: `StageTimingTests`.
*2026-10-09 (WATCH-GAP).* Same family, a third signature: a watch whose baseline lives in memory. The leader's 30-minute
Monitor expired while the leader was blocked on an operator question, and each re-arm started from an empty baseline. So
four PC messages (04:11–04:24Z: the Ruling 179 run blocked at cap 2/2, PR #23, a PR #22 refresh, a decision request) were
never emitted, and the PC sat idle for 11 h. Control: the watch now saves its baseline to disk
(`cfd-workbench-continuation/pc-watch.sh`, state in `watch-state/`). A re-arm compares against the last saved state and
replays the gap. `pc-watch.sh --self-test` is red if a change made while the watch was down is not replayed. This is
still session tooling. The repo-level control stays `xmsg.py unread` at each join, which would have caught this at the
next join but not while idle.

**CLEANUP-BLOCKS-CEILING · A cleanup path that can block defeats the ceiling it serves.**
The PC's W-2 `verify-windows-store.py` (unpushed 1d89f6c8, xmsg 20261009T010555) enforced a 60 s hard ceiling. Its timeout
path, `_terminate_tree`, called a blocking `stream.close()` on the ceiling thread. With an already-expired deadline and
an injected `taskkill` failure, a real Windows pipe child blocked cleanup for 1.49 s. The self-test used a fake BytesIO
stream, which cannot reproduce reader-thread pipe locking, so the ceiling was asserted and not proved. The PC's owner
reviewer vetoed it at the 2/2 repair cap.

**Class → sweep → derive → prevent:**
- *Signature:* a timeout or ceiling whose enforcement path itself performs an unbounded wait (close, join, kill, flush),
  proved only against an in-memory fake.
- *Sweep:* done 2026-10-09 on the Mac (`docs/proof/cbs/audit.md`). Exposed and fixed: `tools/run-readiness.py` `finish`
  (unbounded `process.wait()`; a failed group kill raised and orphaned the group), `tools/run-windows-store-gate.py`
  `run_gate` (5 s cleanup with an escaped pipe holder; a failed kill raised), and the Desktop harness `RunBuffered` in
  `WorkbenchTests.cs` (unbounded `WaitForExit()` stream drain). Safe: `run-suite.sh`, `run-tests.sh`, `ring-lock.sh`
  (bounded lock waits, no kill). Pack-managed, not edited: `run-verify-gates.py` (bounded 5 s; Windows `taskkill` has no
  timeout) and `conductor-join.py` (no ceiling) are findings for `/updatepack`.
- *Derive:* the timeout path never blocks on the ceiling thread; reader threads are daemon, closed on a helper thread
  or abandoned with a bounded join; the ceiling clock starts at process start.
- *Prevent:* Ruling 171 (1): every timeout self-test uses a real child process (not an in-memory stream). It covers an
  already-expired deadline and a failed kill, and prints the measured cleanup time on every run. Status:
  Mac sweep CLOSED 2026-10-09 (fixes plus real-child self-tests in `run-windows-store-gate.py --self-test` and
  `run-readiness.py --self-test`, both printing the measured cleanup time; the Desktop `RunBuffered` fix has no red-first
  test, see `docs/proof/cbs/red-first.md`); the PC repair track is still open.
- *2026-10-09 sibling (non-zero non-failure exit):* a tool contract's non-zero non-failure exit code
  (`verify-windows-store.py` exit 4 = NOT ASSESSED) met a runner that treats non-zero as failure (`run-verify-gates.py`,
  `run-readiness.py` `run_entry`); the PR #19 join stopped at step 8 on the Mac. Control: `tools/run-windows-store-gate.py
  --self-test` (each exit and the timeout, stub child) and `tools/run-readiness.py --self-test` (`ENTRY_RULES` exit map and
  per-entry timeout). Sweep: a new `tools/verify-*.py` with a non-pass/fail exit needs a join wrapper and an `ENTRY_RULES` row.
- *2026-10-09 sibling (rule lookup by any argument):* `rule_for` matched `ENTRY_RULES` against every argument, so the
  `run-verify-gates.py --skip ... verify-windows-store.py` line took the verifier's rule (60 s, exit 4 excluded, evidence label).
  Control: a rule applies to the executed script only; `tools/run-readiness.py --self-test` runs a script that exits 4 with the
  ruled name in `--skip` and requires red (`docs/proof/rrf/red-first.md`).

**FIXTURE-RESET-WITHOUT-DRAIN · A shared-fixture reset returns before the previous check's background job lands, and the next check captures a baseline that depends on that job.**
`Elevation_ZoomPanFit_KeyboardAndPointerSameCamera` failed once in `--views --part=1/2` as "⌘0 fits" (load 1.9 to 16).
Cause (Verified, `docs/proof/ezf/investigation.md`): `Fixture.Reset` fitted the camera while the accepted mesh issued by the
previous check's Escape was in flight; the mesh landed mid-check and the later fit used a different bounding box (Target Z
0.0469 vs 0.0008, Distance equal). Sibling of SECTION-EDITOR-LOAD-FLAKE: the same root (a background surface job
completing between dispatcher pumps), where load only stretches the window.

**Class → sweep → derive → prevent:**
- *Signature:* a Desktop check that fails only inside a part, at higher load, never alone, with a difference in a derived
  value (a fit target) and no product defect; its fixture reset does not wait for `SurfaceUpdating`.
- *Why it survives:* alone and unloaded the mesh lands inside `Reset`'s own pumps; "back to its first state" was prose;
  "CPU starvation" was accepted without a captured failure text.
- *Sweep:* only the ZoomPanFit check stores a fit and later re-fits; the other Elevation camera readers project through the
  current camera. OPEN, exposure Inferred (not reproduced): `SectionEditorTests.Reset` (`:1155`) and the pixel-sampling
  checks after a mutating predecessor (`Elevation_FrontBand_RenderedFromSurfaceView`, `Elevation_LockedDihedralRoot_*`).
- *Derive:* a reset that promises a first state drains the work the previous check left running.
- *Prevent (Ruling 172):* `Fixture.Reset` pumps until `!Controller.SurfaceUpdating` before the first `Fit()`; the ZoomPanFit
  check asserts the surface is settled at its baseline. Red first with a planted mesh delay (`docs/proof/ezf/red-first.md`):
  camera compare red at 60 and 150 ms on the old Reset, assertion red at 150 ms, green at 0, 60, 150, 200, 800 ms after the
  drain. Not done: a lint for a fixture `Reset` that fits without a drain (investigation P3).

**HOST-REBASE-BY-RECOLLECTION · A per-host re-base names the rules it covers from memory of the first failures, not from the full failing set of a replay.**
2026-10-09, track PHL. Ruling 173 (2) recommended three limits (analysis part, desktop, net wall) for the pc-win baseline. A
replay of run 1 through `check-test-costs.py` with those three limits still failed 24 times on C-5 (the 500 ms per-check rule,
worst check 1,708 ms on Windows); the "28 cost failures" the review counted were 4 + 24.

**Class → sweep → derive → prevent:**
- *Signature:* a baseline or limit set accepted on a count ("28 would fail") whose parts were never listed against the rules.
- *Sweep:* every Mac constant in `check-test-costs.py` (C-2, C-3, C-4, C-5 and its exemptions) is now re-basable per host; C-6 and the load gate are not, by design.
- *Derive:* a host baseline is accepted only when a replay of its own runs through the tool exits 0.
- *Prevent:* `check-test-costs.py --self-test` carries a case built from the pc-win run-1 numbers (C-2, C-3, C-4 and C-5) that passes with the baseline limits and fails without them; `docs/proof/phl/sim-with-baseline.txt` replays all three runs.

**COUNT-QUOTED-NOT-LISTED · A ruling quotes a failure count by class ("22 store names") that nobody listed against the log.**
2026-10-09, track PHL. Ruling 173 (3) says 22 class-(b) names enter the Windows manifest. Two of the 22 were already in it;
20 were new. `Telemetry_MarkerInjection_AbsentEverywhere` (a `win\` path fixture that fails with DirectoryNotFound on Windows)
is not a store failure: it is a ninth Windows-platform name for the class-(a) investigation, left UNEXPECTED.
- *Prevent:* each manifest entry carries a fragment from the real failure text, and `docs/proof/phl/replay-desktop.txt` replays all three runs (26 EXPECTED, 15 UNEXPECTED, identical in each).

**DPI-A · A layout constant or DIP comparison verified only at scale 1.0 and 2.0 fails at a fractional Windows scale.**
The PC ring failed eight Desktop checks at an Inferred 150 % scale (Ruling 173/174; `docs/proof/wri/investigation.md`). Avalonia rounds
border, padding and margin per edge with `Math.Round(v * s) / s` (half to even), so 1 DIP renders as 1.333 and 3 DIP as 2.667 at 1.5.
A content-sized `TextBox.prop-b` came to 35 px = 23.33 DIP, under the 24 DIP target floor (WCAG 2.2 SC 2.5.8): a real product miss.
*2026-10-09 (Ruling 178).* The scale is now **Verified 150 % (P2, 93240b06; tested head 842e575d)**: in-process RenderScaling
1.5, Screens.Primary.Scaling 1.5, UseLayoutRounding true (`docs/proof/wri-probe/instrumented.stdout.txt:1`). P4 measured the
pre-WDF TextBox at 23.333 DIP = 35 px. Items 3, 4 and 5 are scale effects (rounded view-frame borders; a 2/3-DIP sampling
seam), item 6 is open, and WDF's green at 1.5 waits on the Ruling 177 P6.
*2026-10-09 (track DPR).* Item 3 repaired (`DevicePixel.Rounded`; `docs/proof/dpr/red-first.md`). Items 4 and 5 are not: the Elevation
chip is absent from a device-resolution render (also on the Mac at scale 2), so its fix is not a sampler; the View3d chip sampler
(`DevicePixel.NearestAtDevice`) waits on an owner of `View3dTests.cs`. Item 6 open; the PC P6 is the Windows proof.
*2026-10-09 (Ruling 179, PR #21).* The Ruling 177 P6 ran on a WDF head without DPR (43830897). Item 8 is closed on Windows:
it is green at 1.5 and 2.0. Item 2 is a second assertion with zero tolerance (`ControllerViewTests.cs:640` on main,
647 vs 647.333), the same class; repair queued (track FVT). Item 4 is **capture path, Inferred**: everything
`ElevationView.RenderOverlay` draws is absent from a device-resolution `RenderTargetBitmap` on both Windows 1.5 and Mac
2.0. The overlay sits inside `PushOpacity` + `PushClip` (`ElevationView.cs:1115`, `:1199`), and View3d's chip, drawn
without them, is present. A spike decides capture versus product (track ECR). Item 5 needs a scale-aware View3d `Shot`
(track V3D). Item 6 still waits on the fact-TextBlock print.
*2026-10-09 (track FVT).* Item 2 repaired: both arrangement lines use `DevicePixel.Tolerance`; `Rounded` cannot state them (width
rounds up, height to even). The sweep of 23 `Near(…, 0, …)` sites found 2 more exposed or possibly exposed (`ControllerViewTests.cs:1171-1172`,
`AnalysisPanelTests.cs:590`), left as findings. Proof: `docs/proof/fvt/red-first.md`. The PC must see item 2 PASS at 150 %.
*2026-10-09 (track ECR).* Item 4 is a **capture defect, Inferred** (`docs/proof/ecr/spike.md`): at scale 1.5 and 2 a `RenderTargetBitmap` drops what the Elevation `Overlay` child draws, with or without `PushOpacity` and the chip `PushClip` (a rectangle drawn first, outside both, is absent too; Verified on the Mac). No live-window screenshot was possible, so the product side is not Verified. The chip check now samples a 96-dpi capture and accepts a line split over two pixels (`DevicePixel.HoldsHalfOf`; `Elevation_ChipBorderSampler_HoldsHalfOfASplitLine`, red-first in `docs/proof/ecr/red-first.md`). The Windows 1.5 proof is the PC ring.
*2026-10-09 (track V3D).* Item 5 repaired: the View3d fixture takes a second, device-resolution `Shot` and the chip top border is sampled with `DevicePixel.NearestAtDevice` (radius 2). Proof: `docs/proof/v3d/red-first.md`. The PC must see item 5 PASS at 150 %.
*2026-10-09 (Ruling 180).* Item 4 is now **Verified** a test-capture defect. The operator saw the Side chip, the lane
caption and Front starboard/port on the live app on a Retina Mac. A device-resolution `RenderTargetBitmap` drops the
Elevation overlay; the compositor does not. No product change.
*2026-10-09 (Ruling 186, paused).* The operator paused the Windows proof after five harness-blocked attempts. Items 2,
3 and 5 are repaired in the tests on the Mac but NOT ASSESSED at 150 % on Windows; item 6 is open; the ninth check is
not run. Residual risk: a fractional-scale defect on Windows that the Mac cannot show stays undetected until the proof
resumes. The resume path is the committed runner and driver, plus a Settings-launch precondition.
*2026-10-11 (track WRX).* The WLK rerun on the PC still fails `PropertiesPane_Density_DecimalsAlignAcrossFactsAndInputs` ("input ends 218.33, fact 217.33", the item 6 numbers) and `PropertiesPane_Density_UnitOnValueBaseline` ("input 143.87 unit 144.54 label 144.54; fact 120.54/120.54"). The second is not one of the eight: unit and label sit 0.67 DIP (one device pixel at 150 %) below the input baseline, **Inferred** from the numbers. Both date from 2026-10-02 and failed before WLK. The manifest has no class for them (`CLASSES` in `tools/check-expected-failures.py`); see `docs/proof/wrx/classification.md` section 5.
*2026-12-19 (track t4b-fr137-dpi150, Ruling 360).* Six checks failed together at a Verified 150 % (RenderScaling 1.5, `docs/proof/fr137-dpi150/README.md`); the class is **a probe, tolerance or reference built from whole DIPs, or a control whose height follows its content, meets a layout that rounds each term to device pixels on its own**. Two were product defects, repaired in the product: the Save dialog's `NameBox` was 50 px empty and 49 px once typed (the presenter line is 19.33 DIP empty, 18.67 with glyphs; `LineHeight="19"` pins it), and a fact's right inset was one 5 DIP padding (7.5 px) where an input's is a 2 DIP border + 3 DIP padding (3 + 4 = 7 px), so digits ended 1.0 DIP apart (a Border with the same 2 + 3 split in `PropertiesPane.axaml.cs`). Four were test arithmetic: bitwise `Equal` on a camera pan (`0.3 * Width` is a 2/3 DIP fraction, 2.7e-16 apart; now `Close`), a DIP offset where the frame is `Round(1 * scale)` device pixels (the gutter and frame probes are now device pixels), a baseline and digit tolerance that was half a DIP (now `DevicePixelTolerance`: one device pixel, 0.5 DIP at a whole scale), and a 1500x870 reference that assumed a 2 DIP frame (now each rounded border adds its own rounding). Sweep: `Near(..., 0, ...)`, `- 2` frame arithmetic and `Padding` + `BorderThickness` splits in `ControllerViewTests.cs`, `AnalysisPanelTests.cs`, `PropertiesCellsTests.cs`; the other `Equal` on derived doubles in `View3dTests.cs` are not on this path (not swept further). Control: the repaired checks themselves, run at the machine's 150 % (they print `MEASURE` lines in DIP and device pixels on pass and fail); a Border split is the rule for a text inset that must match an editable one; no tolerance may exceed one device pixel. Residual: 200 % is argued (whole device pixels) and not run on this machine; the x64 `--uia-probe` items of FR-137 are not touched.

**Class → sweep → derive → prevent:**
- *Signature:* a style or test that sums DIP terms to a boundary (24, 320, a 1 DIP offset) and passes at scales 1 and 2 but not 1.25, 1.5 or 1.75.
- *Why it survives:* the Mac runs only at 1 and 2; the one fractional-scale ring is the PC calibration, and its failures were read as class (a) noise.
- *Sweep:* items 1, 2, 6, 7, 8 fixed or held by track WDF. OPEN, pending the PC scale probe: item 3 (double-click label), items 4 and 5 (chip border pixel sampling), and item 6 (measured skew 1.0 DIP against a predicted 0.667).
- *Derive:* a target floor is declared (`MinHeight`), never left as the sum of rounded terms; a DIP comparison uses one device pixel as its tolerance.
- *Prevent:* `PropertiesPane_Density_EveryInputDeclaresMinHeightOf24` (fails on the old style, `docs/proof/wdf/red-first.md`); `DevicePixel.Tolerance` in `tests/CfdWorkbench.Desktop.Tests/DevicePixel.cs`. No forced-scale hook exists on the Mac, so the PC ring is the only proof of the rendered height. Not done: a grep gate on `Bounds` compared to DIP literals (investigation, class prevention row).

**JOIN-CONFIG-READ-BEFORE-MERGE · A join that changes its own gate config runs the first pass with the old config.**
On 2026-10-09 the VWR join (PR #19's verifier plus its wiring) added `verify-windows-store.py` to the `--skip` list in
`docs/coordination/join.json`. `conductor-join.py` loads join.json once, at start, from the pre-merge tree
(`conductor-join.py:78`, `:272`), so step 8 ran the old skip list and stopped on the verifier's by-design exit 4. A
`--continue` reloaded the merged join.json and passed (10 gates OK, `NOT ASSESSED (verify-windows-store)`). Two earlier PR
#19 join attempts had stopped the same way before the wiring existed.

**Class → sweep → derive → prevent:**
- *Signature:* a configuration file that a pipeline reads at start, changed by the very change the pipeline is
  checking.
- *Sweep:* join.json's `checks`, `recount`, `regenerate` and `gates` all load from the pre-merge tree. readiness
  (`tools/run-readiness.py`) reads its steps at run time, after the merge commit, so it is not affected.
- *Derive:* a join whose merge diff touches `docs/coordination/join.json` is expected to need one `--continue`, and the
  leader treats a step-8 stop on a newly skipped gate as that case, not as a defect.
- *Prevent:* the pack file is pack-managed (not edited here). The control is this entry plus the continuation prompt's
  join steps. Status: pending a pack-side reload, noted for `/updatepack`.

**POST-JOIN-EDIT-UNGATED · A commit made after a join completes skips the join's gates, and readiness does not run them.**
On 2026-10-09 the Mac leader met PR #20's two join conditions with a commit made **after** `conductor-join.py` had
finished. One edit went into `docs/proof/wri-probe/receipt.md`, which the PC's `capture-manifest.json` pins byte for
byte. `tools/run-readiness.py` was GREEN, because readiness does not run check-docs or the capture check, so main was
pushed at 87436728 with `check-capture-manifests.py` failing (8342 bytes declared, 8718 committed). The leader caught it
on a re-check, restored the pinned bytes, and moved the note to `mac-join-note.md`.

**Class → sweep → derive → prevent:**
- *Signature:* any change committed between a completed join and the push, outside a `--continue`.
- *Sweep:* the earlier post-join edits this session (the PR #12 receipt line, the PR #17 index refresh) went through a
  `--continue`, or touched no pinned file.
- *Derive:* a join condition is applied before the join completes: fix on top of the merge, then `--continue`, never
  as a later commit. A file listed in any capture or closing manifest is never edited; an annotation goes in a sibling
  file. *2026-10-09 (PR #21 join):* the PC's manifest re-pins every file in its folder, so the PR #20 sibling note is now
  pinned too. Each Mac note is a new file and is never edited (`mac-join-note-pr21.md`). The capture check fails any edit.
- *Prevent:* the leader runs `python3 tools/check-docs.py` before every push that follows a non-join commit (session
  rule). Status: controlled. `docs/coordination/join.json` readiness now opens with `python3 tools/check-docs.py`
  (about 10 s); a mismatched capture manifest turns `run-readiness.py` RED (`docs/proof/rcd/red-first.md`).

**RUNNER-MIXED-TIME-BASIS · A deadline parsed to local DateTime is compared directly with a UTC clock.**
2026-10-09, Ruling 179 Windows execution. The comparison at `docs/proof/wri-r179/execute.ps1:19`
stopped before any product check. `deadline-observation.stdout.txt` verifies that parsing
`2026-10-09T04:20:00Z` gives Local-kind `2026-10-08T21:20:00-07:00`; at 04:12:17Z, the direct
comparison says expired while the UTC-normalized comparison says not expired. Cap 2/2 stopped
the execution track; Settings and a fresh process verified restoration to 150% and 1.5/1.5.

**Class -> sweep -> derive -> prevent:**
- *Signature:* `UtcNow` ordered against a `DateTime.Parse` result whose Kind was not established.
- *Sweep:* proof-local PowerShell scripts have one such comparison, execute.ps1:19. Settings and
  process scripts record UTC timestamps without parsed-deadline comparisons.
- *Derive:* deadlines compare absolute instants in the same basis, never local clock fields against UTC.
- *Prevent (proposed, not implemented):* next authorized runner must use DateTimeOffset with explicit
  AssumeUniversal/AdjustToUniversal or equivalent and a planted timezone self-test covering UTC and
  America/Los_Angeles offsets, future and expired instants. The current runner remains unchanged after
  the cap. This entry is a mandatory grounding warning, not a claim that a failing gate exists.
- *Companion preparation findings:* inspect actual newline bytes before patch anchors; verify explicit
  pinned SDK/Python executable identities before ProcessStartInfo launch. In this run the source anchor
  guessed CRLF over LF, system dotnet lacked 10.0.203, and PATH-resolved `py` rejected `-3` during cleanup.
  The next-run deterministic preflight controls are proposed, not implemented.
- *Prevent (Ruling 182, replaces the proposal):* the next runner holds no parsed instant. It reuses the Stopwatch
  deadline of `docs/proof/ring-windows/capture-calibration.ps1:11,17-20`, whose mutation self-test is
  `verify-capture-deadline.ps1`. The runner's own self-test adds 899,750 ms → waits and 900,000 ms → expired. Status:
  controlled by `tools/windows-runner.ps1` and `py -3 tools/check-windows-runner.py --self-test`;
  the retained Windows proof is `docs/proof/wri-r182-runner/receipt.md` (see THROWAWAY-RUNNER).

**THROWAWAY-RUNNER · A one-off Windows run is driven by uncommitted harness code, and the harness, not the product, fails.**
Three Windows scale runs in a row stopped in their own harness before a product check could tell anything:
- PR #20: an added `AppliedDPI == 192` guard skipped all eight checks at a verified 200 %.
- PR #21 (ac58814f): UIA waited 55 s for a checkbox inside a collapsed Settings group.
- PR #23: a Local-kind deadline and a wrong `dotnet` path.

In two of the three cases the repo already held the correct shape: `capture.ps1:14-29` checks the pinned SDK, and
`capture-calibration.ps1` holds a self-tested Stopwatch deadline (Ruling 182, finding 6). The instrumentation each run
rebuilt (the scale-context print, the item-6 bounds) had no committed home either.

**Class → sweep → derive → prevent:**
- *Signature:* a run whose runner is written for that run, used once, and not self-tested. Its failure spends the run's
  repair cap on the harness.
- *Sweep:* PRs #20, #21 and #23 (above). The ring captures (`docs/proof/ring-windows/`) use committed, self-tested
  scripts and did not fail this way.
- *Derive:*
  - a Windows run uses a committed runner whose self-test is green in a committed runner-ready receipt before any scale
    change;
  - the runner reuses committed shapes (the reuse rung) before writing new ones;
  - measurements the receipt needs are printed by the committed harness, not by temporary instrumentation.
- *Prevent:* Ruling 182's six red-first preflight controls (a)–(f) in `docs/reviews/pr-23.md`: no AppliedDPI read, a
  read-only UIA preflight, a Stopwatch deadline, toolchain identity, numeric stub exits 0 and 3, and zero source edits.
  The fresh budget opens only on a committed runner-ready receipt. Status: pending the PC runner; the Mac measurement
  prints are track MSP.
  - *2026-10-09, trk-msp:* the Mac half of the prevent has landed. The Desktop harness prints `SCALE_CONTEXT` once per window mode, `ITEM6` (the three item-6 controls) and `P3` (the double-click clause) on pass as well as fail. `Spawn_WindowModeWithoutScaleContext_Fails` fails the run if a spawned window mode lacks its line (`docs/proof/msp/receipt.md`).
  - *2026-10-09, Windows Ruling 182:* the PC half is executable: `tools/windows-runner.ps1`,
    `windows-settings-preflight.ps1`, `check-windows-runner.py`, and `test-windows-runner.ps1`.
    The retained runner-ready receipt proves six controls red-first/green on an MSP/RG5 head.
    Status: controlled for runner preparation; scale/product proof remains unrun.
  - *2026-10-09, Ruling 185 (sentinel fixture in a semantic reader's working directory):* the driver's qualification
    used up its repair cap on the harness again.
    - `test-windows-runner.ps1` wrote the literal `identity` to a fixture `global.json` as an opaque sentinel for the hash
      guard.
    - `Assert-WriToolchain` then ran `dotnet --version` with that fixture as its working directory
      (`windows-runner.ps1:191`, `:303`), and the SDK resolver parsed the placeholder.
    - The throw at `:306` folds a non-zero exit and a wrong version into one message, so the cause stayed Inferred until a
      one-variable re-run.

    *Signature:* a fixture written for one reader sits where a second reader parses it. *Control:* a fixture that mirrors
    a real repo file is copied byte for byte from the repo root. One assertion before the toolchain call compares the two
    and throws `WRI-FIXTURE`. Status: in the PC's Ruling 185 track. Next step, parked: `Assert-WriToolchain` carries the
    exit code and trimmed stdout in its throw (a library track with its own hash review).

**CLOSING-MANIFEST-MUTABLE-PATH · A closing manifest pins a live source path whose bytes are expected to change.**
On 2026-10-09 the PC's Ruling 184 blocked receipt could not pass check-docs. `docs/proof/wri-r182-runner/closing-manifest.json`
binds four tools by their live `tools/` paths: the checker, the runner, the runner test and the preflight. Ruling 184
legitimately changed those files, so their sizes and SHAs no longer matched. The manifest froze history by pointing at
the present. The fix was authorized at 19:49:54Z: immutable snapshot copies of the `e9714ce5` blobs inside the proof
folder, with only those four paths rebound and the bytes and SHAs unchanged.

**Class → sweep → derive → prevent:**
- *Signature:* a closing or capture manifest entry whose path lies outside `docs/proof/` and names a file a later track
  may edit (`tools/`, `src/`, `tests/`).
- *Sweep (2026-10-09, Ruling 187):* done. Across all closing manifests, two kinds of entry lay outside `docs/proof/`:
  win-naca's `cases/*.yaml`, which is by design, and the PR #25 manifest's own `.gitattributes`. That second entry is
  the class recurring in the PR that recorded it: every proof track appends to `.gitattributes`. The leader rebound it at
  the PR #25 join to `docs/proof/wri-r184-result/source-snapshots/cfd947c3/gitattributes.txt`, with the same bytes and
  SHA and a `-text` attribute.
- *Sweep extended (2026-10-09, Ruling 190, review of PR #27):* a scan of all 42 proof manifests found 9 bindings to live
  paths, all from before this PR. `win-naca` (closing and hash manifests) binds `cases/*.yaml`, which is by design.
  `win-routes/manifest.json` binds 2 `cases/*.yaml` and **`docs/design/guided-solver-setup.md`, a live design
  document**: an edit to that design would turn check-docs red. That is an open instance, to be rebound to a snapshot when
  the prevent lands.
- *Derive:* a manifest freezes evidence by copying it into the proof folder; it never binds a path that a later track
  may change.
- *Prevent:* pending. `check-capture-manifests.py` flags a closing-manifest path under `tools/`, `src/` or `tests/`,
  red first on the R182 manifest at main. Until then this is prose and the PC's snapshot convention. *2026-10-10 (Ruling 199):* a second signature is a whole-file hash of an append-only store recorded in a derived receipt (the observer `samples.jsonl` in `observer-window.json` and the G1 receipt); the claim cannot be checked once the file grows. Bind an N-row prefix hash or a snapshot instead.

**WINDOWS-CAPTURE-LIFECYCLE · A launcher mistakes root exit or a termination request for complete, bounded process cleanup.**
Ruling 181's watchdog lost the numeric exit. Runner review also exposed inherited output handles, asynchronous
assignment-failure termination, and residual accounting before SDK shutdown.
Ruling 184 preparation exposed a related startup boundary race: sleeping a truncated remaining allowance can wake
before the Stopwatch reaches the deadline, launch a child, and exceed the total allowance during cleanup. The retained
`docs/proof/wri-r184-driver/startup-probe.stdout.txt` observed WRI-DEADLINE at 1015 ms against a 1000 ms envelope.
The active runner now rejects an injected delay at or above the derived remaining allowance before sleeping or launching.
The existing delayed-startup runtime fixture keeps its WRI-ENVELOPE and under-1000-ms requirements; a new policy
mutant removes this refusal and must fail control (c). This is the single R184 preparation repair cycle.

**Class → sweep → derive → prevent:**
- *Signature:* missing retained handle/numeric exit, an unbounded drain after root exit, a termination request without
  observed completion, or a target residual query before numeric build-server shutdown.
- *Sweep:* PR #22 watchdog, historical PR #23 runner, and the new reusable runner's normal, timeout, assignment-failure,
  and BuildVerifier paths. Historical pinned scripts remain evidence, not active launchers.
- *Derive:* preserve process handles; suspended launch owns the job before resume; one Stopwatch includes startup,
  cleanup, and final source checks; BuildVerifier mode records shutdown exit before target job accounting.
- *Prevent:* `py -3 tools/check-windows-runner.py --self-test` runs 0/3 exit stubs, inherited-output, assignment and
  termination failures, timeout, delayed-startup, shutdown-order, shutdown-exit-3, and PII fixtures. Ring: Windows
  runner preparation; measured runtime 28.162 s, whole retained qualification 40.976 s. Status: controlled; no verifier
  execution or system-wide residual sampler is claimed (`docs/proof/wri-r182-runner/receipt.md`).
- *2026-10-09 (Ruling 190, PR #27, deferred-metadata sibling):* the exit was observed and then lost by **write order**.
  `docs/proof/copy447-reachability/capture.ps1` ran every child through the committed runner, which returned numeric
  exits, PHN results and raw hashes. The script held them in memory for one final `receipt.json` (`:124-147`). With
  `$ErrorActionPreference='Stop'` and no catch, a later throw discarded all of them and the launcher's own error.
  Separately, `package-pii.ps1:34-35` overwrote the original `pii.*` captures. *Derive:* a capture script writes each
  child's metadata to disk right after that child, before any assertion. The launcher catches and records its own
  error. Packaging writes beside originals, never over them. *Control:* a PC condition of Ruling 190 (red-first on a
  stub exiting 3 plus an injected throw after the case). It is pending until a capture script is next used. COPY-447 has
  no budget before W-2 B2.

**RUNNER-POLICY-NAME-ONLY · A guard sees a name in source and falsely certifies the active call or allowed target.**
The first runner guard accepted commented numeric validation, removed pre-child source validation, added unbounded
waits, a StreamWriter constructor, and a second dot-source. Separate adversarial review found those false-greens.

**Class → sweep → derive → prevent:**
- *Signature:* comments satisfy presence checks, one allowed method name admits a different constructor target, or a
  set erases a duplicate invocation whose count is part of the contract.
- *Sweep:* deadline call sites, numeric exit validation, before/after source guards, UIA commands/methods/constructors,
  and dot-source count across the four new implementation files.
- *Derive:* inspect active call sites/control flow; on Windows parse UIA AST; allow exact constructor targets and
  exactly one approved dot-source. Portable lexical policy is named separately from Windows qualification.
- *Prevent:* the 19 planted policy mutants in `tools/check-windows-runner.py --self-test`; Ready also runs the policy
  gate. Ring: fast policy / preparation mutant suite. Measured Windows policy 1.457 s, mutant suite 11.667 s. Status:
  controlled; output/timeout publication is PHN-checked (`docs/proof/wri-r182-runner/receipt.md`).

## 2026-10-09 round — cost caps under a concurrent ring (CCL)

**COST-CAP-LAGGING-LOAD · A cost cap is excused by an end-of-run load average, which lags and cannot tell a ring that overlapped another from a quiet one.**
Five tracks (RG4, PHN, SDG, CBS, RLK) each lost a repair cycle: the first `tools/run-tests.sh` exited 1 on C-2..C-5 only (Analysis 6869 and 5216 ms against 5000; net wall 50,032 ms; C-2 5032 and 5083 ms at load 20.8), and every re-run passed. C-2..C-5 failed whenever the 1-minute load at ring end was <= 24, but that load averages the last minute: a second ring that started late or ended before the end reading leaves it under 24 while the overlap still slowed a part. Measured 2026-10-09 (`docs/proof/ccl/receipt.md`): a ring alone ended at load 18.4 with net wall 43.9 s; with a second ring from second 20 it ended at 23.66 (under the gate) with net wall 49.6 s against the 50 s cap and Desktop 46.2 s.

**Class → sweep → derive → prevent:** signature: a pass/fail rule on a shared-resource quantity (wall clock, CPU) that decides contention from one lagging sample taken after the work, not from what ran during it. Sweep: C-2, C-3, C-4, C-5 in `tools/check-test-costs.py` (fixed here); TEST-BUDGET (`--budget`) uses the same end-load gate and was left as is (its 60 s budget carries more slack; measured 54 s with a peer); C-6 is a missing reading, not a contention quantity, and stays ungated. Derive: ask the lock that already knows who ran, not the load average. Control: `ring_lock_peers` in `tools/ring-lock.sh` and a once-a-second sampler in `tools/run-tests.sh` write `.tmp-tests/peers.txt`; `check-test-costs.py` turns an over-cap C-2..C-5 into `COST-ADVISORY (concurrent ring <pids>)` (printed, never silent) and keeps it a failure when the file is absent or empty. Ring: every join; cost one `cat` per second. Tests: `check-test-costs.py --self-test` (6 peers cases, red 81/83 before the change, 83/83 after) and `ring-lock.sh --self-test` (2 peers cases). Residual: a load source outside the ring lock (a build, an editor) is still judged by the end load only.

**CALLBACK-PATH-SHADOW · A callback parameter shadows a captured path in a case-insensitive dynamic scope.**
The first Ruling 184 live cycle passed callback text as PowerShell's -File argument. Its earlier callback-only tests
proved sequencing but never reached the real driver's child-argument construction.

**Class → sweep → derive → prevent:**
- *Signature:* a captured path shares its name with a callback parameter; a shape check or callback-only stub passes,
  but the actual boundary receives the callback value instead of the file path.
- *Sweep:* the scale driver's preflight, driver and DLL path locals against the sequence's Preflight, Build, Select,
  Contract, Restore and Readback parameters. The preflight path was the collision; the driver/DLL names were distinct.
- *Derive:* name the path `preflightPath` and reuse that same value at both real preflight child call sites.
- *Prevent:* `tools/test-windows-scale-run.ps1` exercises the actual driver callback with external children stubbed,
  captures the -File argument, and compares it with the real preflight path. Red before the rename, green afterward,
  retained under `docs/proof/wri-r184-driver/callback-repair-{red,green}/`; the first live receipt retains numeric exit64.
  Ring: runner preparation, 10s ceiling; observed red3.147s/green3.020s. Status: controlled for the path boundary.
  The second live cycle reached that path and failed closed on absent Settings; product/scale proof remains unassessed
  (`docs/proof/wri-r184-result/receipt.md`).

**TRANSIENT-STATE-REDERIVED · A key clears a derived value, and the next refresh rebuilds it from a saved input.**
Escape set `PlanCanvas.TooltipText` to null, but nothing recorded the dismissal. `UpdatePlan` runs on every controller
`Changed` and re-read the saved `lastHover`, so a mesh completion or the 250 ms behind timer brought the tooltip back
under a still pointer. In the suite it read as a flake in `PlanCanvas_Escape_DismissTooltipThenClearSelection`
(`docs/proof/pce/investigation.md`); in the app it was an operator-visible bug. Ruling 188.

**Class → sweep → derive → prevent:**
- *Signature:* a view clears a derived value (tooltip, probe, ring) on a key; a refresh path recomputes it from a saved
  position with no record of the dismissal.
- *Sweep:* the PCE sweep of hover, tooltip, timer and two-step-key checks (investigation Q3): only the Escape check was
  exposed. `HoverPoint_TooltipCopyAndRing`, `HoverRail`, `ProbeAndDelta`, `EscapeOnHandle`, the drag-Escape checks and the
  `Elevation_*Probe*` checks read at once or wait for the gesture; the other `Key.Escape` sites are single-press dialog
  or text cancels, grep only (Inferred, not opened line by line).
- *Derive:* record the dismissal (`tooltipDismissed`), clear it on a pointer move to a different position, and let the
  refresh path (`ReadHover`) keep the tooltip null while it is set. The probe readout is unchanged (Ruling 188 (2)).
- *Prevent:* `PlanCanvas_Escape_TooltipStaysDismissedAcrossRefresh` holds the mesh, hovers, presses Escape, releases the
  hold and asserts tooltip null, selection kept, probe unchanged, and a real move restores the tooltip. Red before the
  fix, green after (`docs/proof/pef/red-first.md`). Ring: `--plan-canvas`, every code-changing join; cost about 1.5 s.
  Status: controlled.

**PLAT-A · 2026-10-09 · An admitted Windows PASS outlives the inputs it was earned on.** Ruling 189 admitted the Windows store PASS (tested head a5c45644) only while the verifier, runner, three build-input trees and four blobs stay unchanged. Control: `docs/proof/windows-store-admission.json` binds them; `tools/check-windows-admission.py` prints `WINDOWS-STORE-EVIDENCE ... current` or `... STALE since <path>` (exit 0, so Core changes are never blocked), `tools/run-windows-store-gate.py` prints the same line, `--self-test` runs in check-docs (fast ring), and a docs file that claims `Windows store: PASS (current)` while stale fails. Status: controlled.
*2026-10-10 (PR #30 review, Fable owner).* The claim check fires on its own documentation.
- `tools/check-windows-admission.py` fails any `docs/**/*.md` that contains the current-pass marker while the binding is
  stale.
- The marker's only occurrences are this register's PLAT-A text and `docs/proof/asc/red-first.md`, which quote it to
  describe the rule.
- Once the DAT and CBD joins moved `src/CfdWorkbench.Core` (e6121133 to 838800be), the check exited 1 on main.
- No gate saw it, because `check-docs.py` runs only the check's `--self-test`, never the check itself.

*Derive:* a marker check ignores a marker quoted as code, and the real check (not only its self-test) runs in a ring.
*Control:* `claims()` in `tools/check-windows-admission.py` drops fenced blocks and backtick spans before it looks for the
marker. Self-test cases: "backtick-quoted marker must pass while stale", "fenced marker must pass while stale", "bare
marker after a code span must fail while stale", "stale with no claim must print STALE and exit 0". The real check now
runs in `check-docs.py` (fast ring, about 0.35 s). Status: controlled.

**OBS-CLOCK-DOMAIN-A · A UTC window classifies intervals whose duration clock is monotonic.** The first uncommitted
Ruling 197 observer analysis used capture UTC for both the capture join and the 30-minute window. WSL UTC advanced about
54 seconds relative to `/proc/uptime`, so the last scheduled 600-second post interval appeared outside the UTC cutoff.

**Class → sweep → derive → prevent:** signature: one clock joins events and also measures elapsed windows even though
the sampled rate uses another clock. The sweep covered the Ruling 197 observer rows and analyzer; the retained row UTC,
log mtime and capture UTC remain identity/join fields, while interval duration and window distance use monotonic seconds.
Derive: wall-clock UTC locates the interval containing an external capture; adjacent duration windows stay in the
sample clock domain. Control: `docs/proof/win-gpu-g1/analyze-observer.py` requires exactly one UTC-overlapping valid
interval, then classifies its before/after windows by `/proc/uptime` offsets and emits the rule into the manifest-bound
`observer-window.json`. Raw append-only samples are never rewritten. Status: controlled for this observer proof.
*2026-10-10 (Ruling 199, correction by the Fable owner at the PR #30 join).* The disagreement is larger than "about 54
seconds", and the derive step picked the suspect clock.
- Every `sleep 600` advanced UTC by 647–655 s, while `/proc/uptime` advanced 600.04 s: 8–9 % per interval, about 325 s
  cumulative.
- Host and WSL UTC agree to about 1 s. The earlier wall-clock L3 rate (0.72 it/s) matches the UTC-based rates
  (0.728–0.735), not the monotonic 0.79. So `/proc/uptime` in this WSL2 VM likely runs about 8 % slow. Which clock is true
  is not established; the evidence favours UTC.
- The relative verdict holds on both clocks: −2.32 % monotonic, −2.99 % UTC.
- *Derive (corrected):* report rates on both clocks, and label monotonic it/s as not comparable with wall-clock rates.
  The per-interval ratio (1.078–1.092) is itself a noise floor of about 1 % on relative rates.
- *Control:* a PC condition of Ruling 199: the analyzer emits both-clock rates and the per-interval ratio before any G2
  receipt. Status: pending.

**ROW-MODAL-A · 2026-10-09 · A new command row that opens a modal dialog stops the all-gestures probe.** Adding `file.export` put a row whose command opens the real Export dialog (modal) before the rows after it. `WindowsShell_EveryTableGesture_FiresItsCommandOnce` runs every row's command in turn, so the open dialog took every later key and 15 rows read "fired 0" (first ring of track trk-dat).
- *Sweep:* the checks that execute rows, not only read them: `CommandTable_Parity_*` and `ShellWindowTests` read the table; only the gesture probe runs each command. The other modal rows (Replace from catalog, Save to My sections) are disabled outside a section, so the probe never ran them.
- *Derive:* a row that opens a modal has a test hook that replaces the dialog (`ShowCatalogDialog`, `ShowExportDialog`); a probe that runs every row sets the hooks.
- *Prevent:* the probe check sets `ShowExportDialog`. The probe is the control: the next modal row without a hook fails the same check red (it did here, before the hook). Ring: `--shell-window`, every code-changing join. Status: controlled.
- *2026-10-10 (DAT join; status reopened):* the sweep was incomplete.
  - `PointsPaneTests.SectionCommands_EveryRow_RunsOrNamesReason` also runs every shell row, behind its own hard-coded modal exclusion list. `section.export-dat` was not on it.
  - That check runs in **readiness** mode only, which the join ring does not run. So DAT's ring was green while readiness hung for 20 minutes in the real modal Export dialog, twice. CBS's step timeout killed it at 1200 s.
  - The leader added `section.export-dat` and `file.export` to the list, and readiness then went GREEN in 162 s.
  - Root cause: two probes, two copies of the "modal rows" knowledge, and a track gate that skips readiness-mode suites.
  - *Control (trk-mod, 2026-10-10):* `CommandRow.Modal` in `CommandTable.cs` is the one flag (five rows: `file.export`, `section.replace-catalog`, `section.save-mine`, `section.import-dat`, `section.export-dat`). Both run-every-row probes filter by it (`WindowsShell_EveryTableGesture_FiresItsCommandOnce`, `PointsPaneTests.SectionCommands_EveryRow_RunsOrNamesReason`); neither keeps a list. The guard `Commands_ModalFlag_MatchesRowsThatShowADialog` (`--section-editor`, fast ring, 3 s) runs every row with a recording hook on each dialog and picker and fails both ways: a row that opens one but is not flagged, and a flagged row that opens none. Limit: a new dialog site needs its hook in ShellHost and in the guard. Desktop tracks also run the Desktop `--readiness` suites before their Return. Status: controlled.

**STALE-TIMER-A · 2026-10-10 · A pending end timer from an earlier state clears a newer state.** `CombPlate` started a 900 ms flash timer when the refit emphasis began and nulled it only on its own tick. The emphasis could end by another route (`EndCombEmphasis`, a scale step) with the timer still pending. A later static emphasis (reduced motion) was then cleared when the old timer fired, and under load it read as a flake of `PlanComb_RefitFlash_OnceAndStaticUnderReducedMotion` (load 11.6, once). It is also a product bug: the stale timer blocked a new flash (`flash is not null`) and ended it early.
- *Sweep:* `DispatcherTimer` / `flash` / `Tick +=` sites in `src/CfdWorkbench.Desktop` that end a state set elsewhere; `CombPlate` was the one whose end callback is not guarded by the state it ends.
- *Derive:* ending a state cancels its pending end timer, so a callback cannot outlive the state it was armed for.
- *Prevent:* `PlanComb_StaleFlashTimer_DoesNotClearNewerEmphasis` holds the timer through the `CombPlate.RunPendingFlashEnd` seam and fires it after the newer emphasis; no sleep, no load; red on the old code every time (`docs/proof/rfx/red-first.md`). Ring: `--plan-canvas`. Status: controlled for the comb; the sweep of other timers is by inspection.

**WSL-OWNED-GROUP-A · 2026-10-10 · A bounded WSL wrapper stops its shell or Windows launcher while descendant Linux work survives.** The first static B1 design recorded only the probe shell PID. A download or package-resolution child could outlive that shell, and wrapper parse errors could skip termination entirely.

**Class → sweep → derive → prevent:** signature: the receipt says a workload stopped after signaling one PID, without a session/process-group identity and a zero-member verification. Sweep: the B1 probe, observer, deadline, guard-stop, and wrapper-exception paths; the observer is separately bounded and intentionally continues for post-stop evidence, while every B1 probe failure owns the same group stop. Derive: launch the workload with `setsid`, record PID/PGID/SID, signal the negative PGID, and verify no process retains that PGID within the host deadline. Control: the repository-level rule in `AGENTS.md` is loaded for every session; `stop-owned.sh` rejects PID/PGID/SID mismatch and `capture.ps1` invokes it for deadline, guard, observer, and exception exits. Status: controlled for bounded WSL proof workloads.

**JSON-DATE-COERCION-A · 2026-10-10 · A JSON UTC timestamp loses its offset after automatic type conversion.** PowerShell 7 converted `last_sample_utc` from JSON into a typed `DateTime`. Casting it to `string` before parsing removed the `Z`; the B1 wrapper then interpreted the wall value as Pacific time and reported a false −25,201-second age. The fail-closed check stopped before the probe launched.

**Class → sweep → derive → prevent:** signature: `ConvertFrom-Json` output is cast to text and reparsed as a timestamp. Sweep: both B1 freshness reads had the same defect; the raw capture and guard used numeric epoch seconds and were unaffected. Derive: preserve the typed instant and normalize it to UTC before subtraction; only parse text when the JSON library returns text. Control: `Convert-ToUtcInstant` handles `DateTime`, `DateTimeOffset`, and invariant fallback text, and the repository-level rule in `AGENTS.md` is loaded for every session. The failed first attempt remains under `docs/proof/win-gpu-b1/attempt-1-host-date-parse/`. Status: controlled for PowerShell JSON freshness checks.

**ASYNC-COMMAND-TAIL-A · 2026-10-10 · A mutation placed after a long gate continues after the harness returns.** A shell call put `git add`, `commit`, and `push` after `check-docs.py`. The harness returned after about 30 seconds while the shell continued, so commit `c4e32730` captured the observer's then-current row-11 state during attempt 2 without an explicit foreground transition.

**Class → sweep → derive → prevent:** signature: one shell invocation chains a variable-duration gate before repository or remote mutations. Sweep: the B1 repair call was the instance; earlier B1 commits used separate calls. Derive: a harness yield is not process termination, so any tail remains live and can race later work. Control: the repository-level rule in `AGENTS.md` requires long gates and mutations in separate shell calls. The early evidence commit is retained; later evidence appends the final rows and stopped state without rewriting history. Status: controlled for future shell orchestration.

**HASH-FOLD-A · 2026-10-10 · A packed key hashed by the default hash folds to a few buckets.** The STL edge check keyed directed edges as `(a << 32) | b` in a `Dictionary<long, int>`. `long.GetHashCode` is `lower ^ upper`, which is `a ^ b` here and collides for neighbouring vertices. One check took 67 s, and the 13-check run was still going after nine minutes, where the fixed code takes about 4 s (track trk-stx; `docs/proof/stx/red-first.md`).
- *Sweep:* `Dictionary<long` / `HashSet<long` and `<< 32` in `src/` (.cs). The only other hit, `ChannelEdits.CollectKnotEtas`, keys on the raw bits of one double, not a packed pair, so it is not this class.
- *Derive:* a key packed from two ints is hashed by a comparer that mixes the whole key, never by the default.
- *Prevent:* `StlExport_EdgeKey_HashSpreadsPackedNeighbours_HASH_FOLD_A` shows the default hash folds those keys and the comparer does not (fast ring, about 5 ms; no timing in the check, so a loaded machine cannot flake it). Status: controlled for the keys in `src/`; a new packed key needs its own comparer.

**LEADER-ABSENCE-FROM-GREP · 2026-10-10 · An absence claim put to the operator rested on one identifier search.** The leader's Ruling 205 question said the app "has no preferences file yet". The evidence was a grep for `Preferences|AppSettings|ViewPrefs` in Desktop and `GetFolderPath` in `src/`. The store exists: `PreferenceStore` in Persistence writes `display/display.json` (text size, units) through `ProjectStore`, with load/save events. Track PRF found it while writing the design. The operator's choice (persist) stands, but the question's recommendation (session only, "until a store exists") was built on the false premise. Sibling of CONTROL-GAMED-BY-RENAME: absence decided by matching names, not by the behaviour.
- *Sweep:* the leader's rulings 193-205 whose question or evidence asserts an absence. The others cite a design section, a proof file or a track's report, not a leader grep.
- *Derive:* before an absence claim reaches the operator, search by behaviour (what writes to the app data folder, which types persist), the design docs and the register, and name those searches.
- *Prevent:* the leader's ruling recorder (`cfd-workbench-continuation/rule_one.py`, outside the repo) refuses a spec whose question or evidence states an absence unless it carries `absence_checked` naming the searches (or `n/a` with a reason). Red on Ruling 205's own spec, green with the field (leader check, 2026-10-10). Status: controlled for rulings the leader records; an absence claim in chat prose is not gated.

**SURF-A · 2026-10-10 · One refusal has two codes because each surface classifies it itself.** The CLI pre-checked a link target and refused it as `EXPORT-TARGET-LINK`; the dialog let the write fail and reported `EXPORT-WRITE-FAILED` (Ruling 198; track trk-hyg). Sweep: every `Refused(` and `CodeOf` site in `src/CfdWorkbench.Analysis/Export/` and `ExportVerb.cs`; the other CLI refusals (NOT-CLOSED, GEOMETRY, WOULD-REPLACE) already come from the shared session. Derive: the shared session classifies and records a refusal, and a surface only maps the code to its exit. Prevent: `Export_LinkTargetHasOneCodeOnBothSurfaces` drives the dialog session and the CLI against a file link and a dangling link and asserts the same code and the same `export.validate` event (`docs/proof/hyg/red-first.md`). Ring: every join.

**LAUNCHER-EXIT-IS-NOT-WORKLOAD-STATE · 2026-10-10 · A Windows launcher exits while its Linux workload state is unknown.** B1 attempt 2 treated `wsl.exe` exit 0 before the ownership files appeared as the observable end of the launch. With `setsid` allowed to fork, the launcher state did not establish whether `inspect-b1.sh` ran, survived, or was torn down.

**Class → sweep → derive → prevent:** signature: a host wrapper uses launcher exit or an absent PID file as proof of child absence. Sweep: the B1 startup loop, exception cleanup, owned stop, and receipt; the post-ack path already stops a verified group, while the pre-ack path lacked a cmdline observation. Derive: measure host-launcher and Linux-workload state separately, select the launch topology by a teardown precheck, and verify the exact attempt cmdline before launch and after every pre-ack exit. Control: `launcher-precheck.ps1` records foreground and `setsid` process identities, kills each Windows launcher, and runs `pgrep`; `capture.ps1` consumes its selected method and records `residual-owned.sh` results independently of ownership files. Status: controlled for Ruling 201 B1 runs.

**RAW-CAPTURE-BLOB-MISMATCH recurrence · 2026-10-10 · A proof manifest hashes checkout bytes that differ from the committed blob.** PR #31's blocked receipt manifest hashed CRLF working-tree JSON while Git stored LF, so three manifest entries did not bind the artifacts the leader would join.

**Class → sweep → derive → prevent:** signature: a hash-bound text file is normalized by Git between capture and commit. Sweep: every `capture-manifest.json` entry under `docs/proof/win-gpu-b1`; binary/raw JSONL and stdout/stderr are explicitly `-text`, while JSON, Markdown, Python, shell, and PowerShell use LF. Derive: choose and write the repository byte form before hashing, then compare the manifest with `git show HEAD:<path>` after commit. Control: the proof-local `.gitattributes` fixes those text artifacts to LF, PowerShell writers normalize `ConvertTo-Json` output to LF, `make-manifest.py` writes LF, and final verification hashes committed blobs. Status: controlled for this proof after the final committed-blob scan.

**2026-10-13 recurrence (R228 attempt 1):** the new checkpoint and failure-receipt folders were outside the existing `-text` proof patterns, so Git normalized captured CRLF bytes and both post-commit manifest checks refused. The sweep covered every attempt-1 checkpoint/final blob. `.gitattributes` now preserves both folders byte-for-byte, and delivery requires `manifest.py verify` against the correcting commit before the Mac cleanup request.

**HOST-EXECUTES-GUEST-PROBE-A · 2026-10-10 · A host rollback wrapper launches a guest-only proof helper in the host runtime.** The first B2 rollback invocation called `completed_guard.py` with Windows Python, where the protected run's Linux paths and `systemctl` executable do not exist. It failed before unregister and left the target intact.

**Class → sweep → derive → prevent:** signature: a Windows wrapper invokes a proof helper without preserving the runtime where its paths and system commands exist. Sweep: the B2 capture already launches the completed guard through exact distro `cfdw-openfoam2512`; the rollback snapshot was the only host invocation. Derive: interpreter availability does not establish environment identity; guest-owned paths and commands require an explicit exact-distro boundary. Control: `rollback.ps1` invokes `/usr/bin/python3` through `wsl.exe --distribution cfdw-openfoam2512 --user root --exec`, then requires the canonical snapshot SHA-256 before unregister. The script's normal path fails closed before mutation when that boundary is unavailable. Status: controlled for B2 rollback.

**POWERSHELL-LASTEXITCODE-A · 2026-10-10 · A successful PowerShell script is reported failed by an unset native exit code.** The second B1 launcher precheck completed, wrote its JSON, and selected foreground. Its outer orchestration then tested `$LASTEXITCODE`, which was blank in the emitted exception because the PowerShell script had not set it, and `$null -ne 0` raised a false failure.

**Class → sweep → derive → prevent:** signature: a caller invokes a `.ps1` script or cmdlet and treats `$LASTEXITCODE` as its result. Sweep: the false post-precheck check was the first instance; B2 phase A repeated it after `download-sources.ps1`, then stopped before signature verification or distro creation. Native `wsl.exe`, Git, Python, and Bash calls legitimately set the variable. Derive: PowerShell commands signal through terminating errors and `$?`; `$LASTEXITCODE` belongs to a native executable. The always-loaded rule alone did not prevent recurrence. Control: `tools/check-powershell-exit-code.py` plants the red shape in its self-test and scans tracked PowerShell scripts in the fast documentation ring; the repository-level rule in `AGENTS.md` remains the authoring instruction. Its measured Windows costs are 0.15 s for the self-test and 0.22 s for the tracked-file scan. The completed script is assessed from its recorded contents. Status: mechanically controlled.

**CHECKSUM-MARKER-A · 2026-10-10 · A valid signed checksum list is rejected because its parser accepts only binary-mode markers.** The B2 source verifier authenticated the Canonical signature, then rejected `SHA256SUMS` because it parsed only `<hash> *<file>` while Canonical emitted the coreutils text form `<hash>  <file>`.

**Class → sweep → derive → prevent:** signature: a verifier parses a coreutils checksum list by splitting on one marker instead of recognizing both the text-space and binary-asterisk forms. Sweep: the B2 verifier was the only new parser of this format. Derive: signature authenticity and checksum-list syntax are independent gates; accepting one legal marker is not evidence the other cannot appear. Control: `verify-sources.py --self-test` plants both forms and runs on the normal signed-source verification path before imported bytes are trusted. Status: controlled.

**POWERSHELL-NUL-REPLACE-A · 2026-10-10 · WSL list normalization selects the char overload and cannot express an empty replacement.** B2 source verification passed, then its pre-import distro-list check called `String.Replace([char]0, '')`; PowerShell selected the two-char overload and could not convert the empty string to a character.

**Class → sweep → derive → prevent:** signature: PowerShell uses `String.Replace(char, char)` to remove a character, although removal has no empty `char` value. Sweep: both before/after B2 list normalizers had the shape and were replaced together. Derive: removal requires the string overload or `-replace`; overload resolution is part of the runtime contract and a syntactically valid call is not proof. Control: `capture-plan.ps1` owns one `Convert-WslName` helper using `-replace` and runs a planted NUL assertion before any WSL identity decision. Status: controlled.

**PACKAGE-PREFIX-OVERMATCH-A · 2026-10-10 · A safety prefix rejects unrelated packages that share initial letters.** The fresh Ubuntu WSL image contained no CUDA, NVIDIA or Nsight package, but B2's `libcu` prefix matched `libcups` and `libcurl`, so the freshness gate stopped before apt configuration.

**Class → sweep → derive → prevent:** signature: a package allow/deny rule uses a short lexical prefix without checking the domain's complete package-name stems. Sweep: the B2 baseline guard first matched `libcups`/`libcurl`; the phase-B lock then matched the legitimate toolkit stub package `cuda-driver-dev-13-2` with `cuda-drivers?`. Both stopped before package download or install. Derive: string prefix overlap is not package-family membership, and singular `cuda-driver-dev` is distinct from the plural driver installer family `cuda-drivers[-version]`. Control: the baseline guard names observed CUDA library stems and plants `libcups2t64`/`libcuda1`; the lock parser plants allowed `cuda-driver-dev-13-2` and rejected `cuda-drivers-590`, `nvidia-driver-590`, and `linux-modules-nvidia-590` cases on its normal path. Status: controlled.

**PACKAGE-LICENSE-SYMLINK-A · 2026-10-10 · A package is declared license-less because its Debian documentation directory is a symlink.** B2 verified and downloaded all 135 locked archives, then stopped before install because `cpp-13-x86-64-linux-gnu` carries `/usr/share/doc/cpp-13-x86-64-linux-gnu -> gcc-13-base` instead of duplicating the copyright file.

**Class → sweep → derive → prevent:** signature: a package license mapper requires a regular `copyright`/license/notice member in every archive and ignores Debian's shared-document symlinks. Sweep: the verifier now inventories every regular notice and every `/usr/share/doc` symlink across the whole lock. Derive: a symlinked notice is a reference to another exact package's evidence, not an absence. Control: an Ubuntu package without an embedded notice passes only when exactly one doc symlink resolves to another locked package/version whose archive contains a hashed notice; unresolved, ambiguous, or notice-less targets fail closed. Status: controlled.

**POWERSHELL-RESERVED-VARIABLE-A · 2026-10-10 · A script assigns a local value to a case-insensitive PowerShell automatic variable.** B2 completed exact verification of all 135 cached archives, then the host-capacity evidence step stopped because `$host` resolves to the read-only `$Host` automatic variable.

**Class → sweep → derive → prevent:** signature: a PowerShell local assignment uses a spelling that differs only by case from a reserved automatic variable. Sweep: the failing `$host` assignment was the only assignment to `$Host`, `$HOME`, `$PID`, or `$PSHOME` in tracked repository scripts. Derive: PowerShell variable names are case-insensitive, so a domain noun that looks local may still bind session state. Control: the value is named `$hostCapacity`; `tools/check-powershell-exit-code.py` now plants `$host =` and scans every tracked `.ps1` for assignments to those reserved names in the fast ring. Status: controlled.

**OWNERSHIP-CLEANUP-LAUNCHER-EXIT-A · 2026-10-10 · Failure cleanup trusts the Windows launcher state instead of independently finding its Linux child.** Static review of the B2 runner found that an exited or unassigned `wsl.exe` process could skip cleanup even if a Linux child survived before ownership acknowledgment.

**Class → sweep → derive → prevent:** signature: a catch path runs owned cleanup only while its launcher object is non-null and active. Sweep: B1 already carried an exact-command-line residual finder for this boundary; B2's first capture wrapper failed to call it in every launch-attempt failure branch. Derive: launcher state and Linux-child state are separate observations. Control: `capture-install.ps1` marks the launch attempt before `Start-Process`, then every failure after that point writes cancellation and invokes the exact-attempt `residual-owned.sh --stop` path regardless of launcher assignment or exit state; a nonzero cleanup result is retained as a proof failure. Status: controlled before execution.

**NUMERIC-ORACLE-NONFINITE-A · 2026-10-10 · A maximum-error reduction can silently accept NaN.** Static review found that `std::max(0.0, NaN)` need not propagate NaN, so a valid device marker could mask non-finite SAXPY output.

**Class → sweep → derive → prevent:** signature: a numeric oracle reduces absolute errors without first testing every input, output, reference value, and error for finiteness. Sweep: the B2 SAXPY full-array oracle was the only new numeric reduction in this track. Derive: comparison-based reductions do not provide a non-finite guard, and a reference read from a GPU-accessible input buffer is not independent. Control: every one of the 16,777,216 elements now checks the actual input, index-derived reference input, actual output, expected output, and error with `std::isfinite`; any non-finite value increments the mismatch count, sets sticky `oracle_finite=false`, and makes `passed=false`. The expected value is derived from the element index rather than the managed `x` buffer. The receipt records finiteness, mismatch count, maximum absolute error, and maximum relative error. Status: controlled before execution.

**PROCESS-GROUP-INSPECTION-FAIL-OPEN-A · 2026-10-10 · A process-list failure is mistaken for an empty owned process group.** Static review found that negating `ps | awk` in the B2 stop loop conflated `ps` failure with the intended one-state result of no matching process group.

**Class → sweep → derive → prevent:** signature: a cleanup pipeline treats every nonzero status as proof that its target is absent. Sweep: `residual-owned.sh` already distinguished inspection failure from absence; the copied `stop-owned.sh` did not. Derive: absence is a measured state, while inspection failure means the state is unknown. Control: both B2 ownership scripts now capture `ps` output and exit status first, return 0 for present, 1 for absent, and 2 for inspection failure; TERM/KILL cleanup accepts only state 1 as proof. Status: controlled before execution.

**CLEANUP-DEADLINE-RESET-A · 2026-10-10 · Fixed per-control timeouts can exceed a workload's shared deadline.** Static review found that the B2 wrapper gave each cleanup command a fresh timeout without subtracting elapsed workload time.

**Class → sweep → derive → prevent:** signature: bounded-work code invokes child controls with independent fixed waits after the main timer has started, or stops the shared clock when the workload process exits before residual absence is verified. Sweep: B2's ownership check, residual checks, stop path, terminal post-snapshot, and completed-guard shutdown all share the same deadline. Derive: a deadline is one live clock across work, detection, cleanup, and absence proof. Control: `Invoke-Control` computes the remaining 600-second workload budget for every child and waits for the lesser of that remainder and the local ceiling; the clock stops only after residual absence, the terminal post-check, and guard termination are verified. An exhausted deadline returns a distinct failure and cannot be reported as verified cleanup. Status: controlled before execution.

**OBSERVER-FAILURE-EVIDENCE-DISCARD-A · 2026-10-10 · A failed workload terminates its independent observer before the bounded post-stop row is retained.** Static review found that B2 requested observer termination in its catch path and rejected observer exit 5 before binding the available prefix.

**Class → sweep → derive → prevent:** signature: a workload error path stops or rejects the evidence process before it persists the measurements that explain the failure, or binds bytes without proving they are complete records. Sweep: the active B2 wrapper had both original shapes; the completed-run proposal also copied its event file after an unconfirmed writer stop. Derive: workload status, evidence completion, and writer termination are independent states; a safe failed-run binding contains only parsed newline-terminated rows and records whether termination was confirmed. Control: the active runner binds its final available complete-row prefix; `completed_guard.py bind` excludes and counts a trailing incomplete fragment, parses every retained row, checks schema/session identity and contiguous sample numbers, and the capture records `termination_confirmed`. Both runners retain failure status. Status: controlled before execution.

**EVIDENCE-VERIFIER-MUTATES-INPUT-A · 2026-10-10 · A re-verifier annotates the accepted input artifact it is meant to check.** The B2 preflight passed the frozen lock hash, then `verify-debs.py` rewrote the lock's evidence-reference fields because it treats its lock argument as an output-bearing document.

**Class → sweep → derive → prevent:** signature: a pre-execution verifier receives a reviewed artifact path when its contract writes derived references back to that path. Sweep: the package lock was the only accepted B2 input passed to a writing verifier; its package records and transaction stayed unchanged, and Git exposed the three modified reference fields. Derive: content verification and evidence-link annotation are separate operations even when one tool implements both. Control: the runner verifies the accepted lock hash, copies it to ignored `package-lock.runtime.tmp`, passes only that copy to `verify-debs.py`, and compares the regenerated verification and license outputs byte-for-byte with the accepted evidence. The accepted lock is restored from Git before the next run. Status: controlled before installation.

**COMPLETED-WORKLOAD-ACTIVE-GUARD-A · 2026-10-10 · A safety guard requires progress from a protected workload that has already completed successfully.** B2 attempt one correctly stopped before launch when the Ruling 200 observer found the L3 unit inactive. Read-only evidence then established that L3 had reached iteration 120000, emitted both completion markers, and exited successfully.

**Class → sweep → derive → prevent:** signature: an authorized dependent task retains an active-throughput precondition after the protected task reaches an immutable successful terminal state. Sweep: the active L3 observer and B2 wrapper were the only guard surfaces; the package installer and toy never launched. Derive: changing the guard is a leader policy decision, while the smallest reviewable alternative is a continuous immutable-state guard that proves the protected result remains byte-identical. Control: `capture-completed-install.ps1` refuses invocation without a new numbered ruling; `completed_guard.py` binds success/0/0, inactive/dead, final iteration, completion markers, file identity, tail hash, and the full pre-run log hash, samples that projection every five seconds, and requires an identical full post-run hash. The live read-only preflight and deterministic self-test exercise the normal path. Status: proposed; installation remains blocked until the Mac leader rules and the Astra owner accepts the exact source.

**POWERSHELL-FRAMEWORK-OVERLOAD-A · 2026-10-10 · A PowerShell script parses but calls an API overload absent from Windows PowerShell's .NET Framework.** The Ruling 209 wrapper found the committed authorization section, then Windows PowerShell 5.1 rejected `String.Contains(value, StringComparison)` before its first WSL command. The overload exists on modern .NET but not on this host's PowerShell runtime.

**Class → sweep → derive → prevent:** signature: a Windows proof script uses a framework API overload verified only through parsing or a newer .NET runtime. Sweep: the completed B2 wrapper held the only tracked PowerShell call to `Contains` with `StringComparison`; its earlier ordinal `IndexOf` overload executed successfully on the same path. Derive: syntax validation does not establish runtime framework API availability. Control: the ruling-token check uses ordinal `IndexOf`, and `tools/check-powershell-exit-code.py` plants and rejects any tracked PowerShell `.Contains(...StringComparison...)` call in the fast documentation ring. Status: controlled before any WSL or package mutation.

**POWERSHELL-REDIRECTED-EXITCODE-HANDLE-A · 2026-10-10 · Windows PowerShell loses a redirected child exit code when its process handle was not acquired before a timed wait.** The completed-run wrapper successfully wrote both protected terminal snapshots, yet `Start-Process` exposed a blank `ExitCode` and the wrapper stopped before target launch. The same call returns 0 under PowerShell 7; a Windows PowerShell 5.1 reproduction returned blank until `.Handle` was accessed before `WaitForExit(timeout)`.

**Class → sweep → derive → prevent:** signature: a PowerShell wrapper combines redirected `Start-Process -PassThru`, timed waiting, and a later `ExitCode` read without first acquiring the process handle. Sweep: the active completed B2 runner used the shape for its WSL control, observer, workload, and local binding process; older retained proof runners also contain the shape but are not invoked by Ruling 209. Derive: the process object's runtime behavior depends on host PowerShell and handle initialization, so a successful output file is not a substitute for an observed numeric exit. Control: the completed B2 runner accesses `.Handle` immediately for all four process types and runs a redirected native exit-0 probe on its normal path before WSL; blank or nonzero remains a captured prelaunch failure. Status: controlled for the active Ruling 209 runner.

**MANIFEST-NAME-DRIFT · 2026-10-11 · An expected-failure manifest names a check that a later change renamed or split.** PRF (`1344bdd2`, 2026-10-10) renamed `Rollback_TextSizeV2_BytesUnchanged` to `Rollback_TextSizeV2_NewerVersionIsStructureClass_BytesUnchanged` and split `PrefStore_TextSize_OutOfSetOrGarbled_100_BytesUnchanged` in two. `tests/expected-failures.windows.json` kept the old names, so on Windows the renamed check failed as "not in the manifest" and the dead entries matched nothing (track WRX, `docs/proof/wrx/classification.md`). The checker only sees names that fail or pass in a log; a name that no longer exists does neither, so nothing noticed for a day.
- *Sweep:* all 52 manifest entries against the registered check names in `tests/**/*.cs`. Two were dead (the rename and the split). Two more (`Cli_AnalyseRunKey_EqualsServiceOnCustomOp`, `Cli_InspectRuns_RevisionIsSessionLabel`) are registered as `PASS <name>` lines in the Cli harness and one (`RailEditorPane_Removed_NoReferencesRemain`) as `string.Concat("Rail", ...)`; the scan allows both shapes.
- *Derive:* a manifest name is a promise that a check exists; a rename of a listed check edits the manifest in the same commit.
- *Prevent:* `SelfLaunchTests.ExpectedFailureNamesAreRegistered` (Desktop harness, fast ring, ~10 ms) fails on any manifest name that is not a string literal in a test file. Red on the pre-WRX manifest (4 names: the 2 dead ones and the 2 Cli shapes before the scan learned `PASS <name>`), green after (`docs/proof/wrx/red-first.md`). Residual: a name that appears in a test file but is no longer registered (a comment, a removed `Check` call) passes the scan; the Windows ring's UNEXPECTED-PASS covers a listed check that runs and passes.

**WINDOWS-SHELL-COMMAND · 2026-10-11 · A configured shell-script command is passed directly to subprocess on Windows.** `conductor-join.py` passed `tools/join-ring.sh` as the executable, and Win32 rejected it with `OSError 193` even though Git Bash was installed.

**Class → sweep → derive → prevent:** signature: a command list names a `.sh` file as its executable and the runner passes that token directly to `subprocess`. Sweep: every `checks`, `recount`, `regenerate`, `gates`, `build`, and nested `readiness` command in `docs/coordination/join.json` was inspected; `tools/join-ring.sh` is the only configured `.sh` executable. All configured join steps use the same `Join.run` boundary. Derive: the runner resolves the script through a valid Bash executable at that boundary, leaving the portable join contract unchanged. Control: `docs/coordination/join.json` runs `conductor-join.py --self-test` in the join checks on every coordination join (~3 s); it simulates Windows resolution, rejects a WindowsApps alias, and proves a nonzero child still stops its assigned step. The self-test was red before the resolver existed and passes after. Status: controlled.

**R217-RECOVERY-AUTHORITY-A · 2026-10-12 · A failed attempt's cleanup inherits broad execution authority or overwrites its failure evidence.**

**OPTIONAL-LEAF-WITHOUT-REQUIRED-ROOT · 2026-10-13.** Class → sweep → derive → prevent: optional child-path existence checks convert a missing/non-directory/unreadable evidence root into an empty owner mapping, so a later empty process scan falsely grants absence. Independent review `5be07263` rejected candidate `6089217f`; the class predates that loader repair. Sweep: all F1 `read_owner_records` callers; cleanup helper and packet `owned_control.control` are production callers, while packet self-tests use real temporary roots. The direct packet control's sibling shape remains owned by `@pc-coordinator` and is not changed or runtime-verified in this bounded helper repair. Derive: admit an inspectable evidence directory before reading optional records or inspecting processes. Prevent: `test_Check_MissingEvidenceRoot_RefusesBeforeProcessInspection`, `test_Check_FileInsteadOfEvidenceDirectory_RefusesBeforeProcessInspection`, and `test_Check_UnreadableEvidenceDirectory_RefusesBeforeProcessInspection` exercise both stage and guard; all six cases were red at cycle 1 (13 tests / six failures / 0.063 s) then green after the single directory-enumeration guard (13/13 / 0.075 s). They assert sanitized unknown-state refusal, no absence output, and zero process calls. Real missing/file fixtures pair deterministic permission-error injection. Ring: offline-fast Python discovery, union 94/94 / 8.203 s. Final repair cycle 2; PREPARED-UNAUTHORIZED; independent acceptance and the earlier red Desktop ring remain open. Proof: `docs/proof/win-gpu-f1-preflight/attempt-1/cleanup/helper-repair.md`. Status: helper controlled, recorded packet sibling remains open.

**DYNAMIC-IMPORT-MODULE-REGISTRATION · 2026-10-13.** Class → sweep → derive → prevent: a manually executed module is absent from `sys.modules` when postponed-annotation dataclass processing resolves its namespace. The real `cleanup_owned_check.py` loader reproduced `AttributeError` before any process call; normal-import packet tests and a read-only source-string test missed this execution boundary. Sweep: tracked Python import callers under `docs/proof`, `tools`, and `tests`; `owned_control.py` is the sole dataclass-bearing loaded packet target. At discovery, Recovery's generic loader and `index_retained.py` targeted non-dataclass helpers; PR #36 registered both and the fast/docs gate now owns the shape. Other inspected target declarations have no matching dataclass/NamedTuple dependency; frozen source snapshots are unchanged. Derive: follow the stdlib direct-source recipe and register the loaded module before execution. Prevent: `tests/test_f1_cleanup_owned_check.py` exercises the real loader/dataclass and full helper with synthetic process data, including unknown-state refusal; 10 controls were red before production edits (16 errors / 0.060 s) then green (0.138 s). Stable allowlisted codes now reach future command logs and failed receipts without raw stderr or private process argv. Ring: offline-fast discovery in `tools/run-tests.sh` plus the fast/docs importlib gate; candidate `7affd893` was independently accepted at `4efcbe3e` and joined in PR #36. Live causation stays Inferred because R230 child diagnostics are hash-only. Exact sweep/proof: `docs/proof/win-gpu-f1-preflight/attempt-1/cleanup/helper-repair.md`. Status: verified offline recurrence controlled; live proof open.
*2026-10-13 (Mac join of b74af1e4, Fable join conditions).* Aliases: Ruling 231's IMPORTLIB-UNREGISTERED-MODULE is this class, and its TEST-ASSERTS-SOURCE-NOT-BEHAVIOUR is the sibling shape (a test that reads a helper's source text instead of executing it, `tests/test_f1_r228_cleanup.py:215`). Two Ruling 231 items were open and blocking any F1 live step, and both are now CLOSED (PR #36 at 4efcbe3e, joined 2026-10-13 with Fable owner acceptance; Mac execution Verified: 95 tests OK, 1 skipped, and deleting the sys.modules line turns the new subprocess test red with child exit 5): (1) a test that runs `cleanup_owned_check.py` as a subprocess with the production argv and asserts OWNED-ABSENT; (2) the `check-importlib-registration.py` gate, with immediate registration now present in the formerly unregistered `recover.py` and `index_retained.py` loaders. On the Mac, `test_Execute_HelperDiagnostic_BindsSanitizedCodeAndStops` is skipped outside Windows, because `cleanup.py` linux_path accepts only a `C:\` repo root; the PC ring still runs it.

**R225 packet sibling, final repair cycle:** the first attempt-admission sweep missed `Invoke-Preflight.ps1:Assert-FinalAbsence`, which still checked the old name/path only. Astra's production-function probe proved that the newly observed created GUID could survive renamed and moved while final absence passed. Class → sweep → derive → prevent: sweep all packet registration readers (`Get-TargetRegistration`, fresh admission, containment, cleanup and final absence) and compare `recovery.validate_absence`, which already refuses surviving GUIDs across all rows. Derive: prove absence by the recorded identity across every registration, and retain exact protected GUID/name/path/version, not only labels. Prevent: `tests/f1_attempt_absence.ps1` loads the actual final-absence AST; red at `50a05988`, green on final source `1fc9519f` on both PS runtimes, with renamed/moved created GUID and protected identity mutations. Final absence now enumerates all rows and reuses the fresh-registration control before rejecting any surviving created GUID. The actual `contract.verify` wiring controls in `tests/test_f1_attempt_admission.py` also reject missing/proposed/altered authority and source/worktree external-helper mutations; a policy-only inert child was insufficient proof. Ring: offline-admission; eleven Python controls measured 6.222 s, including recursive historical conservation; no build or live action. Earlier source/artifact candidates remain superseded history, and historical failure bytes are unchanged.

**R229 cleanup sibling, repair cycle 1:** the isolated cleanup candidate checked
the exact named target/protected rows but did not require their reviewed
BasePaths to occur exactly once across every registration. A third renamed row
could therefore alias either path, including after target unregister on the
protected path. Class → sweep → derive → prevent: sweep both registration
consumers, `validate_identity` and `validate_absence`, over name, GUID and
normalized BasePath multiplicity. Derive: an exact named row is necessary but
does not establish unique ownership of its path; admission and absence each
require one global match for every retained identity. Prevent:
`tests/test_f1_r228_cleanup.py` plants target-path alias, protected-path alias
and post-unregister protected-path alias rows. All three were red on source
`9803961c...` and green after the global multiplicity guards. Ring:
offline-fast; the full recovery union passes 64 tests. No WSL or lifecycle
operation is part of the control.

**Cycle 1 control, 2026-10-12:** Astra independently reproduced post-launch deadline admission,
name-only absence despite a surviving exact GUID, and finally-error overwrite. Sweep: both
`Popen` sites, all registration rows, deletion/final-owned/absence paths and receipt/binding.
Prevent: `tests/test_f1_cleanup_recovery.py` now runs 35 offline-fast tests (measured 0.304 s),
including zero-launch expiry, renamed/moved GUID/path survival and ordered multi-error receipts.
Atomic host/Linux intent and fresh ack, repeated stable admission, directory-relative pinned
unlink and classified private/public errors cover the review's hardening surface. The packet
scope gate plants another-stage mutation and rejects it. Historical VETO remains intact;
independent acceptance and any live recovery remain open.
The same error-overwrite sweep found a capture-publication exception that suppressed
earlier guard failures. Its fixture was observed red, then passed when publication
and stream-close errors became separately retained outcomes. No public runtime raw
error text is required to preserve the ordered failure evidence.

Class → sweep → derive → prevent: signature: recovery can reach preflight acquisition/install/build stages,
or perform destructive cleanup without a committed historical checkpoint, fresh identity/guard proof,
and a separate new ruling. Sweep: the cleanup proposal's dispatch, exact target lifecycle argv,
checkpoint/live inventories, final owned-group finally and recovery receipt. Derive: failed-run truth,
fresh safety admission and cleanup authority are separate immutable records. Control:
`tests/test_f1_cleanup_recovery.py` (offline-fast; measured 16 tests in 0.057 s) refuses missing/changed
authority, unbound checkpoints, ambiguous identity, residual ownership/guard failure, failed deletion
and failed final reap; it tests actual exact target argv and deletion-only stage construction.
The proposal retains 75 historical freeze files and 93 live captures byte-for-byte, emits a separate
recovery receipt and redacts public local paths/telemetry. Independent review and any live recovery
remain open; this control is source/offline proof, not execution permission.

This register is an always-loaded grounding control under AGENTS.md. Each row makes a future author check the class before changing its surface. Acceptance oracles below are specified controls, not claims of executed application tests.

| Class | Class → sweep → derive → prevent | Control and status |
|---|---|---|
| RAW-CAPTURE-BLOB-MISMATCH · Raw evidence bytes change before delivery | A capture was normalized to LF in commit `1f2cc9f8` (13,584 to 13,499 bytes) and restored in `b5c6b52e`. Swept the Ruling 163 captures and their committed blobs. Derive identity from the committed blob, not a pre-commit working file. | `docs/proof/r163-windows-ring/verify-captures.py` compares every receipt-declared SHA-256 and byte count with `git show HEAD:<path>`; run it after commit and before delivery. The capture directory's `.gitattributes` preserves raw files with `-text`. |
| CAPTURE-DEADLINE-DRIFT · Relative waits and late termination let a ring exceed its total ceiling. | Ruling 168 run 1's capture-entry-to-tree-stop UTC span was 305,960.528 ms (+5,960.528 ms); the separate launch-to-stop monotonic clock was 302,154 ms (+2,154 ms). Its `WaitForExit(300000)` began after setup. Swept setup, launch, wait, process-tree termination, and final envelope measurement. Derive one monotonic deadline at entry, route every wait through the remaining-time wrapper, request tree termination at expiry, and reject an entry-to-stop UTC envelope over the active ruling ceiling. | `docs/proof/ring-windows/verify-capture-deadline.ps1` runs `capture-calibration.ps1 -SelfTest`, then mutates the shared wait to `WaitForExit(900000)` and disables the envelope result; both mutations must fail. The helper checks both waits use only the remaining budget and fails an over-ceiling envelope. Exact 300 s repair output is retained in `docs/proof/ring-windows/calibration/deadline-self-test.txt`; the 900 s test output is retained in `calibration-ruling-170/deadline-self-test.txt`. Run 1's receipt preserves both clock grains and the original taskkill output. |
| WSL-INLINE-ARGV · Nested PowerShell → `wsl.exe` → `bash -lc` inline strings lose or expand arguments. | Shell-boundary quoting can erase or expand Bash arguments, causing a source or metadata command to differ from the intended argv. PR #11's two probes did not consistently run the requested activation or retain raw output. | WSL commands run from committed script files, never inline `-lc` strings (CT27). Ruling 153 uses `docs/proof/win-cfmesh/probe-r153.sh`. Mechanical control `tools/check-wsl-inline.py` (check-docs, fast ring; 2026-10-09). Controlled. |
| WIN-SIGNAL-NUMBER · A signal integer is treated as portable across operating systems. | Swept stop configuration, monitor behavior, and receipt labels together. Derive the symbolic signal name from the target OS before dispatch; signal 30 is Linux SIGPWR and macOS SIGUSR1, while Linux SIGUSR1 is 10. | Always-loaded rule: verify and record the target OS's symbolic signal name before sending a numeric signal. Linux signal-30 stop evidence is in `docs/proof/win-naca/receipt.md`; shared monitor change remains out of scope. |
| WSL-CALLER-LIFETIME · A detached WSL unit inherits the lifetime of its launching `wsl.exe`. | Swept launch, caller exit, and unit state together. Derive a named keepalive independent of the caller. | Always-loaded rule: do not accept a detached WSL launch until the named keepalive is active after `wsl.exe` exits. Ruling 151 C2 readback remains open for the later done receipt. |
| RAW-LOG-PATTERN · A `*.log` rule misses files named `log.*`. | Swept native log basenames and compared worktree bytes with staged Git blobs. Derive attributes from the actual basename. | `.gitattributes` covers `l6-results/log.* -text` and `su2-results/log.* -text`; the closing manifest compares proof files with Git blobs. No raw log bytes are changed by this correction. |
| CASE-SCHEMA-AFTER-LAUNCH · Case schema validation runs only after a launch. | Swept launch preparation for a pre-launch validator. Derive the existing case validator as the authority. | `docs/proof/win-naca/freeze-su2.py` writes the inputs and case YAML, validates that YAML with the real case validator, then stages and freezes; validation precedes launch, not the initial writes. `tools/check-docs.py` runs the same validator. Red/repaired evidence is retained in `all-case-validation-at-cap.txt` and `all-case-validation-after-repair.txt`. |
| ABSENCE-CLAIM-UNSUPPORTED · A summary asserts absence while retained raw evidence contradicts it. | Swept each absence statement against a search over the retained evidence. Derive that an absence claim is valid only with its exact grep and empty result. | Always-loaded rule: every absence claim cites the command/search and its empty result; if the search returns evidence, list it and withdraw the absence claim. Ruling 165 inventories the retained `RESULT` lines. |
| PY-TRUNCATE-BEFORE-VALIDATE · A file writer truncates its destination before validating write options. | A `Path.write_text` call opened and truncated `l3-prepared.json` before rejecting an invalid newline option. Swept this update path. Derive: validate and serialize before opening the destination, and use a temporary file plus replace when preserving existing evidence matters. | Always-loaded rule: prepare output bytes before mutating an existing file; for generated evidence, write a temporary sibling and replace only after serialization succeeds. This file was restored from HEAD and hash-updated; the retained raw ring logs were not involved. |
| GEO-A · Competing shape authority | Catalog assignment, thickness interpolation and a t/c channel can each appear to own thickness. Swept A4, GEO-07, profile conversion and result invalidation. Derive effective coordinates from one t/c owner after normalized shape blending. | Standing review rule: blend profiles with different thickness-peak locations, renormalize before t/c; test retained override versus source thickness. A4/GEO-07 specify it; runtime fixture pending. |
| UX-A · Optional path becomes mandatory in flow | A flowchart linked export only from accepted AI output despite global export prose. Swept F1–F5 and IA for optional-dependency bottlenecks. Derive independent entry for global actions and a failure return path. | Standing flow review rule: trace no-key New→edit→save→export without AI nodes. F5 corrected; future keyboard E2E trace is required. |
| SPEC-A · Scope named but not falsifiable | Broad “analysis” requirements omitted transition/load/critical-speed outputs named in proposals. Swept all six source stages against story IDs. Derive explicit supported and unavailable paths. | Source-to-story coverage matrix plus ANA-10–14/AI-05; independent Product/Test review confirmed closure. |
| FRAME-A · Handedness asserted from intuition | A transient draft mistakenly called aft/starboard/up inconsistent. Swept coordinate, incidence and mirrored-half wording. Derive from forward/starboard/down: flipping x and z preserves determinant +1. | Always-loaded rule: express basis against a known physical reference and calculate determinant before changing signs; never “correct” a source from mental rotation alone. Final A4 uses the source's right-handed frame; numerical geometry tests remain a handoff requirement. |
| FIT-A · Approximate conversion treated as categorical error | Draft prohibited a fit from reporting zero, even if measured. Swept conversion, CST and source-identity claims. Derive error from observed comparison, not method label. | Always-loaded rule: conversion reports measured residual and tolerance; zero is permitted only with evidence, never assumed. A4 updated. |
| UI-B · Hidden state overridden by authored display rule | The specification contents filter set `hidden`, but the navigation `display:block` rule kept all 27 links visible. Swept prototype author guidance for the same selector shape. Derive proof from rendered visibility, not the attribute alone. | Explicit `[hidden]` rule; browser oracle observed 27 visible links before the fix and exactly 1 after the geometry query. Standing rule: harness/filter assertions inspect rendered visibility. |
| UI-C · Rerender discards focus or capabilities | Workspace replacement dropped keyboard focus to BODY; narrow CSS hid project navigation. Swept all task routes and review selectors. Derive semantic focus restoration and an explicit project drawer instead of hidden functionality. | Portable `tools/check-mockup.mjs` covers repeated keyboard edits, dialog return focus and narrow project access. **Recurred in mockup v3 (2026-09-21)** in every renderer that replaces its container — fixed as a class with one `withFocus` wrapper over nineteen renderers and a `focusKey` that names every `data-*` control identity; `tools/check-mockup-v3.mjs` activates one control per shell region *and* per document form by keyboard and asserts the same logical control keeps focus. Rule: a mockup wraps its renderers before it writes its first one. Independent reviewer observed the original failures and corrected behavior. |
| EVID-A · Historical presentation reads mutable current state | Results were labeled revision 12 while rendering current edited stations. Swept snapshot geometry, pressure masks and source labels. Derive the result view from its immutable fixture input; partial evidence must actually be masked. | Browser oracle edits the current shape and requires historical Results SVG unchanged; partial Results must contain masked paths. |
| GEO-B · Readout and preview use different evaluators | Quintic preview replaced linear geometry, but area still summed linear station segments. Swept area/AR and profile preview commit semantics. Derive readouts from the same curve evaluator, or label an unaccepted profile preview without mutating the design. | Tangent-edit regression requires linked dimensions to update; unaccepted section preview leaves design revision/geometry intact. Controls live in the portable mockup check. |
| DOC-C · Generated edition repeats canonical metadata | The HTML header hardcoded revision 0.1 while the updated Markdown declared 0.2. Swept renderer, visible body, source hash and browser parity. Derive the header from the canonical visible revision. | `tools/check-spec-html.mjs` now checks edition-label equality as well as full text/hash. Observed red: stale HTML returned `revisionMatches:false` and `hashMatches:false`; final regenerated evidence is recorded in the iteration proof. |
| TEST-A · Sensitivity oracle omits degeneracy and constraints | Draft GEO-13 required every weight increase to change the curve, including zero-influence or fully locked fixtures. Independent review disconfirmed the universal condition. Swept weighted-control, endpoint and lock acceptance wording. Derive expected sensitivity from a nondegenerate unlocked fixture; locks use a separate preservation/rejection oracle. | Always-loaded rule: geometry property tests name nondegeneracy, nonzero influence and applicable constraints before requiring a change. GEO-13 carries those preconditions; the mockup check exercises a specific off-curve control. Production evaluator tests remain required. |
| UI-E · Render failure leaves plausible prior evidence | A slice-preview local-name collision threw during a 2D switch, leaving the prior 3D view visible. Swept view selection, field selection and sample replay: selected controls alone are not proof of rendered state. Derive field/view presentation from selected identity and reject stale evidence after errors. | `tools/check-mockup.mjs` checks actual 2D SVG identity and fails on page exceptions, alongside sample/metric linkage. The author observed the view oracle fail on this transient defect before fixing its variable scope. |
| GEO-C · A draft follows mutable selection instead of its edit target | New curve drafts could be retargeted when station/channel selection changed. Swept section, outline and selection handlers. Keep target ownership explicit. V7 preserves a draft during read-only inspection and refuses competing writes; selection never transfers ownership. | Browser regression switches target with an active draft and requires unchanged draft/base/source and no cross-station/channel application. `tools/check-authoring-v7.mjs` covers another station and Source; the CAD oracle covers another curve. Production edit drafts bind base revision and target identity. |
| EVID-B · Missing-variable status overstates missing-result scope | The partial wall-shear state hid only a field but said coefficients and forces were absent while showing them. Swept missing case versus missing variable messages and metric rendering. Derive availability and copy at their actual scope. | Independent rendered review identified the mismatch; the missing-wall-field oracle requires field-specific copy with valid metrics retained, while failed-sample checks require all sample evidence cleared. |
| SPEC-B · One quantity, two definitions in one artifact | Specification v1 defined the identity tolerance as "1 µm AND 10⁻⁶ relative, both must fail" in A4.1 and "pass iff ≤ 1 µm AND ≤ 10⁻⁶" in A4.5 (opposite logic), and the run key with two member lists neither of which held the settings hash. Swept every term the spec defines more than once (identity tolerance, run key, Example, revision, supported, Unavailable). Derive: one section owns the definition; every other mention cites it. | Gate rule at `/specify` Stage 4: a Test Architect sweep greps each defined term for a second definition; the v1 gate observed the Blocker before the fix. A future `tools/check-spec-terms.py` lint is the pending mechanical control. |
| DATA-B · Derived number printed from rounded intermediates | KB 04's goal-state row printed CL 0.774 because q had been rounded to 13,570 Pa before the division; exact arithmetic gives 0.773, and the spec promised reproduction "to displayed precision". Swept the seven-point table and every figure the spec cites from it. Derive every displayed number from pinned inputs in one executed script, never by hand. | `scratchpad/goal_fixture.py` re-executed the table (pinned 1 kn = 0.514444 m/s); GOAL-02 now names its pinned inputs; the mockup's Brief computes the triples live and the browser oracle asserts them. Rule: a KB table of derived numbers carries its inputs and its generating script. |
| UI-F · Unscoped attribute selector binds a handler to the wrong element | The mockup's `[data-mode]` click binding matched both the mode buttons and the window element carrying `data-mode` state, so any click in the window reset the curve mode. Swept every `document.querySelectorAll('[data-…]')` in the artifact for an ancestor carrying the same attribute. Derive: state attributes live on the root/window, control attributes on buttons, and handler queries are scoped to their container. | `tools/check-mockup-v1.mjs` observed red (Smooth mode lost after clicking the weight field) before the fix; handler queries now scope to `#editor-side`; the window carries no attribute a control also uses. |
| UI-G · Review chrome measured as product surface | The craft detector flagged seven harness colours as off-token and a fixed drawer was hidden behind the sticky harness, so the review instrument produced findings and blocked a control. Swept the harness palette and every fixed-position overlay. Derive: review chrome uses the design language's dark tokens, and product overlays (Checks drawer, assistant) are positioned inside the window, never against the page. | Craft gate re-run clean but for one recorded deviation (the spec's em-dash strings); the browser oracle clicks the drawer close control while the harness is sticky. |
| SPEC-C · A derived state named without its function | Revision 1.1 said an Experiment's status was "derived from its runs" and listed six values; no rule decided the status of eleven Completed and one Failed case, so no test could assert it. Swept every "derived" in A3.1–A3.4. Derive: a derived attribute is written as a function of named facts and events, with the mixed-outcome input as its failing input. | Gate rule at `/specify` Stage 4: every "derived" carries `= f(…)`; the 1.1 gate observed the gap and the status function now sits in A3.1 with RUN-05's mixed-outcome Given. |
| DATA-C · A reference by hash to a mutable singleton | An Experiment referenced the Goal state by hash while the Goal state was a single editable value, so one constraint edit and a save left the reference with no referent. Swept every by-hash reference (Design revision ✓, Profile revision ✓, Goal state ✗, Backend environment ✗ — installation-local). Derive: anything referenced by hash is an append-only version; anything installation-local is referenced through a pinned value copied at the reference time. | Goal state and Setup brief are append-only entities; the Experiment carries a backend pin value; GOAL-03's reopen-and-resolve Given is the failing input; DM10 applies to references, not only to updates. |
| SEC-B · Allow-listed action with unbound parameters | The environment assistant allow-listed five actions and showed "the exact command", but nothing said where the digest, URL, distribution name or limit came from — a well-formed wrong digest would pass consent. Swept every proposal kind for parameters a model could supply to an executing step. Derive: a proposal carries an id and, at most, one bounded scalar; the tool binds every other parameter from published product data. | A5.10/A5.12/AI-11/A8.5: step id only; four negative tests (wrong-but-valid digest, out-of-range limit, metacharacters, `curl … | sh`); the tool never elevates. The v2 mockup renders a refused step. |
| UI-H · Duplicate object key silently overrides state | The v2 mockup's model literal declared `run:` twice (the freshness run object and the new run-console state); the later key won and the console crashed on `undefined.state`. Swept the model literal for duplicate keys and the render code for shared names. Derive: one object, one key; a new sub-state gets a new name. | The smoke run observed the crash before the oracle; the console state is `runs`; the assembler could lint duplicate keys in object literals (pending mechanical control). |
| UI-I · A rendered value false to its own fixture | The v2 mockup printed "A_cav 0.041 ≤ 0.02" as a fixed string, a sine wave labelled "difference flood", literal station deviations ("0", "0.004 mm") and a per-sample colour range under a "fixed range" caption — each a number or comparison the fixture did not produce. Swept every rendered inequality, every "computed" visual and every deviation readout. Derive: a comparison is rendered from the two operands; a visual named after a computation is computed from its inputs; an unmeasured quantity says "Not recorded". | The lens found all four by reading (the craft gate cannot); the v2 oracle now asserts the data-driven comparison strings, the computed difference twin, the "Not recorded" readouts and the series-fixed range caption. Rule for mockups: any string that states a relation carries its operands. |
| UI-H2 · Web-page habits in a client mockup | The v2 mockup rendered the client as a stacked page: 1,450–6,500 px tall at every window width, page scroll everywhere, no panel scrolling internally, the area strip wrapping to two or three rows inside a 64 px title bar, and toolbar controls that scrolled or clipped. The archetype signature said `Layout:ViewportWorkbench`; the build did not. Swept the layout facet against the signature and every region against "scrolls inside itself". Derive: for a thick client the window is the unit — a fixed frame, internal scroll per region, a toolbar that fits or overflows into a menu, never wraps or scrolls. | `tools/check-mockup-v3.mjs` fails on window scroll, toolbar > 44 px or overflowing, parameter row > one row, `More ▾` without a hidden group or any hidden group at ≥ 1280 px, or a dock that does not scroll internally, at five presets × six areas; the in-artifact audit prints the shell verdict on every render. Rule: a mockup for a client declares its window presets and proves the shell contract before its content. |
| UI-J · A drawing where the geometry is the interface | The v3 mockup drew every curve as a 60-point polyline, showed one projection per named view with keyboard-only rotation, edited the four channels only as η-plots and opened the section editor as a modal — a *viewer with a curve pane* where the user expected a CAD model. Swept every curve, every view and every editing surface. Derive: for a geometry tool the drawing *is* the interface — every curve a spline, one camera over one model with named presets and free orbit, control curves edited on the elevation that shapes them, and a section edited as a document in the editor group, never a modal. | `tools/check-mockup-v4.mjs` group 13 fails on a polyline in a geometry view, a named view that is not the camera, a channel without a handle in its elevation, an edit that does not open the shared draft, or a station editor that is a dialog; the register rule for mockups: declare the drawing model (splines · camera · elevations · documents) before the first view is built. |
| UI-K · A surface token used on the other surface | The v4 mockup drew the focus ring on the graphite viewport with the light surface's `--focus` (2.45:1) and the refusal ring with `--danger` (2.30:1); a token-pair audit that lists the intended pairs cannot see a token used off its surface, and an oracle that asserts *token identity* on the focused element proves nothing about contrast. Swept every state colour drawn inside `.viewport`, `.rail`, `.statusbar`. Derive: every state token has a viewport twin (`--focus-viewport`, `--danger-viewport`) and a rule that names the surface it belongs to; contrast is measured on the computed pair, never inferred from the token. | `tools/check-mockup-v4.mjs` focuses a viewport handle in all three themes and computes the ring's contrast against the computed viewport background (≥ 3:1, ≥ 3 px); the in-artifact audit lists both viewport pairs; DESIGN.md §2 names the twins and forbids the surface tokens on graphite. |
| UI-L · A drawing rendered for one box and shown in another | The v5 mockup drew each viewport's SVG with a `viewBox` sized at render time (with a 120 px floor) and CSS `width:100%`; whenever the box changed afterwards — a dock collapsing, the bottom panel, the window preset, the floor itself — the SVG scaled and its 12 px labels read 11.7 px and its 40 px vertex hit circles 17 px, under both floors, while every token and box assertion stayed green. Two sibling shapes in the same sweep: a closed `<details>` menu whose items still had a box (48 counted as small targets) and `innerText` of a hidden viewport that includes those items. Swept every SVG that takes its size from its container and every closed menu. Derive: a viewport renders at its true pixel size (no floor), re-renders synchronously from a `ResizeObserver` (a deferred frame can be throttled), closed menus are `display:none`, and the oracle measures text and target sizes *after* the walk, not on a fresh page. | `tools/check-mockup-v5.mjs` groups 1–2 measure the smallest SVG text and the target floors at five presets × six areas after the shell walk; group 13 asserts the forced single viewport at the reflow preset; the in-page audit ignores `details:not([open]) .menu`. |
| UI-M · A drawing rendered from a quantity it does not carry | The v5 station document printed "8 per side", "6 controls each" and "conversion residual 0.000" for a section whose fit had nine vertices and, once measured, an 841 µm residual: three surfaces, three constants, no operand. Swept every rendered count, residual and deviation in the workspace. Derive: a rendered number is computed from its operands at render time, or it reads "not recorded"; the same quantity on two surfaces comes from one function; and the conversion chooses its vertex count *by* the measured residual (centripetal parameters, knots by averaging) rather than asserting one. | `tools/check-mockup-v5.mjs` group 6 asserts the residual shown in the HUD, the strip and Properties equals the residual measured and meets the acceptance, and that Delete, Rebuild and Fit points report a deviation from the curves. |
| UI-N · An assertion the failure mode also satisfies | The v5 oracle's pointer-drag test asserted only the *direction* of the change ("dragging aft lengthens the chord"); the drag mapped the pointer through the SVG captured at press time, which the first re-render detached (its box read zero), so every drag slammed the vertex to its ordering limit — aft — and the test stayed green. The operator found it with a trackpad. Two siblings in the same sweep: hit circles that overlapped at the tip (a press grabbed whichever painted last) and a focus-preserving re-render whose restored focus re-selected the *previous* vertex through its focus handler. Swept every pointer test for direction-only assertions. Derive: a drag test asserts the **relation** (the glyph stays under the pointer to ≤ 2 px over a dozen small moves), a hit test **presses** every vertex at its own centre and reads the selection back, and any handler that calls `preventDefault` on a press focuses its target itself before the re-render. | `tools/check-mockup-v5.mjs` group 6: the twelve-step drag with the pointer-offset bound, the press-every-vertex selection sweep, focus on the dragged vertex on release; the mockup's `liveMap` resolves the svg and mapping per move and retargets a press to the nearest vertex centre. |
| UI-O · A value shown rounder than its own edit step | v9 showed a plan point's position to 0.1 mm in Properties and on its canvas label while ⌘-nudge moved it 0.01 mm and the Points grid showed 0.01 mm: the nudge was invisible in two of three places, and the same quantity had two precisions. Swept every readout in v10: station distance rounded 212.5 → "213 mm"; the canvas "TE gap" at 0.1 mm against 0.01 mm in Properties. Derive: a quantity has one precision everywhere — the finest step that edits it (typed or placed lengths 0.01 mm; derived lengths 0.1 mm; angles 0.1°). | `tools/check-mockup-v10.mjs` gate "fine nudge visible everywhere" (model, Properties, grid and canvas label agree after a ⌘-nudge); rule in `DESIGN.md` §12.0e. |
| UI-P · A hard state dropped when the shell is rebuilt | v8 rendered first-run, loading and open-failed states on a Start screen; v9 rebuilt the shell and its harness kept only default / invalid / overflow, so the empty and loading states silently disappeared and the v9 review did not notice. Swept the v10 harness against the DX9 list. Derive: a rebuilt surface re-derives its state inventory from the list, not from the previous harness. | `tools/check-mockup-v10.mjs` iterates the first-run, opening and open-failed screens in every combination and gates "first run, opening, cancel, open failed". |
| UI-Q · Drawing that takes the pointer or hides focus from a target | In v9 the selected point's handle line was drawn over its own centre, so a press on the centre hit the line (no handler) and the focus check found the point covered; the v9 sweep had exempted SVG targets from its occlusion check, so it never saw it (a sibling of UI-N). A coincident neighbour (trailing-edge upper and lower end points) also covered a focused point. Derive: decorative drawing gets `pointer-events:none`; the selected point paints once more on top; an occlusion measure has no exemptions and states what it measures (hit-testing plus the raised clone, not paint). | `tools/check-mockup-v10.mjs` gate "no focused model-area target hidden by or overlapped by a float" (318 targets, SVG included, centre plus 8 samples) and the Tab walk with a float. |
| UI-R · A value accepted that the user did not type | v9 and early v10 parsed typed numbers with `parseFloat` and returned silently on failure: "12abc" became 12, "abc" left the text in the box with no message (WCAG 3.3.1). Swept every input: Properties fields, Points-grid cells, Wing dimensions. Derive: one validator for every typed number — `Number()`, lengths > 0, `aria-invalid` and an alert tied by `aria-describedby`, geometry unchanged, Escape restores. | `tools/check-mockup-v10.mjs` gate "a11y cycle 1: invalid numbers refused with a message"; red on v9 (`12abc` → 12, no `aria-invalid`), green on v10. |
| UI-S · An edit outside a draft that the draft's rollback discards | Early v10 left Span / Root chord / Tip chord editable inside the section editor; the section draft's snapshot covers the planform, so Cancel silently discarded a planform edit, and Escape on a point cancelled the whole draft. Derive: inside a draft, only the draft's own object is editable; Escape steps back and never discards — only Cancel does. | `tools/check-mockup-v10.mjs`: `dimsReadOnlyInSection`, `a11y3_escapeKeepsEdit`, "Finish adds one undo step, Cancel none". |
| STATUS-CLOBBER · A background completion overwrites a newer message | The accepted-slice sampling started by Open / New foil runs ~0.25 s on the pool, and its completion wrote `Status` unconditionally (`WorkbenchController.RefreshAcceptedAsync`). An arrow on a fixed point in that window showed "This RootEnd point is fixed…", then the stale "Accepted η 0.5 slice…" report replaced it. The reopen notice "A separate recovery draft is available." was lost the same way. Seen as the flaky `PlanCanvas_LockedNudge_AssertiveLockCopy`: a warm suite process builds the fixture faster than the sample, so the key lands mid-sampling (16/20 in 4 loaded lanes before the fix, 0/52 after). Swept every async `Status` writer. The section-draft Preview reports (`WorkbenchController.cs` ~1119, ~1473) keep the same unguarded shape behind their own version guard. The synchronous "Sampling…" placeholder still replaces a command's own report (Span applied, commit report); that is a separate, deliberate ordering. Derive: a background report replaces only the placeholder it wrote; an error may still replace. | Every `Status` write bumps a counter. The sampling report writes only if the counter still equals the value it had after its placeholder. Red-first: `LockedNudge_DuringSampling_LockCopySurvivesCompletion` (`--controller-shell`) presses the lock during sampling, waits on the completion signal (Provenance `accepted` via `Changed`), and failed 3/3 before the fix. `PlanCanvas_LockedNudge_AssertiveLockCopy` also asserts the rendered status line and prints status, line and live setting on failure. Rule: an async writer to a shared message slot carries a staleness check against the slot, not only against the model version. |

## Application architecture boundary sweep — 2026-09-23

**R217-CLEANUP-COUPLING-A · 2026-10-11 · A failed observer or checkpoint suppresses independent cleanup.** Astra's packet review found that guard-required checkpoint work and an early no-checkpoint return could strand owned Linux work; a failed final snapshot also skipped observer stop. *Sweep:* the R217 packet's stage failure, checkpoint, target cleanup, post-snapshot, observer stop and event binding paths, including a failed guard verdict. *Derive:* stop owned work, retain the available event prefix, prove the checkpoint, perform destructive cleanup only after that proof, and stop/reap the observer as separate bounded outcomes. *Prevent:* `packet/SelfTest.ps1` plants checkpoint, snapshot and guard-stop failures against the same `Invoke-Finalization` function used by the wrapper; the wrapper records a `MAC-DECISION-REQUIRED` handoff if a checkpoint cannot be proved, while still attempting owner/observer stop. Status: source-controlled; independent review and live proof remain open.

**R217-ABSOLUTE-DEADLINE-A · 2026-10-11 · A nominal host deadline excludes child startup or resets for checkpoint controls.** The R217 packet budgeted a stage after `Start-Process`, left `wsl --list` unbounded, and allowed checkpoint subprocesses to consume the 10-minute cleanup reserve. *Sweep:* every wrapper child, list, guard startup, stage wait, checkpoint Git/manifest control, target settle and final observer wait. *Derive:* one monotonic clock begins before the final precheck; each wait takes the minimum of its stage-start ceiling and the absolute 2700/3000/3600-second phase ceiling, including startup. *Prevent:* `packet/Control.ps1` owns `Get-ChildWaitSeconds`; `packet/SelfTest.ps1` plants delayed startup, hung-list budget, near-3000 checkpoint and host-expiry cases. The wrapper routes distro listing through its bounded child path. Status: source-controlled; runtime timing proof remains open.

**R217-OWNERSHIP-ABSENCE-A · 2026-10-11 · Missing ownership files or failed process inspection are treated as absence.** The packet's initial stop helper skipped missing files and conflated `ps` failure with an empty group. *Sweep:* pre-ack startup, atomic stage publication, normal stage completion, leader-gone children, timed-out creation and post-cleanup absence. *Derive:* publish attempt identity before launch and stage ownership atomically before work; scan exact target/run cmdlines independently, reject partial records and inspection errors, stop the proven full group, then verify absence. A killed creation client does not prove a settled distro. *Prevent:* `packet/owned_control.py` plus `packet/packet_selftest.py` plant missing/partial PID, failed `ps`, leader-gone child and tampered absence receipt; `packet/SelfTest.ps1` plants delayed registration, while each real stage calls the residual checker. Status: source-controlled; live lifecycle proof remains open.

**JSON-DATE-COERCION-A recurrence · 2026-10-11 · The R217 guard repeated a prior typed-UTC-to-local-string error.** Its `ConvertFrom-Json` result was converted to string and reparsed, giving a false negative age on a Pacific host. *Sweep:* every R217 guard freshness conversion; the only such comparison was `Assert-Guard`. *Derive:* retain `DateTime`/`DateTimeOffset` as instants and reject strings without an explicit zone. *Prevent:* `packet/Control.ps1` normalizes typed values to UTC; `packet/SelfTest.ps1` uses the actual `Z` JSON shape and tests both typed and string paths on Windows PowerShell. Status: source-controlled; both supported PowerShell runtimes require independent review.

**R217-TRUST-RECORDING-A · 2026-10-11 · Recording input hashes is mistaken for proving reviewed inputs and signing identities.** The packet accepted an arbitrary OpenFOAM fingerprint, any `gpgv VALIDSIG` key in a keyring, and a stale leader epoch. *Sweep:* host packet/rootfs/B2/keyring inputs, Ubuntu rootfs signature, Ubuntu/OpenFOAM/NVIDIA indices, execution branch/session and live leadership. *Derive:* a separately accepted, committed invocation contract freezes those bytes and signer allowlists after packet review; verify its Git blob, exact packet source commit and current Mac epoch before WSL, then match each actual signing identity to the allowlist. *Prevent:* `packet/contract.py` is mandatory; `packet/packet_selftest.py` plants signer, epoch and byte mismatches. The coordinator must review and commit environment-bound values; absent Ubuntu signer evidence blocks execution. Status: source-controlled; contract acceptance remains open.

**R217-INSTALLED-SIZE-DISAGREEMENT-A · 2026-10-11 · An archive control field silently supersedes an authenticated index value.** Astra's mocked 1-KiB index/99-KiB archive counterexample passed the first packet verifier. *Sweep:* every transaction row and aggregate `Installed-Size`, archive payload bytes, current VHD capacity and future build reserve. *Derive:* reconcile advertised and archive-control size per row; label index absence separately; keep payload and installed size distinct and link capacity to measured guest/host floors. *Prevent:* `packet/transaction.py` retains mismatch rows and fails completeness; `packet/packet_selftest.py` runs the full verifier with matching, index-absent, mismatched and missing-control fixtures. Future F1 source/build/case capacity remains Flagged. Status: source-controlled; live package measurements remain open.

**REVIEW-ENUM-CONTRACT-A · 2026-10-12 · Review tooling tokens guessed from their meaning.** The cleanup reviewer used an unregistered graph relation and a nonexistent graph subcommand. *Sweep:* the review frontmatter and its graph commands. *Derive:* use the actual relation registry and CLI choices. *Prevent:* the existing `docs-graph.py` parser rejected the subcommand, and graph validation rejected the relation; corrected `relates-to` and `validate` produced zero graph defects. No gate was weakened and no reviewed executable source changed. Ring: existing documentation checks; no new test cost. Recurrence: the guard-repair plan copied the skill's `kb-graph-and-loop-engineering` dependency although that knowledge artifact is absent in this installed checkout; derive reported the dangling target. The plan now links the inspected packet artifact and records the absent evidence explicitly. Existing graph validation remains the executable control. Recurrence 2026-10-13, offline acceptance publication: `reviews` was rejected by V14 and replaced with the registered `relates-to`; the new review contains one graph link, which was swept. An attempted `check-docs.py --help` ran the gate because that script has no argument parser; the premature run was cancelled and its main entry point inspected. This always-loaded class requires inspecting a script's argument handling before assuming help is inert. The final documentation gate remains mandatory; no source or gate was changed.

**APT-URI-REPRESENTATION-A · 2026-10-12 · An encoded download URI basename is compared with the decoded signed-index filename.** The F1 live simulation rejected the signed `cpp-13_13.3.0-6ubuntu2~24.04.1_amd64.deb`, size 1042, because apt emitted `%7e` in the URL.

**Class → sweep → derive → prevent:** signature: a URL-basename reader compares its percent-encoded representation directly with a repository filename. Sweep: tracked Python URL parsing under `docs/proof`, `tools`, and `tests`; B2's binder already calls `unquote`, while F1's `match_uri` did not. Derive: decode the final URL segment exactly once before comparison; URI size and uniqueness still prove the mapping, while the signed hash remains the archive authority. Control: F1 `transaction.py` uses strict stdlib decoding and rejects malformed escapes, invalid UTF-8, decoded separators and control bytes; `packet_selftest.py` tests the actual apt row, lower/upper `%7e/%2b/%3a`, literal plus, one-pass decoding, wrong size, duplicate decoded basename, and unsafe/malformed input. The regression was red on the original source with the exact 1042-byte failure, then green. Ring: offline-fast; complete Python fixture suite measured 0.527 s. Status: source-controlled; repaired live proof remains open.

**POWERSHELL-CALLBACK-SHADOW-A · 2026-10-12 · A scriptblock parameter shadows a caller path through PowerShell dynamic scope.** F1 `Invoke-Finalization([scriptblock]$Checkpoint)` caused its `Save-Checkpoint` callback to resolve `$Checkpoint` to the scriptblock rather than the checkpoint directory; checkpoint binding failed and destructive cleanup stayed withheld.

**Class → sweep → derive → prevent:** signature: a callback parameter and caller path/state share a case-insensitive variable name, and the callback resolves that state without an explicit scope boundary. Sweep: tracked PowerShell callbacks and path/state names under `docs/proof`, `tools`, and `tests`; the F1 checkpoint collision was observed, and the other finalizer callback names do not match wrapper paths. Derive: distinguish action parameters from durable path values instead of depending on lexical closure behavior. Control: the wrapper uses `$CheckpointPath`; all six finalizer callbacks use `*Action` parameter names with legacy named aliases. `SelfTest.ps1` AST-loads the actual wrapper path initialization plus `Save-Checkpoint` and `Invoke-GitCommit` bodies, invokes the real finalizer with inert child/writer mocks and temporary SHA output, and asserts canonical manifest freeze/bind directories, exact scoped Git add path, and retained SHA. It was red on the old dynamic binding and green on both Windows PowerShell 5.1 and PowerShell 7. Ring: offline-fast; complete suites measured 0.353 s and 0.254 s. Status: source-controlled; independent acceptance and repaired live proof remain open.

**R217-INTEGRATION-CONSERVATION-A · 2026-10-12 · An integration checks the wrong parent corpus or relies on an external merge-helper revision.**

Class → sweep → derive → prevent: signature: the probe requires absent older-parent
captures, or shared clone configuration executes a primary helper with different
bytes from the accepted worktree. Sweep: both parent file inventories, all 15
packet files, recovery helpers/tests, 75/93 retained payloads, historical reviews,
contract/rulings, both audit logs and the full defect register. Derive: parent
availability and helper identity are measured inputs; exact local helper output
is the register oracle. Prevent: `docs/proof/win-gpu-f1-preflight/integration/verify_integration.py`
checks every source hash, full cleanup-parent/common packet-parent evidence,
duplicate audit IDs, all 212 unique parent register entries once, exact accepted
helper blob and merged-parent order/body. It was observed red on the external
helper's register and green after local-helper recomputation. Missing/stale/broad
authorization fixtures also refuse. Ring: offline integration, measured 8.027 s;
not added to every-push checks. This register remains an always-loaded control.

**PLAT-A · 2026-10-12 · A POSIX-only `os` attribute used bare raises AttributeError on Windows.** PC readiness (PR #33) failed in the architecture recount on `os.O_NOFOLLOW` in `tools/spikes/application-contract-vectors.py`; a sweep found `os.killpg` bare in three more files. Class: `os.O_NOFOLLOW`, `O_NONBLOCK`, `killpg`, `getuid` and kin do not exist on Windows. Control: `verify-portable-text-io.py` now fails a bare use outside a function that tests `os.name`, `sys.platform` or `hasattr/getattr(os, ...)`; its self-test plants one offender and two allowed forms; red on main (7 findings), green after (`docs/proof/ofn/red-first.md`). Status: controlled.

**PLAT-A · 2026-10-12 · The same class covers POSIX-only `signal` names (SGK, residual of OFN).** `signal.SIGKILL`, `SIGHUP`, `SIGALRM` and kin, and `signal.alarm`, `pause`, `setitimer`, do not exist on Windows. OFN left two bare `signal.SIGKILL` uses (`tools/verify-application-adapters.py`, `coord_transport.py`). Control: rule (4) of `verify-portable-text-io.py` now also fails a bare `signal.<name>` outside a function that tests `os.name`, `sys.platform` or `hasattr/getattr(os|signal, ...)`; self-test gained one planted `signal.SIGKILL` offender and one `getattr(signal, ...)` allowed form; red on main (2 findings), green after (`docs/proof/sgk/red-first.md`). Status: controlled.

**PII-OUTSIDE-THE-TREE · 2026-10-12 · A privacy gate scans committed bytes while the same data leaves through another channel.** The repository is public. `tools/check-proof-pii.py` reads tracked files only, so a PR #33 comment (a raw Windows readiness log with a user path) and two PR #18 comments of 2026-10-09 (the PC machine name) were posted unchecked. The leader found them by an API scan, reposted redacted copies and deleted the originals, with operator approval.
- *Sweep:* all 152 GitHub texts (issue comments, review comments, PR bodies, review bodies) rescanned after the redaction: 0 hits. 3 found and fixed on 2026-10-12.
- *Derive:* a PII gate covers every channel that data leaves by, not only the one the tree uses; the scanner is one function, imported by each channel guard, never copied.
- *Control:* `tools/post-github-comment.py` scans the body with the `check-proof-pii.py` scanner (own-host names and `CFD_PII_HOSTNAMES` included) and refuses with exit 3, printing only the rule id and a masked form. `tools/scan-github-text.py` audits every GitHub text read-only and exits 1 on a hit. Both self-tests run in the fast ring of `tools/check-docs.py` (~0.2 s each); the runbook rule is in `.claude/knowledge/windows-proof-runbook.md`. Red-first: `docs/proof/ghp/red-first.md`.
- *Residual:* a comment posted through the GitHub web UI or a raw `gh pr comment` bypasses the wrapper. The on-demand scan is the backstop; the leader runs it at each join of a PC PR. Status: controlled.

**TORN-PAIR-READ · 2026-10-12 · A reader demands agreement between two durable records written separately, and reports the non-atomic window as a defect.** The F1 completed-run guard (`completed_guard.py:248-262` at 5b1a9bb4) appends an event (fsync) and then atomically writes its state: two durable operations. `recover.py` `guard_ok` (429-439) reads the state and then the last event, and raises `guard event/state disagree` when `sample_number != completed_samples`. Its 0.1 s poll hit the window during the Ruling 223 cleanup, which failed closed after the rollback had succeeded, so the `l3-after` proof was never taken. Ruling 224's read-only verification closed it (L3 SHA-256 42e1d0be, an exact match; target absent).
- *Sweep:* every ack/intent or event/state pair reader in `docs/proof/win-gpu-f1-preflight/recovery/recover.py` (`guard_ok`, `bind_events`).
- *Derive:* a reader of a two-record protocol accepts the record that is written first being exactly one step ahead (a sample in flight) and still refuses any other disagreement.
- *Prevent:* the PC's offline guard-reader repair, required before any future live F1 step (Ruling 224). Red-first: an event N+1 with state N returns N (red at 5b1a9bb4), while N+2, another session and verdict stop still refuse. Status: controlled (PC repair 5c1b727f, PC review ACCEPT f3094512, joined via 924a5b97; Fable owner conformance check 2026-10-12).
- *PC record (folded from the repair branch, one row per class):* Class → sweep → derive → prevent: signature: a reader demands equal generations from separately published journal/state records. Sweep: tracked Python/PowerShell under `docs/proof`, `tools`, `tests`; F1 `guard_ok` was the sole pair-equality reader. Other F1/B2 guard readers validate state/events independently; binders/freezers consume event prefixes. Both completed-guard writers append before atomic state replacement. R224's required full `recover.py` ack/intent sweep inspected `publish_intent` (previous-owner exclusion hash), `assert_ack` (presence/new digest/complete identity), all `linux`/`start_guard`/`stop_guard` assertion calls, `host_intent`/`host_ack` (no host-pair equality reader), and generic evidence copying/binding. Missing/partial/stale owner remains unknown and refuses; ownership never inherits guard in-flight acceptance. No writer or historical evidence changed. Derive: R224 treats continuing event N+1 with strictly later UTC as in flight and returns stable completed N. Equal pairs also pass; only healthy state motion during confirmation causes bounded rereads. Prevent: actual `guard_ok`/`append_event`/`write_atomic_json` controls are red on accepted `5b1a9bb4` (`guard event/state disagree`, exit 1 / 0.040 s), green after repair. Correction: first candidate `b63c1f04` waited and returned N+1, and accepted same/earlier UTC; exact return-N and strict-UTC controls were red there, then green in repair cycle 1. They prevent substituting a plausible protocol result for the numbered ruling's literal contract. Invalid binding, stop/staleness, UTC disagreement, N+2/regression, malformed complete rows, persistent invalid skew, child exit and expired budgets refuse. Healthy moving-state retries are capped at ten/0.5 s; post-unregister guard admission inherits its 12-second wait deadline. New ack-window and invalid-host-PID fixtures plus existing stale/partial/missing-owner and finalization controls prove the sweep dispositions. Ring: existing offline-fast recovery suite, 50 tests / 2.020 s; no build or live test. Detailed sweep/proof: `docs/plans/windows-gpu-f1-guard-consistency-repair.md`. Independent review remains separate. Owner `@pc-coordinator` retains packet cross-file consistency and concurrent owner-replacement risks; neither is silently cleared.

**WAIT-UNBOUNDED-A · 2026-10-12 · A test helper waits without a bound, so a hang is reported only by the 120 s watchdog, with no name.** Track PVH: `--properties-view --part=2/2` timed out twice on 2026-10-12 (load 5 and load 22) and passed on rerun; 0 hangs in 104 reruns, so the cause is not found. Two harness defects are certain. (1) `PropertiesViewTests.Pump` ended its 8 s loop and then called `GetAwaiter().GetResult()` on a task that might still be incomplete: that blocks the UI thread, which the task may need, so the deadline never fires and only the 120 s watchdog does. (2) The watchdog line named the mode and part but not the check that was running, and the child's output is buffered, so the log showed the last PASS and nothing else.
- *Sweep:* every Desktop test pump loop followed by `GetResult()`. `PropertiesViewTests.Pump`, `ShellWindowTests.Pump` and 7 inline loops in `ShellWindowTests` had the shape; `CatalogDialogTests`, `ControllerSectionTests`, `ExportTests` and `SectionEditorTests` already threw a `TimeoutException` and were left alone. Not changed: `GetAwaiter().GetResult()` on a `Task.Run` or a controller call with no UI dependency (they cannot starve themselves).
- *Derive:* a helper that waits has a deadline, and past the deadline it throws a message naming the operation. A watchdog is the last resort, not the reporter.
- *Control 1:* `DesktopChecks.PumpToCompletion(task, what, deadline)` is the one pump; both `Pump` helpers and the 7 inline loops call it. `Pump_NeverCompletingTask_ThrowsNamedTimeoutAtDeadline` (fast ring, `--properties-view`, 0.25 s) hung on the old body (SIGALRM at 20 s) and throws within the deadline on the new one.
- *Control 2:* each child writes the name of the check it is about to run to a sidecar file (`CFD_TEST_INFLIGHT_FILE`, one overwrite per check, about 0.04 ms by a Python proxy, Inferred for .NET) and removes it on a clean exit; the parent's `FAIL TIMEOUT` line ends `; in-flight check: <name>` or `(unknown)`. `TimeoutLine_NamesInFlightCheck_OrUnknownWithoutNote` (fast) and `Timeout_SleepingChild_NamesItsInFlightCheck` (readiness, about 3 s) prove it.
- *Residual:* the hang itself is not reproduced. The next TIMEOUT line names the check; chase that. Status: controlled (the reporting); open (the cause).

**FROZEN-PATH-UNNAMED-IN-BRIEF · 2026-10-12 · A track edits a path that an earlier ruling froze because its brief never named the freeze.** Signature: a merge diff changes `tools/qualify-windows-runtime.py`, one of the six files Ruling 40 froze, in `e6655114` (track OFN); the OFN brief named the portability goal, not the freeze; nothing at the join compared the diff with the rulings. Ruling 222 kept the edit retroactively and asked for a control.
- *Sweep:* `docs/notes/rulings.md` read for freezes, frozen, lease, authored-path, exact-hash and do-not-edit. One path-level freeze is stated as a freeze: Ruling 40's six authored files (admitted since by Rulings 42, 43, 44, 45, 48, 51, 222, each cited in `docs/coordination/frozen-paths.json`). The per-track leases (for example Ruling 13's G3 freeze) end with their track and are not registered; none was invented.
- *Derive:* a freeze is data a tool can read (path to ruling), not a sentence in a ruling; an edit to a frozen path needs a ruling newer than the freeze that names the path.
- *Control:* `tools/check-frozen-paths.py` refuses a merge diff (`HEAD^1..HEAD` at the join) that changes a registered path unless a commit message, or an added ruling section in a changed `docs/proof/` or `docs/notes/` file, cites `Ruling N` with N newer than the freeze and names the path. It runs in `docs/coordination/join.json` checks (~0.05 s); its `--self-test` (nine cases, ~0.8 s) and `--validate` run in `tools/check-docs.py`. `--paths <owned paths>` lists the frozen entries under a track's paths; `briefs/common.md` tells each track to run it at start. Red-first: `docs/proof/frz/red-first.md` (refuses `e6655114`, allows it once Ruling 222 is in range).
- *Residual:* the registry holds only freezes someone registers; a new freeze ruling needs its entry (add it in the same change as the ruling). The check proves a citation exists, not that the ruling means to admit the edit. Status: controlled.

**READER-SHARE-DELETE sibling · 2026-10-13 · A proof PowerShell reader opens a live, appended file with default sharing (Ruling 229).** F1 attempt 1 failed in `Invoke-Preflight.ps1` (`[IO.File]::ReadAllText` on the guard's append-only `completed-guard-events.jsonl`, FileShare.Read against a live writer handle through drvfs). The C# scan never looked at `.ps1`. **Class → sweep → derive → prevent:** signature: `[IO.File]::ReadAll*`/`OpenRead`/`OpenText`, `[IO.File]::Open` with no FileShare, or `Get-Content` on a path that is a `live` directory or a `*.jsonl` file (directly or through the variable that holds it). Sweep: 9 hits in 5 scripts under `docs/proof/` (win-gpu-b1 x4, win-gpu-b2 x3, win-gpu-f1-preflight x2); none under `tools/`. Control: `tools/check-reader-sharing.py` now scans `docs/proof/**/*.ps1` and `tools/**/*.ps1`; allow-marker `# reader-share: reviewed <ruling>`; enforced now with the 9 existing hits pinned by path plus SHA-256 of the line (a new hit or an edited pinned line fails; a date would turn main red over frozen delivered proofs, markers would edit their bytes; `--no-grandfather` audits); self-test plants 3 offenders and 6 allowed forms; red-first in `docs/proof/rsx/red-first.md`. Residual: "live" is a naming heuristic, a writer under another name is not seen; the PC repairs the F1 reader. Status: controlled.

**POWERSHELL-REDIRECT-PARENT-EXIT-A · 2026-10-13 · A missing redirection parent prevents a gate from starting while stale `$LASTEXITCODE` reports success.** A final docs-check wrapper redirected with `*> .tmp-tests/final-docs.txt` before `.tmp-tests` existed. PowerShell emitted non-terminating `Out-File` and `Get-Content` errors, never launched `check-docs.py`, then exited with the prior native status 0. **Class → sweep → derive → prevent:** signature: a native gate is redirected to a repo-local scratch file without first admitting its parent, followed by `$LASTEXITCODE`-based success. Sweep: the failed ad-hoc wrapper was the only current instance; committed gate launchers already create their output directories or run directly. Derive: native exit status cannot classify a PowerShell redirection failure that occurs before native process creation. Control: the always-loaded project rule in `AGENTS.md` requires the parent plus terminating PowerShell errors, or a direct gate run, and immediate exit capture. The final verification ran `py -3 tools/check-docs.py` directly. Status: controlled for future sessions.

**2026-10-13 reader composite follow-up:** accepted reader delta `70d022bf` is replayed on exact helper ancestry `37b96e47`, preserving its additional R225/R230 authority and ownership controls. Actual state/event readers now use ReadWrite|Delete sharing; AST-loaded `SelfTest.ps1` tests concurrent append/delete, BOM state and incomplete trailing events. Composite red: missing FileStream opener; green on Windows PowerShell 5.1/7, 0.470/0.354 s. Exactly two F1 grandfather entries are removed; seven immutable B1/B2 entries remain. `verify_composite_r233.py` reconstructs the accepted delta and conserves 5,379 other parent blobs, including every authority/helper/test/evidence blob; whole older-branch replacement is refused. Ring: existing offline-fast reader tests and one bounded functional ring; new packet blobs remain PREPARED-UNAUTHORIZED for fresh independent review. Proof: `docs/proof/win-gpu-f1-preflight/composite-r233.md`.

**RAW-CAPTURE-BLOB-MISMATCH recurrence 3 · 2026-10-13 · A capture folder had no `-text` rule, so Git stored a CRLF capture as LF (Ruling 229).** F1 attempt 1's `invocation-contract.stdout.txt` was 26 bytes CRLF in the manifest and 25 bytes LF in the blob; `.gitattributes` covered only run-1 and recovery-1, so each new capture folder repeated the defect. **Class → sweep → derive → prevent:** signature: a file listed in a `capture-manifest.json` whose `git check-attr text` is `auto` or unspecified. Sweep: 17 manifests; 11 folders had files at `text: auto`. Control: `tools/check-capture-text-attr.py` (fast ring, ~0.3 s, self-test on a throw-away repo); root `.gitattributes` now has `-text` for the 11 folders (no blob changed). `text` with an explicit `eol=` (the authored sources of win-gpu-b1/b2/g1/qualification) is allowed as a declared choice. Residual: a new folder fails the check until its `-text` line is added (the message names it); the add wrapper's CRLF-warning failure is a PC item. Status: controlled.

**RULING-NUMBER-PRECLAIM · 2026-10-13 · A hash-bound request hard-codes a ruling number that the other machine has already used.** Twice in one day the PC built a hash-bound authorization with a fixed ruling number that the Mac had already spent. The F1 cleanup authorization named Ruling 222, which was taken by the OFN frozen-file ruling, and the PC reissued it as 223. Then the attempt-1 cleanup verifier (`cleanup.py` at `0f478493`) hard-coded `RULING = 229` while Ruling 229 on main was the disposition, which itself named the authorization as 230 (Fable owner review, 2026-10-13). Each time, the verifier could never be satisfied, and the only cost was a reissue round. Root cause: the number is chosen on the PC from its view of main, while the Mac keeps recording rulings.
- *Derive:* the ruling number of a hash-bound authorization is assigned by the leader in writing, as Ruling 229 did ('the next ruling (230)'), before the PC hashes anything. A verifier reads the number from the authorization it binds, never from a constant.
- *Prevent:* (1) the leader's disposition ruling names the authorization's number (done in Rulings 224 and 229); (2) the PC's verifiers take the number from the authorization (requested in the PR #34 HOLD, 2026-10-13). Status: the leader control is in place; the PC verifier change is pending.
*2026-10-13 (leader, Ruling 234).* The leader control (naming the next ruling's number in advance) collided with `verify-ruling-citations.py`: Ruling 234 wrote the literal next ruling number, which no heading defined yet, and the PR #38 join stopped at step 8. *Derive:* reserve the number in words ('the next ruling number after this one (234 + 1)'), never as a literal citation. *Control:* the citation gate itself; it refuses the literal form, so the wording is enforced.

**IMPORTLIB-UNREGISTERED-MODULE / DYNAMIC-IMPORT-MODULE-REGISTRATION · offline follow-ups, 2026-10-13.** Class → sweep → derive → prevent: manually created modules must enter real `sys.modules` before execution/use; dataclass namespace resolution made the offline defect observable. Broad tracked-Python AST sweep finds 24 unregistered active flows in 20 pack/runtime/tool/test/F1 recovery files. Each gains immediate `sys.modules[spec.name] = module`; `index_retained.py` also imports `sys`. Ten immutable historical proof loaders remain exact SHA-256/line pins, never active-runtime exclusions. Control: `tools/check-importlib-registration.py` self-test plus real scan are wired into `tools/check-docs.py`, fast/docs ring, first staged scan 251 files / zero failures / 1.430 s. Twenty-four flow cases cover imported aliases, registration order/key/module, unknown conditional factory identities, definition and exception headers, registry/spec rebinding and decoys. Six pin controls cover exact/stale/changed/new-unpinned and forbidden tool/F1 paths. Independent review's definition-default counterexample was red before correction. Pins outside `docs/proof` or active F1 directories refuse; a new historical manifest entry is a visible independent-review boundary, not an automatic exemption for runtime code. Static detection is conservative and does not prove arbitrary reflection/interprocedural Python. Exact pins, residuals and final validation: `docs/proof/win-gpu-f1-preflight/offline-followups.md`. PREPARED-UNAUTHORIZED; no live action or historical evidence alteration.

**TEST-ASSERTS-SOURCE-NOT-BEHAVIOUR · 2026-10-13.** Class → sweep → derive → prevent: the helper read-only test searched source strings while missing the real CLI import boundary. Sweep: replace `tests/test_f1_r228_cleanup.py::test_owned_checker_is_read_only` with a stage/guard subprocess test of the actual checker and production caller-derived argv. Only interpreter/local filesystem seams are mapped; the fixture executes real packet dataclasses/owner logic with synthetic empty ps and forbidden process/signal boundaries. Control: exact one-line OWNED-ABSENT, zero exit and empty stderr; separate unregistered-dataclass fault returns only the stable import-failure code. Red: temporary production-source copy with only registration removed produces two failed stage/guard subtests, return 5, 0.160 s; tracked checker/evidence untouched. Green focused union 95/95, 9.444 s before final metadata. Test correction controls platform differences through `PureWindowsPath` argv construction and exact `splitlines()` assertions, which accept native line endings while refusing extra protocol lines. Ring: existing offline-fast Python discovery; no full ring authorized on this author branch. Live absence and Mac execution are not asserted. Proof and final counts: `docs/proof/win-gpu-f1-preflight/offline-followups.md`.

**REVIEW-ENUM-CONTRACT-A recurrence, 2026-10-13 attempt-2 request:** a temporary snapshot producer constructed the checker path under recovery/ without resolving it. Checked git-show refused the nonexistent blob before writing. Sweep: all 27 snapshot paths now resolve at the exact base; the checker is under attempt-1/cleanup/. Derive/control: discover paths first and require successful checked Git blob lookup for every snapshot entry. Existing offline check, no new test cost.

**RULING-NUMBER-PRECLAIM scope recurrence, 2026-10-13 attempt-2 request:** the author extended the new-epoch-before-attempt-1 condition into a distinct-new-epoch requirement for attempt 2. Independent review refused that overclaim. Sweep: request prose and authority JSON now leave reuse-versus-reclaim to Mac; historical samples never substitute for fresh activation/pre-WSL samples. Control in this always-loaded register: transcribe a ruling condition with its explicit attempt scope; unresolved scope stays a decision request, never an added obligation. No live authority was produced.

**F1-RENEWAL-AUTHORITY-LIFETIME-A · 2026-10-13.** Class → sweep → derive → prevent: a helper that mutates authority outlives or only partially inherits its owner's admission. Sweep: supervisor startup, reused output files, worktree/branch/source admission, coordinator bytes, read/renew race, parent PID reuse, and rollback after lease loss. Derive: share full admission, hash the mutator primitive, CAS the exact epoch/ref OID, bind owner creation identity, refuse preexisting run evidence, and distinguish bounded rollback from new work. Controls: `test_f1_attempt2_renewal.py` successor/owner/admission fixtures; `f1_attempt2_startup.ps1` actual startup; `f1_attempt2_rollback.ps1` actual finalization matrix and five-second identity sampling cadence. Independent review found the initial gaps; cycle-1 reds failed before repair. Ring: focused offline-fast; proof and measured costs in `attempt-2/admission-proof.md`. No live renewal or lifecycle test was run.

**F1-PLAUSIBLE-EVIDENCE-A · 2026-10-13.** Class → sweep → derive → prevent: listing expected filenames or only a PID/parent relation implies proof of a measurement that was absent or replaced. Sweep: activation/pre-live samples, renewal marker/events/stderr/exit, both keepalive processes, retired GUIDs, and exact epoch token matching. Derive: cross-bind schema, run, epoch, process creation identity, full commands, timestamps and hashes; fail to `Not recorded` when incomplete. Controls: `f1_attempt2_evidence.ps1` deletes/mutates every receipt input; process tests replace child name/creation/command; Python authority tests reject epoch-prefix collisions. Parent-observed CIM timestamp and full representation are recorded with provenance in the admission proof. Ring: focused offline-fast.

**IMPORTLIB-UNREGISTERED-MODULE recurrence, 2026-10-13 attempt-2 supervisor:** the new coordinator loader initially omitted registration. The existing staged-file scanner rejected the production loader before publication (255 files, one failure); `sys.modules[spec.name] = module` immediately precedes execution and the same scan passes. Sweep: the one new runtime loader and all tracked dynamic imports. No exclusion or historical pin was added. The legacy AST cleanup fixture also needed explicit attempt-one context after production gained the attempt branch; its original failure assertions pass unchanged once the fixture supplies that context.

**POWERSHELL-TIMESTAMP-COERCION-A · 2026-10-13.** Class → sweep → derive → prevent: JSON runtime differences materialize a timestamp as DateTime rather than string; passing the object into Parse(string) culture-formats it and loses subsecond precision. Sweep: attempt-2 startup ordering, receipt marker comparison, and sample chronology. Derive: preserve typed DateTime/DateTimeOffset ticks and only round-trip parse strings carrying an explicit offset, reusing the existing guard parser. Control: `f1_attempt2_controls.ps1` checks seven fractional digits across string/UTC/local/offset representations and refuses missing offsets; actual startup and receipt suites run on Windows PowerShell 5.1 and PowerShell 7. Parent observed PS7-only red startup/receipt; normalized production paths pass both. Ring: offline-fast.

**CALIBRATION-OPTIMUM-AT-EDGE · 2026-10-13 · A sweep's best value sits at the edge of the tested range and is committed as the optimum.** Signature: PR #40 measured Desktop slots 2/4/6/8 on the PC; the wall fell at every step (340 → 207 → 153 → 134 s) and `measure-desktop-slots-best.py` printed `BEST 8`, so the PC proposed `limit.desktop_slots=8`. The PC has 20 logical processors, so its untested default is 12: the line would have pinned it below a count nobody had measured. The Mac leader caught it by hand and held the PR. *Class:* a minimum chosen over a range whose last point is still the lowest is not a minimum; the trend has not turned. *Sweep:* `tools/measure-desktop-slots.sh` + `measure-desktop-slots-best.py` are the only range-sweep pickers in `tools/` (the ring and readiness scripts compare against fixed limits, not a sweep). The Mac's own count has the same shape: B3 measured only 8 and 10 slots (46.0/46.4/43.7 s vs 40.5/40.4/40.3 s, `WorkbenchTests.cs` comment at the slot pool) and took 10, the largest N tested. Open item: measure 12 and 14 on the Mac before relying on 10 as an optimum. *Derive:* the picker refuses to name a best at the largest N tested. *Control:* `measure-desktop-slots-best.py` prints `AT-EDGE <N>` and exits 3 when the best qualifying N is the largest N tested (and more than one N was run); the script's `--self-test` has the case (2 → 4 falling, want exit 3 `AT-EDGE 4`), red before the change. The check fires on the normal path of every calibration run; the self-test is run by hand (no gate runs it; cost under 1 s).

**MEASURE-CONTINUES-AFTER-INTERRUPT · 2026-10-13 · A measurement loop treats a killed child as a result and runs on.** Signature: during the PR #40 extension the PC stopped a failing N=10 sample; the outer `measure-desktop-slots.sh` kept running and started N=12, writing `12,1,95098,0,0,15.62,127,pass`: a child that exited 127 with a partial log that held only listed expected failures, so `check-expected-failures.py --status 127 --host windows` returned 0 and the row read `pass`. *Class:* an exit status outside the harness's own codes (0 or 1) is a killed or unlaunched child, never a test verdict, and an interrupt must end the loop, not the child. *Sweep:* (1) `measure-desktop-slots.sh`: fixed. (2) `tools/run-tests.sh` makes the same classifier call, so a killed Windows harness whose partial log holds only listed failures would also read green. Not changed here: the Windows raw exit of every harness on an expected-failure run is not recorded on the Mac (the Desktop harness's is 1, from the 12 PR #40 samples), and tightening the shared checker on an inferred exit table could fail the Windows ring. Open item: the PC records each harness's raw exit on one ring run, then `check-expected-failures.py` refuses statuses of 126 or more. (3) `verify-windows-store.py` passes its code to the same checker: same open item. *Control (measurement script):* `classify_log` returns `interrupted` for a status of 126 or more and the loop exits 130 on it; an INT/TERM trap exits 130 instead of letting bash continue. The `--self-test` has the exit-127 case; on the old path the checker returned 0 for it (red, observed 2026-10-13).

**HOST-ARCH-ASSERTED · 2026-10-16 · A test or tool asserts the host CPU architecture instead of recording it.** Signature: on the Windows ARM64 laptop (Ruling 238) `WindowsNative_Environment_RealNtfsX64` failed `Expected X64; actual Arm64` with SDK 10.0.203 and 10.0.402 alike, though every store-layout and native test beside it passed. *Class:* a check written on one machine turns that machine's architecture into a requirement; on a second architecture it fails for a reason unrelated to the property under test. *Sweep:* `tools/qualify-windows-runtime.py` (lines 127, 169, 202) requires `architecture == "X64"`; `tools/spikes/WindowsRuntime/Program.cs:34` refuses non-X64; `src/CfdWorkbench.Desktop/CfdWorkbench.Desktop.csproj` lists `osx-arm64;win-x64` only, so there is no `win-arm64` publish, and `tools/verify-application-adapters.py` checks `win-x64` only. Not changed here (outside the approved scope): open items under Ruling 238. `WindowsNative_Layouts_SdkX64` checks 64-bit struct layouts, which are the same on ARM64, and passes there. *Derive:* admit the architectures the product targets (x64 and ARM64 under Rulings 237/238) and print the one that ran. *Control:* the test now requires `X64 or Arm64` and its `NATIVE-ENV` line records `arch=`; red observed on the laptop before the change (UNEXPECTED in two ring runs), green after. The test keeps its name because `tools/verify-windows-store.py` and earlier receipts cite it. Ring: fast (Core part 1/3), cost unchanged.

**DRAIN-ON-ARM64-LAPTOP · 2026-10-16 · OPEN · The ring's drain check fails on a Desktop child whose pipe stays open after it ends.** Signature: on the Windows ARM64 laptop, NTFS checkout, the ring fails `DRAIN --<group> --part=<n>: its output did not reach end of file within 10 s of the child ending (a process outside the tree holds the pipe)`, exit 125, in a different Desktop group each time (`--views` 1/2 and 2/2, `--section-editor` 2/2, `--controller-shell`). Observed runs with SDK 10.0.402: node reuse on, 2 and 1 DRAIN; `dotnet build-server shutdown` then `MSBUILDDISABLENODEREUSE=1`, 0; `MSBUILDDISABLENODEREUSE=1` with earlier build nodes still alive, 1. One run with SDK 10.0.203 had 0. *Hypothesis disproved:* a reused MSBuild node holding the pipe (the reuse-off run without a shutdown still failed), so the `MSBUILDDISABLENODEREUSE=1` control was backed out before it shipped. *Not known:* which process holds the handle, and whether it is SDK-, load- or ARM64-related; four runs do not separate these. *Class:* a bounded wait that fails names the time it waited and nothing else, so every failure is reasoned about afterwards instead of measured when it fires (IO2, IO5). *Sweep:* `RunBufferedWithin` was the only drain in the Desktop harness; `tools/run-windows-store-gate.py` bounds a drain on its kill path (CLEANUP-BLOCKS-CEILING) after the gate has already failed, so it names nothing to derive from and is unchanged. *Derive:* name the holder while it still holds (2026-10-18). The pipes are anonymous (NtQueryObject returns STATUS_OBJECT_PATH_INVALID on a CreatePipe end, observed) and the kernel hides handle-table object addresses from an unelevated process (observed: every `Object` field is 0), but the named-pipe file system gives both ends of one pipe the same `FileInternalInformation` index number and different pipes different ones (observed), so a holder is matched read-only: the harness now pumps the child's pipes on its own threads (so it holds the read ends and knows their index, and end of file is read from the kernel with no thread-pool hop), and on DRAIN every pipe handle of every process this user can open is duplicated and its index compared. *Control:* `tests/CfdWorkbench.Desktop.Tests/PipeHolders.cs`; the DRAIN line carries the child's exit and time and each holder with its parent, start time, relation (a descendant of the child, a child of this harness, outside the tree) and the streams it holds `(verified by pipe id)`, or, when none holds one, the scan's counts and the processes started during the child's life; a `DRAIN-EOF` line then times, per stream, when end of file arrived (up to 20 s more) or that it was still open. Red-first readiness check `Drain_OrphanGrandchild_IsNamedAsThePipeHolder` (StageTimingTests, about 5 s): a child whose grandchild inherits the pipes and outlives it exits 125 with the grandchild named (observed: `a descendant of the child) holds stdout, stderr (verified by pipe id)`, EOF 5.1 s after the child ended on both streams). Verified on the way: .NET passes `bInheritHandles=true` on every CreateProcess (runtime source, release/10.0) and closes the child-side pipe ends inside its create-process lock, so a grandchild started with no redirection inherits the parent's pipes (the probe's shape) but a sibling started by the same harness cannot inherit another child's. Scan cost: the holder can be short-lived, so processes are snapshotted first, lineage and siblings are scanned before the rest, and all index queries run concurrently under a 1 s deadline (sequential 250 ms timeouts let 29 stuck queries outlive the grandchild, observed). First real reading (ring run 1, 2026-10-18, with the harness still reading through .NET's async `BeginOutputReadLine` and the scan limited to the child's lineage): `--controller-shell` exited 1, no descendant alive at +10 s, nine sibling Desktop children started during its life, and end of file arrived 14.6 s after the child ended. Then three ring runs with the harness pumping the pipes on its own threads: 0 DRAIN in 3 (Desktop 58, 56, 56 s; 779 PASS each), against 1 in 1 before on this tree and 3 in 4 in the 2026-10-16 handoff. *Inferred, not yet verified:* the late end of file was the harness's own async reader (its completion runs on the thread pool, which the harness also blocks with one `Task.Run` per child slot), not a foreign holder; what would confirm it is a DRAIN under the new reader that names no holder by pipe id while the EOF line still shows a late arrival, or ten more clean runs. Status stays OPEN until that count exists; the detector keeps failing closed either way.

**TEMP-REPO-INHERITS-THE-DRIVE · 2026-10-18 · A test derives a real-world path from the ring's temp dir, which sits under the checkout, so the repo's drive letter becomes an unstated test premise.** Signature: `test_Execute_HelperDiagnostic_BindsSanitizedCodeAndStops` (`tests/test_f1_cleanup_owned_check.py`) passed on the old PC (repo on C:) and failed on the laptop (repo on D:) with `KeyError: 'diagnostic_code'` in all five subtests, on main, under `tools/run-tests.sh` only. The ring sets TMPDIR/TMP/TEMP to `.tmp-tests` inside the checkout, `tempfile.TemporaryDirectory()` returned a `D:\` path, and `cleanup.py`'s `linux_path` refused it ("exact nonspace C: path required") before the owned-stage check ran, so no diagnostic code was ever bound (the log was empty; observed with a probe under both environments). From a shell, with the temp dir on C:, the same test passed. Its skip condition named a proxy (`sys.platform == "win32"`) for the real premise (a `C:\` temp root). *Class:* a fixture that builds a path from the temp dir inherits everything the ring's temp dir inherits, here the drive; and a skip condition that names a proxy for the premise passes exactly where the premise fails. *Sweep:* `tests/*.py` and `tools/*.py` for `C:\` and `/mnt/c/` literals: `test_f1_r228_cleanup.py` uses `C:\moved` as registry data only; `check-proof-pii.py`, `post-github-comment.py`, `check-wsl-inline.py` and `check-slicer-open.py` carry them as redaction samples or program paths, not as paths derived from the temp dir. `test_f1_cleanup_recovery.py` already stubs `linux_path` in its three cases. No other test derives a drive-bound path from the temp dir. *Derive:* a test of the diagnostic binding does not need a real WSL path; the translation is `linux_path`'s own contract, tested where it is called for real. *Control:* the test stubs `linux_path` as its sibling file does, so it runs from any drive: red (5 subfailures with the temp root on D:) then green under the ring's temp variables and without them, measured 2026-10-18. The skip stays PC-only on the recorded join condition and its reason now says so, not the drive. Ring: fast (Python unittest). Cost: unchanged.

**READINESS-NOT-ASSESSED-UNRULED · 2026-10-18 · A runner knows a script's "not assessed" exit for one script only, so the same convention in another script reads as red.** Signature: the first readiness run with a Windows sole leader (the laptop, HEAD a0361739) was RED at `tools/verify-application-core.py` (exit 1, a `SystemExit` with a message) and `tools/verify-application-adapters.py` (exit 4), both printing "Not assessed" on Windows by design, while `tools/run-readiness.py`'s `ENTRY_RULES` carried a `notAssessed` exit only for `verify-windows-store.py`. On the Mac leader both verifiers ran for real, so the gap never fired. *Class:* a convention held as a per-script rule covers only the scripts someone remembered to list; a new host that takes the other branch of every script finds the unlisted ones at once. *Sweep:* `tools/*.py` for an exit-4 "not assessed" path: `verify-windows-store.py` (ruled), `verify-application-adapters.py` (exit 4, unruled), `verify-application-core.py` (a message exit, so exit 1, unruled), `run-windows-store-gate.py` (maps the store verifier's exit 4 itself). No other readiness entry has a not-assessed branch; the recount scripts and the harnesses fail or pass. *Derive:* every script with a not-assessed branch exits 4 and is named in the runner's rules, with a self-test case per name. *Control:* `verify-application-core.py` exits 4 on Windows like the other two; `ENTRY_RULES` names both application verifiers with `notAssessed: (4,)`; the `--self-test` runs each name at exit 4, 0 and 1 and wants not-assessed, ok and fail, red before the rule (observed: "exit 4 gave ring 1 and status fail" for both). Ring: readiness (`--self-test` by hand; check-docs TEST-RING reads the entries). Cost: the self-test's new cases add about 1 s.

**FRAME-GATE-RULE-DIVERGENCE · 2026-10-18 · Two frame budgets in one readiness harness apply different verdict rules, so the same host noise is a MISS in one check and a FAIL in the other.** Signature: on the laptop (ARM64, RenderScaling 2) `Readiness_CameraStep_NoPaneRefresh_Under8Ms` failed five of six runs (p95 10-20 ms against 8) while `Readiness_OrbitFrameP95Under33Ms`, over its budget in the same runs (37-48 ms against 33), printed READINESS-MISS under Ruling 81 because Windows records no load. The per-sample print (`CFD_DIAG_STEPS=1`, two runs) shows a 1 ms median step with one or two isolated 14-20 ms samples among 24 warm samples in every step type, and draw times that alternate between 2.5 ms and about 18 ms; the p95 of 24 samples is the second-largest value, so two outliers decide it. The ANGLE native for win-arm64 is present in the build output (`av_libglesv2.dll`), so a missing GPU path is not the explanation; what the outliers wait on is Inferred (the render thread's frame at 2880x1800 device pixels) and open. *Class:* a budget rule written into one check and not into its sibling; the host that first takes the other branch finds the difference as a red. *Sweep:* the Desktop readiness frame budgets: `Readiness_OrbitFrameP95Under33Ms` (RequireFrameBudget), `Readiness_CameraStep_NoPaneRefresh_Under8Ms` (bare `p95 > 8`, fixed here), `Readiness_WindowRenderPlan3d_Under33Ms` and `Readiness_NewFoilDrag_FrameP95Under100Ms` / `Readiness_NewFoilCommit_P95Under250Ms` (their own prints; not over budget on any host so far, left as findings). *Derive:* one verdict rule for every frame budget: over the limit fails at a quiet recorded load and is a MISS above the gate or with no load recorded. *Control:* the camera-step check collects every step's p95 and hands the worst to `DesktopChecks.RequireFrameBudget`; on the laptop it now prints `READINESS-MISS ...:side_arrow_pan value_ms=19.46 target_ms=8 load=not-recorded gate=24` and no FAIL (two runs), where before the change it failed. The pane-refresh count stays a hard FAIL. `CFD_DIAG_STEPS=1` prints every sample for the next investigation. Open gap, named: Windows records no load, so no frame budget can fail there; a Windows load source (processor queue length or a CPU-time sample over the check) is the next control. Ring: readiness. Cost: unchanged.
- **Status 2026-12-08 (track N2, branch tests/windows-load-source):** `Readiness_SectionReleaseFreeze_Under50Ms` printed its own READINESS-MISS at any load and passed; it now goes through `DesktopChecks.RequireFrameBudget` with the shared load source, and its second `getloadavg` probe is deleted. Every Ruling 81 frame check now has one verdict rule. Red: MISS + PASS on main at quiet load; FAIL at load 0.33 with the fix (`docs/proof/track-n2-load-source/README.md`).

**PRECONDITION-FAILS-AS-ORACLE · 2026-10-18 · A fixture's scroll-into-view does not land, and the oracle reports the consequence ("background does not enclose text") instead of the precondition.** Signature: `ThemeMatrix_ShellControls_AppliedContrast` failed on the laptop at RenderScaling 2 (readiness, three runs) with "Painted background does not enclose text on MainWindow"; the Ruling 221 diagnostic printed offset 120, viewport 584, row top 584: the second Browser row sat exactly one row below the fold after `BringIntoView`, the shape `docs/proof/tmx/diagnosis.md` reproduced on the Mac at an emulated 1.5 (offset 2.67 where 35 was needed). The Windows print the diagnosis asked for is now in hand: `BringIntoView` leaves the row at the fold on Windows at 2.0 too, so its product-side question (a keyboard user focusing a Browser row below the fold) is Verified as worth filing, not emulation noise. *Class:* when a fixture's precondition can fail, the oracle's message names the wrong defect, and the register's DPI-A history shows how long a misnamed failure stays open. *Sweep:* the other `BringIntoView` callers in the Desktop tests: none (`rowItems[1]` was the only one). *Derive:* a fixture proves its precondition before the oracle runs, and names it when it fails. *Control:* `ScrollRowIntoView` calls `BringIntoView`, scrolls the outer `ScrollViewer` by the remaining overflow itself, and throws "Browser row could not be scrolled into view at scale S: top, height, viewport, offset" when the row is still outside the viewport; red first on the laptop (the assert alone: top 584, viewport 584), green with the scroll (offset 160, row at 544, all four themes, 2026-10-18). Open, product: whether the Browser's keyboard navigation scrolls a below-the-fold row into view on Windows at 1.5 and 2.0 (docs/proof/tmx/diagnosis.md §4 (a)). Ring: readiness. Cost: unchanged.

**KILLED-HARNESS-READS-AS-VERDICT · 2026-10-18 · A classifier accepts any exit status as long as the partial log holds only listed failures, so a killed harness can read as a pass.** Signature: MEASURE-CONTINUES-AFTER-INTERRUPT (2) and (3), 2026-10-13: `check-expected-failures.py --status 127` over a partial log of listed failures returned 0 in the measurement script; `tools/run-tests.sh` and `verify-windows-store.py` make the same call. The open item was to record each harness's raw exit on one Windows ring run before tightening the shared checker. Recorded 2026-10-18 on the laptop (ring green, 101 s): Core parts 1, 1, 1; Desktop 1; Cli 1; Analysis parts 0, 0, 0; Python 0. Every harness exits 0 or 1. *Class:* an exit status outside a harness's own codes is a kill or a launch failure, never a verdict; a classifier that reads only the log cannot tell a finished run from an interrupted one. *Sweep:* the three callers of the checker pass the harness status: `run-tests.sh` (fixed here by the shared rule), `verify-windows-store.py` (same rule, same fix), `measure-desktop-slots.sh` (its own `interrupted` class since 2026-10-13). No other caller. *Derive:* the status is part of the verdict: 126 and above is refused before the log is read. *Control:* `check-expected-failures.py` prints `UNEXPECTED harness exit N: a killed or unlaunched harness, not a verdict` and exits 1 for any status of 126 or more; two self-test cases (exit 127 over a log of only listed failures, red before the rule: exit 0; exit 137 with no FAIL line). `run-tests.sh` prints each harness's raw exit on its summary line (`exit N`) on every run, so the next tightening reads a measurement, not an inference. Ring: every join (the checker runs in the Windows ring; its self-test in check-docs). Cost: unchanged.

**LOCK-PINS-A-MOVING-SUITE · 2026-10-19 · A package lock pins exact versions from a suite that drops superseded versions, so the lock stops resolving on every architecture, not only the one it was never built for.** Signature: the Ruling 237 plan's read-only probe (`docs/proof/win-gpu-f1-preflight/arm64-spike/lock_resolution_probe.py`) resolved the frozen 135-row B2 amd64 lock plus the 14 F1 extra roots against the arm64 indices: 142 of 149 at the locked version, three native compiler rows named by the x86-64 triplet, three rows absent on arm64 (`libquadmath0`, `cuda-nsight-13-2`, `cuda-opencl-13-2`), and `linux-libc-dev` at 6.8.0-147.147 where the lock says 146.146. The same read of amd64 `noble-updates` showed 146.146 gone there too: the lock the x64 packet would have asked for no longer exists on its own architecture. *Class:* a point-in-time pin of a dependency's full expansion against a suite whose publisher removes superseded versions; the lock is correct the day it is written and unresolvable later, and a cross-architecture reading mistakes the drift for an architecture difference. *Sweep:* the B2 `package-lock.json` (135 rows, `noble`, `noble-updates`, `noble-security`, NVIDIA x86_64); `transaction.py` EXTRA_ROOTS (OpenFOAM 2512.0-2 pins still present on both architectures, Verified; the unpinned compiler and MPI roots are fine); the rootfs pin (`current/` is a moving pointer, but the pinned bytes are hash-bound and locally held, so it drifts only when re-downloaded). *Derive:* pin what the publisher keeps (a release root such as `cuda-toolkit-13-2=13.2.2-1` and `openfoam2512=2512.0-2`), and record the expansion the run resolves, per architecture, as an output hashed against the signed indices of that run; keep the old lock as a reference for a report, never as the roots. *Control:* `tests/test_f1_transaction_roots.py` (node C3, landed 2026-10-19; ring: offline-fast): `Roots_Arm64IndexFixture_Resolves` (the pins resolve over the section 4.2 arm64 rows and none of the amd64-only rows is asked for), `Roots_AbsentPin_Refuses` (`transaction.check_pins` refuses an absent pin, another version, and a missing `make:<arch>`), `Roots_Amd64B2Fixture_ExpandsTo135Rows` (B2's recorded simulate output equals its committed 135-row lock at SHA-256 `2306d58e...`, the toolkit pin is in the amd64 roots, and the F1 pins refuse over the B2 expansion), and `Inputs_B2LockLeavesTheInputSet`; at run time `transaction.py lock` runs the pin check before any index read and refuses a row of another architecture. The probe (`lock_resolution_probe.py`, exit 3 on a missing locked version) stays a by-hand reading of the live indices. Cost: eight index reads over HTTP, nothing installed.

**EMULATED-PROCESS-REPORTS-AN-EMULATED-OS · 2026-10-19 · A process that runs under CPU emulation reports the emulated architecture as the operating system's, so a host-identity read from the process's own view records the wrong machine.** Signature: the red-first PowerShell suite for F1 re-scope node C1 (`tests/f1_architecture.ps1`) ran under Windows PowerShell 5.1 on the ARM64 laptop and recorded `host=amd64`: that `powershell.exe` is an ARM64X image, and started from an x64 parent (the Bash tool here) it runs as an x64 process; then `RuntimeInformation.OSArchitecture`, `ProcessArchitecture` and `PROCESSOR_ARCHITECTURE` all say x64, `PROCESSOR_ARCHITEW6432` is empty (x64-on-ARM64 is not WOW64), and nothing in the process view disagrees. The same binary started from an ARM64 parent earlier that day recorded Arm64 (`host-identity-evidence.ps51.json`). Only `Win32_OperatingSystem.OSArchitecture` (CIM) said `ARM 64-bit Processor` in both runs; the SysWOW64 x86 PowerShell on the same host reported `OSArchitecture=Arm64` with `PROCESSOR_ARCHITEW6432=ARM64`, so the WOW64 tell exists for x86 and not for x64 emulation. *Class:* a self-report of the host from inside an emulated process is a report of the emulation; "which architecture is this machine" needs a source the emulation layer does not repaint, and a launcher that is itself emulated cannot be trusted to record the host it will create the target on. *Sweep:* `architecture.py` (the only F1 decider, fixed here); `arm64-spike/host_identity_probe.ps1` reads the process view and labels nothing (its receipts were produced from an ARM64 parent and are correct; the probe is a spike, not a control); `tools/qualify-windows-runtime.py` and `tools/spikes/WindowsRuntime/Program.cs` read `RuntimeInformation` inside a native .NET process (the ring's SDK is ARM64; under HOST-ARCH-ASSERTED they record `arch=`), out of this node's scope and noted for the Ruling 238 (2) rerun. *Derive:* the canonical token comes from the CIM OS architecture string (`64-bit` on the old x64 PC per `docs/proof/win-setup/receipt.md`, `ARM 64-bit Processor` here); the process view (`OSArchitecture`, `ProcessArchitecture`, `PROCESSOR_ARCHITECTURE`) must then equal the native names for that token, or the launcher is refused as emulated with the receipt still written and no token. On the ARM64 laptop the packet therefore runs under the native `pwsh` (7.6.7, Arm64) only. *Control:* `architecture.detect` and `tests/test_f1_architecture.py::Detect_WindowsWslMismatch_Refuses` carry the measured emulated and WOW64 observation sets as refusing fixtures; `tests/f1_architecture.ps1` verifies the refusal on an emulated runtime and the native path on a native one, and prints which it saw; the ring runner `tools/run-f1-powershell-suites.ps1` (node C2) starts 5.1 from pwsh, measures each runtime's process architecture against CIM and fails `F1-PS-EMULATED` before any suite, so the ring itself proves the native rule on every join. Ring: offline-fast, both runtimes; red observed on 5.1 before the change (`host=amd64`), green after (the emulated-runtime refusal line).

**PWSH-CHILD-INHERITS-CORE-MODULE-PATH · 2026-10-19 · A Windows PowerShell 5.1 process started by a pwsh script inherits pwsh's PSModulePath and then cannot resolve its own cmdlets.** Signature: the new ring runner (`tools/run-f1-powershell-suites.ps1`, a pwsh `-File` script) started Windows PowerShell 5.1 for the F1 suites and two of them failed with `Get-FileHash : The term 'Get-FileHash' is not recognized`, while the same suites passed when 5.1 was started from bash. Measured: the child's `PSModulePath` began with pwsh's directories (`Documents\PowerShell\Modules`, `Program Files\PowerShell\Modules`, the pwsh app's `Modules`) and the Windows PowerShell directories came after; a 5.1 process resolving `Microsoft.PowerShell.Utility` finds the Core edition's module first and the cmdlet is absent. Started from `pwsh -Command`, the same child saw the Windows PowerShell default and had the cmdlet. *Class:* a runtime's module search path leaks into a child of another edition, so the child's command set depends on who started it, not on what is installed. *Sweep:* the F1 launcher is only ever one process (no 5.1 children); the arm64-spike probe started 5.1 from the PowerShell tool (a native parent, default path); no other tool starts Windows PowerShell from pwsh. *Derive:* a runner that starts another PowerShell edition gives the child that edition's own module path, and proves per run that the child resolves a cmdlet it depends on. *Control:* the runner sets `PSModulePath` to the Windows PowerShell default before any child (a pwsh child prepends its own directories at startup), probes each runtime for `Get-FileHash` and fails `F1-PS-MODULES` before any suite. Ring: fast (Windows only), the probe costs one child per runtime; red observed before the change (two suites), green after.

**VERIFIER-RUNS-INSIDE-A-COINCIDENT-ARTIFACT · 2026-10-19 · A verification step runs inside an environment that happens to exist on the authoring machine, so that environment becomes an unrecorded input and the check cannot run anywhere else.** Signature: the F1 packet verified the Ubuntu rootfs signature by running `verify-rootfs.sh` inside the protected distro `cfdw-openfoam2512`, because that distro existed on the old PC and carried `/usr/share/keyrings/ubuntu-cloudimage-keyring.gpg`; on the laptop, which has no such distro, the launcher would have refused before the first WSL effect (plan `docs/plans/f1-rescope-r237.md` section 4.1). The keyring was never a reviewed input: it was whatever the `ubuntu-keyring` package in that distro installed. *Class:* a check borrows a tool or a trust root from an artifact the authoring machine happened to hold (a distro, an installed package, a sibling checkout) instead of declaring it as an input; the dependency is invisible until the check runs on a machine without it, and the trust root is unreviewed. *Sweep:* the packet's other keyrings (OpenFOAM, NVIDIA) were already hash-bound inputs; the completed-L3 guard reads the same distro and is the thing the distro is actually for (it binds only when the distro is declared, Ruling 240 (1)); `gpgv` for the apt indices runs inside the throwaway target, which the packet itself creates from the verified rootfs. *Derive:* every trust root a check needs is a reviewed, hash-bound input; a tool a check needs is located and recorded by the run (path and version in the receipt) and an absence refuses with the path named. *Control:* node C4 (`Invoke-Preflight.ps1` `Invoke-RootfsSignature`, `Get-GpgvPath`, `Get-GpgvObservation`; the `ubuntu_cloudimage_keyring` contract input bound in `attempt.INPUT_HASHES`): `tests/f1_protected_none.ps1` on both runtimes (`Rootfs_UnapprovedSigner_RefusedOnWindows` runs the real `gpgv.exe` over a committed fixture signed by a throwaway key and proves an unlisted signer, a signature without a key in the keyring, a sums line that differs from the pin and tampered rootfs bytes refuse; `Rootfs_GpgvAbsent_RefusesWithPath`), `tests/test_f1_protected_none.py` (`Contract_CloudimageKeyringHashMismatch_Refuses`, `HostIdentity_RecordsGpgv`). Ring: offline-fast; red observed before the change (the functions did not exist), green after.

**MSYS-TOOL-READS-A-DRIVE-LETTER-AS-A-URL · 2026-10-19 · An MSYS program started by a native Windows parent gets no path conversion, and an option that accepts URLs reads `D:\...` as a URL with scheme `D`.** Signature: `gpgv.exe --keyring D:\...\fixture-keyring.gpg` started from pwsh 7.6.7 fails with `gpgv: invalid key resource URL` and `keyblock resource '(null)': General error`, while the signature and sums positional arguments in the same form are read fine; the same call with `--keyring /d/.../fixture-keyring.gpg` verifies (measured 2026-10-19, gpgv 2.4.9 from Git for Windows 2.55.0). From Git Bash the Windows form never reaches the program because the MSYS parent converts it. *Class:* a tool from a POSIX-emulation layer behaves differently under a native parent than under its own shell, and the difference appears only in arguments the tool parses (URLs, lists, options with colons), not in plain file arguments. *Sweep:* the packet's other child processes from the launcher are `py`, `wsl.exe` and `git` (native, Windows paths); `gpg.exe --show-keys <path>` takes a plain file argument and reads the Windows form (measured in the same suite). *Derive:* a launcher that starts an MSYS tool from a native parent converts every URL-parsed argument to the MSYS form from the raw, whitespace-free, absolute input, and proves the call with the real tool in the ring. *Control:* `Invoke-Preflight.ps1` `Convert-MsysPath` (raw-input check, then the `/<drive>/` prefix) used for `--keyring`; `tests/f1_protected_none.ps1` asserts the conversion, refuses whitespace and relative inputs, and runs the real `gpgv.exe` on both runtimes. Ring: offline-fast; red observed (the suite failed at the real gpgv with the Windows form), green after.

**F1-PRECONDITION-AFTER-MUTATION-A · 2026-10-13, carried to main 2026-10-19 (Ruling 235 (2), plan node C5) · A receipt records a threshold after the operation that raised it, so the proof that the precondition held before the mutation is lost.** Signature: the attempt-2 renewal supervisor renewed the leader lease and the first event it emitted carried the TTL after the renewal; the activation floor (TTL at least 200 s) was therefore proved on a value the renewal itself produced (the Fable owner's PR #39 condition C1). *Class:* an observation taken after a write is reported as if it had been the admission reading; the record is correct and proves nothing about the state the decision was made on. *Sweep:* the leader read, the CAS write, the emitted first event and the cleanup receipt; the keepalive samples (taken before the effect they bracket) and the host free-space samples (read before each stage) already record pre-effect values. *Derive:* emit the pre-write quantity from the same record admission used, keep the two lines in order (read, then write), and have the consumer check the floor on that field. *Control:* `leader_supervisor.renew` returns `expires_in_before` (`tests/test_f1_attempt2_renewal.py` `Renew_EmitsPreWriteTtlRatherThanRenewedTtl` distinguishes 200.125 s before from 900 s after, and the supervise test asserts the event carries it); `Invoke-Preflight.ps1` `Get-AttemptLeaderEvidence` requires the first renewal event's `expires_in_before` to pass `Assert-AttemptLeader` (`tests/f1_attempt2_evidence.ps1` `FirstRenewEvent_ExpiresInBefore199_Refused`: null, 199.999, a string, a boolean, NaN, infinity and a missing field refuse on both runtimes). Ring: offline-fast; red observed on main before the carry, green after.

**EMPTY-MEANS-ZERO-BYTES · 2026-10-19 (Ruling 235 (1), plan node C5) · A "must be empty" check reads a decoded string, so a file whose only bytes are an encoding preamble passes as empty.** Signature: the renewal stderr check in `Get-AttemptLeaderEvidence` was `(Read-LiveText ...).Trim()`; `Read-LiveText` decodes UTF-8 with BOM detection, so a file holding EF BB BF decoded to '' and the evidence verified with a non-empty stderr (red observed 2026-10-19 with the BOM-only fixture). The candidate's `.Length -ne 0` on the decoded string had the same hole. *Class:* emptiness, equality or size judged on a decoded or trimmed view of bytes; the view normalises away exactly the bytes a refusal should see. *Sweep (2026-10-19):* every evidence read in the packet (`Invoke-Preflight.ps1`, `Control.ps1`, `preflight.sh`, the Python modules, `recovery/`): the renewal stderr is the only must-be-empty read; the apt stderr files are recorded, never required empty; the guard and keepalive checks compare parsed fields, not emptiness. *Derive:* a must-be-empty file is judged by `FileInfo.Length` (or the raw bytes), never a decoded string; its accepted fixture is written with `WriteAllBytes` and zero bytes, never `WriteAllText('')` (a default encoding may emit a preamble under Windows PowerShell 5.1). *Control:* `([IO.FileInfo] ...).Length -ne 0` in `Get-AttemptLeaderEvidence`; `tests/f1_attempt2_evidence.ps1` `RenewStderr_BomOnly_Refused` (EF BB BF), `RenewStderr_WhitespaceOnly_Refused`, `RenewStderr_Empty_Accepted` (zero bytes via `WriteAllBytes`) on both runtimes. Ring: offline-fast; red observed (the BOM-only file was accepted), green after.

**F1-PREPARATION-EXECUTION-CONFLATION-A · 2026-10-13, carried to main 2026-10-19 (Ruling 235 (3), plan node C5) · A request to prepare a contract for a future execution worktree is routed through the live execution verifier, which demands that the future tree already exist.** Signature: the packet's `prepare` command was the validation-only dispatch of `verify` in proposed mode, so producing the attempt-2 pair for an uncreated worktree had no path that did not require the worktree, the clean execution branch and the live inputs at their execution paths. *Class:* one entry point serves both producing an artifact and admitting it, so the producer inherits admission preconditions that cannot hold before the artifact exists. *Sweep:* `contract.py verify`/`prepare` (the only producer of the pair), the attempt-1 contract (hand-written, the shape this class produced), the authorization projection (already a pure function of the document). *Derive:* an explicit offline producer reads a clean, exact author source commit, conserves packet, external and input bytes as the committed blobs, projects only the repository-reviewed inputs under the future tree, derives the target path from that tree, and emits a self-checked proposed pair exclusively; the live verifier is unchanged. *Control:* `contract.prepare` with `--source-commit` (re-based on the `/2` contract: architecture, protected state, host floors, seven inputs); `tests/test_f1_attempt2_prepare.py` (real Git in a scratch repository: `Prepare_EmitsPair_HashesMatchCommitted`, a declared protected projection, and refusals for a wrong architecture, protected state or floors, dirty or non-HEAD source, an existing output, traversal, a malformed epoch or ruling, and a planted source/blob mismatch, each with zero new outputs). Ring: offline-fast, 6.7 s measured on the laptop for the 19 renewal and preparation cases.

**LISTED-CHECK-IN-NO-RING · 2026-10-19 · A check the README lists as part of the packet's verification runs in no ring, so three code nodes joined main with a red it would have shown.** Signature: `authority_scan.py` (the Ruling 217 command boundary over the packet, with its own planted negatives) is listed under the packet README's "Packet-only checks" and runs inside the launcher at invocation, but neither `check-docs`, the join ring nor readiness ran it; plan node C3 added a self-test fixture with a quoted `"make"` literal, and C3, C4 and C5 all joined green. Plan node V (`tools/run-f1-verification.py`, the whole listed union) showed the red on its first run. *Class:* a control exists and is documented but is wired to no automatic run, so it measures nothing between the times someone remembers it; the README's list is a memoir until each line names its ring. *Sweep (2026-10-19):* the packet README's check list against `check-docs`, `run-tests.sh` and readiness: `authority_scan.py` was the only line in no ring (`packet_selftest.py`, the self-tests and `SelfTest.ps1` run in the ring; the unit suites and the PowerShell runner run in the ring; the three gates run in `check-docs`). *Derive:* every line of a check list names the ring that runs it, and a verification node runs the whole list from one runner whose receipt is the proof. *Control:* `authority_scan.py` is a `check-docs` sub-check (fast ring, ~0.2 s); `tools/run-f1-verification.py` runs the union at nodes V and R and refuses a suite count below the plan's floors (`--self-test` plants a smaller count and a red step); red observed (the quoted literal), green after the fixture was renamed.

**READ-ONCE-VERIFY-ONCE · 2026-10-19 · A launcher parses a document, hands the file to a verifier that reads it again, then hashes the file a third time, so the fields it acts on, the bytes verified and the hash later children check can be three different documents.** Signature: `Invoke-Preflight.ps1` parsed `invocation-contract.json` at admission and again before the precheck, `contract.py verify` read the file itself, and `$script:ContractSha` was computed from the file after verify returned; an editor save between any two reads gave a mixed state (node R, Security & Identity Architect F1, Verified by line read). *Class:* a trust decision spread over several reads of one mutable file; the window is the same-user domain, so it is a mistake class, but each read is a place where the decision silently changes its subject. *Sweep (2026-10-19):* the contract (three reads: fixed); the authorization file (`verify_authorization` reads it once and compares its bytes with the committed blob: one read); the packet files (hashed at precheck, re-read by the guest minutes later from the host mount: open, Security F5, next step); the receipts the launcher writes itself (one writer). *Derive:* read the bytes once, hash those bytes, parse those bytes, and pass the hash to every child that reads the file again so the child refuses other bytes. *Control:* the launcher's single `ReadAllBytes` with `$script:ContractSha` from it and `--expected-sha256` on `contract.py verify` (which hashes the bytes it parses, like `keyring` and `signer` already did); `tests/f1_attempt_controls.ps1` runs the admission span from that single read on both runtimes. Ring: offline-admission; the structural fact (one read) is Verified by the span anchor, which only matches the `ReadAllBytes` statement.

**STRUCTURAL-TEST-ON-RAW-TEXT · 2026-10-19 · A test that proves a structural property of a script (call order, a field in a receipt, a conditional) searches the raw source text, so a comment or a string that mentions the token satisfies it.** Signature: `tests/f1_architecture.ps1` found `Assert-HostIdentity` with `LastIndexOf` in the launcher text, and `tests/f1_protected_none.ps1` counted regex matches of `guard=$protectedRecord.guard` and `$Protected -cne 'none'`; a `# Assert-HostIdentity` comment would have passed the first, and deleting the pre-install call was undetected because an earlier call satisfied the search (node R, Test Architect F2, Verified). *Class:* a lexical proxy for a syntactic claim; the parser is already in hand (`[Parser]::ParseFile` returns the AST and the tokens) and the proxy is cheaper to write than to trust. *Sweep (2026-10-19):* the F1 PowerShell suites' structural checks: `f1_architecture.ps1` (fixed), `f1_protected_none.ps1` (fixed), `f1_attempt_controls.ps1` (the span is cut by statement extents from the AST: fine), `SelfTest.ps1` (`Extent.Text -match 'Read-LiveText'` on a function body: a comment could satisfy it; open, advisory). *Derive:* a structural claim about code is asserted on AST nodes (`CommandAst`, `HashtableAst` pairs, `BinaryExpressionAst`, `AssignmentStatementAst`, string constants) outside function bodies where the claim is about the body, with offsets for order; never on `Extent.Text` of the whole file. *Control:* the two suites now query the AST and assert the launcher's order host identity, rootfs signature, guard start, host identity again, target creation; a comment cannot satisfy them (a planted comment was not tested in the ring; the AST queries do not read comments by construction). Ring: offline-fast, both runtimes.

**HAND-COPIED-PROJECTION-OF-AN-AUTHORITY-LIST · 2026-10-20 (F1 attempt 2, Ruling 242) · A consumer restates the authority's key list by hand; the authority grows and the consumer crashes on its first live use, after every test passed.** Signature: `leader_supervisor.admit` projected five contract inputs into the namespace `contract.verify` reads, while node C4 had added a sixth (`ubuntu_cloudimage_keyring`) to `verify`'s own `paths`; the supervisor raised `AttributeError` before its first renewal, the launcher classified `F1-RENEW-START-FAILED` with stage `not-started`, no WSL effect, and attempt 2 of Ruling 225 was consumed (receipts `attempt-2/final`, main `b1147fb1`). The tests hid it twice: `test_Supervisor_FullAdmissionCalledBeforeAnyMutation` mocked `verify` with the consumer's own five-name document, and `test_Supervisor_ActualAdmissionRefusesWrongWorktreeAndBranch` reached a refusal upstream of the stale line and stopped there. *Class:* two definitions of one list in code (DM "derive, don't store" applies to key sets as much as to measures); a boundary mocked with the consumer's copy of the contract proves nothing about the contract; a "real" test that refuses upstream never reaches the line under test. *Sweep (2026-10-20):* every reader of the input set: `contract.prepare` iterates `INPUT_KEYS`; `packet_selftest` builds its inputs from `contract.INPUT_KEYS`; `Invoke-Preflight.ps1` passes the seven by parameter (its own `verify` printed `INVOCATION-CONTRACT-PASS` in the same run); the renewal suite's five-name document was the only other copy (replaced). *Derive:* a consumer of a key list imports the list; a test of a projection asserts coverage against the authority's list, never against a copy; a live rehearsal of a subprocess boundary is the only proof that two modules agree on an argument set. *Control:* `contract.ARGUMENT_INPUTS` (every input `verify` reads from its arguments) is the one list `verify` and `admit` both read; `tests/test_f1_attempt2_renewal.py` `test_Supervisor_AdmissionProjectsEveryInputContractVerifyReads` asserts the admitted namespace covers it (red on the hand copy: `['ubuntu_cloudimage_keyring'] != []`; green after). Ring: `run-tests.sh` (0.1 s).

**REFUSAL-NAMES-THE-CLASS-NOT-THE-ACTOR · 2026-10-20 (F1 attempt 2) · A refusal reports only its class, so the receipt cannot say what was found and the diagnosis is a reconstruction.** Signature: the attempt-2 cleanup receipt carries `final identity: F1-EXCLUSIVITY-REFUSED: additional or changed WSL actor` and nothing else; which process the scan matched had to be inferred afterwards by re-running the scan's filter by hand. *Class:* a measurement path that degrades to a class name instead of the observed value (IO: every refusal is a measurement; it names what it measured). *Sweep (2026-10-20):* the other refusals in `Assert-AttemptExclusivity` name a fixed identity (`exact protected keepalive identity unavailable`, `unknown protected key`), so the class is the value there; the per-row refusal was the only one over an open set. *Derive:* a refusal over an enumerated set names the element it refused (name and pid; never a command line, which may carry a user path). *Control:* the message now ends `: <name> pid <pid>`; `tests/f1_attempt2_controls.ps1` asserts the exact message for a planted foreign actor (red on the old message; green after). Ring: the F1 PowerShell runner on both runtimes.

**NAME-MATCH-COUNTS-A-FOREIGN-TOOL-AS-AN-ACTOR · 2026-10-20 (F1 attempt 2) · An exclusivity scan classifies a process by its image name, and a different program with the same name on the new machine is refused as the thing the rule guards against.** Signature: `Assert-AttemptExclusivity` counts any `bash.exe` as a WSL actor (on the old PC `bash.exe` was WSL's legacy launcher under `System32`); on the laptop the agent harness (the Claude Code Bash tool) keeps three Git-for-Windows `bash.exe` (MSYS) alive, and the final identity refused on them (Verified: the scan's filter re-run against `Win32_Process` lists exactly those three, created 2026-10-19 06:19:30; Inferred: that they are what the refusal saw, since it named no actor; see REFUSAL-NAMES-THE-CLASS-NOT-THE-ACTOR). Had the supervisor started, the activation identity would have refused on the same processes. *Class:* an identity rule written against one machine's process population, keyed on a name that is not unique to the guarded program. *Sweep (2026-10-20):* the scan's other name tokens (`wsl`, `ubuntu*`, `debian`, `kali`) are WSL launchers only; the command-line clause matches an invocation of `wsl`, which is the intent; `bash` is the only ambiguous token. *Derive:* a process identity rule keys on the executable's path (compared canonical, since WMI reports it as launched with `..` segments) rather than on the image name alone; a harness that keeps shells alive is part of the host population the rule must name. The scan reads WMI text under the launcher's own principal: it is a hygiene control over the operator's own process population, not a boundary against a hostile peer (a same-principal process can rename a launcher or invoke WSL through a script whose command line never names `wsl`, and is caught only while its `wsl.exe` child is alive at a sample instant); on the laptop the System32 launcher is absent, so the rule's live effect is that Git's bash is excluded and a null or unknown path is refused. *Control (Ruling 243 (1), DR-5 as (a)):* `Assert-AttemptExclusivity` counts a `bash.exe` as a WSL actor only when its `ExecutablePath` is `%SystemRoot%\System32\bash.exe`; an unknown or empty path stays an actor (fail closed); a command line that invokes `wsl` stays an actor whatever the image. `tests/f1_attempt2_controls.ps1` plants Git's bash (passes under both protected states), the System32 bash in two casings, with `..` and `.` segments and with the `\\?\` prefix, a bash without the property, an empty path and a Git bash invoking wsl (each refuses), and a Git bash reported with a `..` segment (passes); red before the change (Git's bash refused), green after, on both runtimes. Reviewed in Adversary mode by the Security & Identity Architect at node A (ACCEPT WITH CONDITIONS: the canonical compare and the fixture's path, both applied; the boundary wording above).

**TIMESTAMP-IDENTITY-ACROSS-PRECISIONS · 2026-10-20 (F1 attempt 3, Ruling 244) · A process identity equates a timestamp from two sources of different precision, so the equality fails on most real processes and passes on every synthetic fixture.** Signature: `Invoke-Preflight.ps1` `Register-AttemptLauncher` compares the CIM row's `CreationDate` (WMI `CIM_DATETIME`, microsecond precision) with `[Diagnostics.Process]::StartTime` (the kernel FILETIME, 100-nanosecond ticks) as `'o'` strings; a probe on this laptop for one process: `StartTime 16:47:29.7226638` against CIM `16:47:29.7226630`, 8 ticks apart, unequal. The first `wsl --list` child of attempt 3 passed (its ticks happened to end in zero, `owned-windows-launchers.json`), the second refused `F1-OWN-LAUNCHER-IDENTITY` before the target was created (stage `not-started`), and every later own child (`Wait-TargetSettled` in the cleanup) refused the same way, so the cleanup could not prove its own stop. The suites never saw it: every fixture sets both sides to one literal. This path had never run live: attempt 1 was gated off it (`-eq 2`) and attempt 2 stopped before its first child. *Class:* an identity rule that equates two measurements of one quantity taken at different precisions; the fixture that proves it is built from one value and cannot fail. *Sweep (2026-10-20):* the launcher's other `StartTime` uses are the owner's own FILETIME ticks passed to the supervisor and compared with the same FILETIME (`--owner-created-ticks`, lines 310 and 328: one source, consistent); the exclusivity scan compares CIM with CIM (consistent); `Register-AttemptLauncher` is the only cross-source equality. *Derive:* a process identity is taken from one source (the CIM row for the child's pid, with the `Process` object proving only liveness), or the finer measurement is truncated to the coarser precision before the compare; a fixture for an equality across sources carries the real precision difference. *Control (Ruling 245 (3)):* `Control.ps1 Test-OwnLauncherCreation` truncates both timestamps to whole microseconds before the compare (a real microsecond difference still refuses; an offset-less timestamp throws) and `Register-AttemptLauncher` uses it; `tests/f1_attempt2_controls.ps1` plants 8 and 9 ticks (pass), 10 ticks and one second (refuse) on both runtimes, red before the change; `tools/run-f1-dry-rehearsal.ps1` registers real child processes (0/5 and 1/5 passed at the attempt-3 source; 5/5 after) and runs in the F1 verification runner and before every attempt (`docs/proof/win-gpu-f1-preflight/rehearsal/README.md`).

**RAW-CAPTURE-BLOB-MISMATCH recurrence 4 (2026-10-20, F1 attempt 3):** the attempt-3 run root `docs/proof/win-gpu-f1-preflight/attempt-3/` had no `-text` rule in `.gitattributes` (attempt-1 and attempt-2 are listed by name), so the launcher's checkpoint commit `0e24418f` normalized `host-identity.stdout.txt` and `leader-activation.stdout.txt` from CRLF to LF, `manifest.py verify` refused (`commit blob differs from evidence`), and the final commit was withheld (`MAC-DECISION-REQUIRED: checkpoint unproved`). The recurrence-3 control (`tools/check-capture-text-attr.py`) checks tracked manifests on main, which is after the launcher binds; it would have failed the join, not the run. *Derive:* a capture folder that a packet will freeze is proven byte-exact **before** the first WSL effect, in the run's own precheck, by `git check-attr text -- <run_root>/checkpoint/x <run_root>/final/x` (both `unset`), so a new run root cannot reach a live attempt without its rule; and the rule is written per run root by the same step that creates the folder (`contract.py prepare`), never by hand. *Applied now:* the attempt-3 rules are in `.gitattributes` and the captured bytes are re-committed as the launcher wrote them (`1d2b9695`; `manifest.py verify` GIT-BINDING-PASS on that commit). *Control (Ruling 245 (3)):* `Control.ps1 Assert-CaptureAttributes` (`git check-attr text` on the run root's checkpoint, final and live probes, each `unset`), called by the launcher after the contract precheck and before its first evidence write; `contract.py prepare` writes the run root's three `-text` lines once (`capture_attributes_added=<n>`); `tests/f1_attempt2_controls.ps1` (a temporary repository with and without the rules; the call precedes `Write-HostObservations` on the AST) and `tests/test_f1_attempt2_prepare.py` (lines written, `check-attr` unset, idempotent), red before the change; the dry rehearsal's `attributes` and `bind` steps reproduce attempt 3's exact refusal for a run root without its rules (attempt-4 at this node) and pass for one with them; `check-capture-text-attr.py` stays the main-side floor.

**CASE-INSENSITIVE-VARIABLE-SHADOWS-A-PARAMETER · 2026-10-20 (the dry rehearsal harness; first seen at node C4 as `$Protected`) · A PowerShell local whose name differs from a parameter only by case replaces the parameter, and the output lands somewhere named after the local's type.** Signature: `tools/run-f1-dry-rehearsal.ps1` built its receipt in `$receipt` and wrote it to `$Receipt` (the `-Receipt` parameter): PowerShell variable names are case-insensitive, so the file was written to a path named `System.Collections.Specialized.OrderedDictionary` in the current directory, and the intended receipt was absent; node C4 had met the same shape with `$Protected` against a local `$protected` row list. *Class:* a case-only distinction between a parameter and a local in a case-insensitive language. *Sweep (2026-10-20):* the packet's PowerShell (`Control.ps1`, `Invoke-Preflight.ps1`) and the F1 tools for a local that equals a parameter name ignoring case: none besides the two fixed. *Derive:* a local never reuses a parameter's name in any casing; a receipt path is checked to exist after the write. *Control:* the harness names its dictionary `$document` with a comment at the line; the rehearsal's receipt is read back by the verification runner (`summarize` prints its last line) so an absent receipt is a red step. A lint over `param(...)` names against locals is a candidate for the next pack revision (noted, not built). *Recurrence 2026-10-21 (the attempt-4 diagnosis, automatic-variable variant):* a scratch probe declared `[string[]]$Args` as its parameter; `$args` is PowerShell's automatic variable, the binding resolved to the empty automatic value, and `Start-Process wsl.exe -ArgumentList $Args` ran the stub with no arguments, which launched the default distro's shell (`Ubuntu-24.04` ran twice until stopped by hand; recorded in `docs/proof/win-gpu-f1-preflight/attempt-4/README.md` section 6). The lint candidate widens to the automatic variables (`$args`, `$input`, `$this`, `$_`, `$PSItem`, `$error`, `$host`, `$home`, `$matches`, `$null`, `$true`, `$false`) and stays a candidate.

**OWNED-PROCESS-TREE-REGISTERED-ONCE-WHILE-IT-GROWS · 2026-10-21 (F1 attempt 4) · An ownership register is filled once when a process starts, and a child that process spawns later is counted as a foreign actor by the next scan (and is missed by the owned stop).** Signature: `Register-AttemptLauncher` recorded the `wsl.exe --install` child and the children alive at that instant (the conhost rows); `C:\Windows\System32\wsl.exe` on this build is a stub that launches `C:\Program Files\WSL\wsl.exe` about 43 ms later with the same command-line text; five seconds into the import the runtime identity sample met that child as `additional or changed WSL actor: wsl.exe pid 8464` and attempt 4 was spent; the sub-second `--list --quiet` children never met a sample. The same snapshot feeds `Stop-OwnedOrContain`, so the stop of the forwarded child could not be proved either (`owned process not proved stopped`). *Class:* a membership test over a tree that grows, taken as a list at one instant and compared against a population at a later one; the shape recurs wherever "owned" is recorded at spawn rather than derived at scan (service trees, job objects, launcher stubs, elevation helpers). *Sweep (2026-10-21):* the keepalive identity (fixed pids under a protected distro) and the leader renewer (a Python child, not a WSL actor) are unaffected; `Assert-AttemptExclusivity` and `Stop-OwnedOrContain` are the two readers of the register, both affected; no other register of owned processes exists in the packet. *Derive:* ownership is a relation over the process tree at scan time (a parent chain that reaches an owned root, created after that root), never a list captured once; a refusal over an open set keeps the refused element's full row and the population it was refused against, with the user-profile prefix redacted, because a receipt that names only a pid of a dead process cannot be diagnosed. *Control:* proposed as DR-6 (cycle 1 of the Ruling 245 repair loop), not applied: `Assert-AttemptExclusivity` admits a WSL actor whose parent chain reaches an owned pid with a creation time after that parent's and appends it to the register; `Stop-OwnedOrContain` stops the tree children-first; the refusal writes `exclusivity-refusal.json` (row and population) beside the receipt; the dry rehearsal gains a step that runs the real System32 stub with `--list --quiet`, observes the forwarded child and asserts admission; `tests/f1_attempt2_controls.ps1` plants a child of an owned pid (admitted), a child of a foreign pid with the owned command text (refused) and a child created before its parent (refused), red-first on both runtimes. Ring: the F1 PowerShell runner.

**TEST-NAME-DUPLICATE · 2026-10-21 (the dotnet test conversion) · Two checks register under one name, so a harness that counts lines reports both and a runner that lists tests by name shows one, and either could mask the other's result.** Signature: the Desktop harness printed `PASS Properties_TipCloses_TipChordIsText` twice, once from `ControllerShellTests` (the projection) and once from `ShellWindowTests` (the rendered window); the old runner counted 779 PASS lines, the xunit wrapper (`tests/HarnessTests.cs`) listed 778 tests, and the one-line difference was the only trace. *Class:* an identity for a test taken from a free string that nothing checks for uniqueness. *Sweep (2026-10-21):* every PASS line of the four harnesses, names compared across files: this was the only duplicate. *Derive:* a check name is unique across its harness, and the control is in the reader that depends on uniqueness. *Control:* `HarnessTests.Harness_ExitsZero_AfterPrintingChecks` fails on any name printed more than once (red on the old pair, green after the rendered check became `Properties_TipCloses_TipChordIsText_Rendered`). Ring: every `dotnet test` run, so the fast ring and CI.

**HARNESS-CRASH-AS-VERDICT · 2026-10-22 (track D1) · A harness prints a child process that died natively in the same words as a failing check, so a heap corruption reads as a test verdict and gets triaged as one.** Signature: the join of 2026-10-22 printed `FAIL --properties-view --part=2/2 exited -1073740940` with no check output, then the PARTITION check failed; the code is 0xC0000374 (STATUS_HEAP_CORRUPTION), and the same part passed 3 of 3 standalone and in 6 harness and 5 full-suite runs of track D1 (docs/proof/pvh/README.md). Control: `DesktopChecks.ExitLine` (WorkbenchTests.cs) now prints the hex NTSTATUS on Windows (any negative exit) or the signal on POSIX (129 to 255) followed by `native crash, not a check verdict`; the pure check `ExitLine_NativeTermination_NamedNotAVerdict` pins -1073740940, -1073741819, 134, 124 and 1, observed red on the old formatter and green on the new.


## 2026-10-22 round — the native crash under load (investigation desktop-native-crash)

**HARNESS-CRASH-AS-VERDICT · instance 2, 2026-10-22 (the investigation) · the same shape recurred fourteen times across the wave's joins and tracks after the first control landed, because the control only named the crash; it did not capture it.** Why the first control did not hold: `ExitLine` turned the exit into the words "native crash, not a check verdict", which stopped the mis-triage, but Windows reports STATUS_HEAP_CORRUPTION nowhere (no Application Error event, no WER LocalDumps dump, no runtime createdump: all three verified empty after a crash), so every rerun of the suspect alone was green and every reproduction that tried the child in isolation found nothing. The added control: the opt-in `CFD_TEST_CHILD_WRAPPER` hook in `SelfLaunch.StartInfo` (main at 48ea4297) runs each suite-mode child under a debugger wrapper (ProcDump with a filter on 0xC0000374), reads the child's real exit from the wrapper's `Process Exit` line, and the paired-load loop in `docs/proof/desktop-native-crash/` is the reproduction: two harness parents at once produced a dump on the first paired run where one runner alone crashed about once in eight. Observed failing on the un-fixed harness: loop D's dump of 2026-10-22 09:51.

**NATIVE-FAULT-REPORTED-NOWHERE · 2026-10-22 (investigation desktop-native-crash) · A native fault that the platform reports nowhere (no event, no dump, no exit reason beyond a status code), detected by a background mechanism at its own cadence, so it surfaces as an intermittent exit in unrelated test modes and is reproduced only under load.** Signature: a child exits with an NTSTATUS such as 0xC0000374 under load, never alone, in no fixed mode; the Application log and the WER dump folders stay empty; the fault's detector (here the segment heap's garbage-collection timer on a thread-pool thread) is not the writer. Why it survives: the harness trusts the platform to leave a trace, every reproduction isolates the suspect (which removes the load that triggers it), and a green rerun is read as "flaky". Controls, from the highest holding rung: (1) the capture wrapper above, kept in the harness as an opt-in hook; (2) the rule that a dump is read for its failure record and faulting module before any hypothesis is believed (`docs/proof/desktop-native-crash/` holds stdlib readers for the exception stream, the ARM64 frame chain, the heap failure record and symbol resolution through the system `dbghelp.dll` with PDBs fetched by RSDS key); (3) the first discriminating experiment removes a whole path (GPU against software rendering) and is verified by the children's loaded-module list, not by the switch that was flipped (Git for Windows ships its own `av_libGLESv2.dll` on every Git bash PATH, and the loader found it once the app-local copy was gone); (4) the join rule: a crashed or timed-out child at a join is rerun alone with nothing else running, two consecutive crashes in one mode or a crash after a check printed stops the join, and investigation loops are paused during joins. Observed failing on the un-fixed harness: 14 crashes in about 60 full runs with no dump and no event before the wrapper existed.

**WRAPPER-MASKS-CHILD-EXIT · 2026-10-22 (CR1 review) · A process wrapper that launches a child returns its own exit code, so a harness reading the wrapper's code reads 0 for a child that failed.** Signature: ProcDump `-x` returned 0 for a child that failed its selector (1 bare) and for an unhandled managed exception (70 bare); "18 modes green with the wrapper on" showed only that no FAIL line appeared. Why it survived: the wrapper's exit was taken for the child's. Control: with the wrapper set, the harness parses the wrapper's `Process Exit: PID n, Exit Code 0x...` line as the child's exit and fails the child by name when the line is missing, prints `CHILD-WRAPPER active` once so a wrapped log cannot pass for a verdict run; the pure checks `ChildWrapper_ReadsTheChildsExitFromProcDumpsLine` and `ChildWrapper_NoExitLine_FailsTheChildByName` were observed red with the parser stubbed, and the parsed-code-times-0 mutant red.

**NATIVE-TEMPORARY-FINALIZED-MID-CALL · 2026-10-22 (CR2, the root cause of the Desktop native crash) · A managed wrapper's native handle is passed to a long native call while nothing keeps the wrapper reachable, so a garbage collection during the call runs the wrapper's finalizer and frees the native data the call is still using.** Signature: an intermittent native fault under load in any mode (0xC0000005 on the raster path; on the GPU path the freed block is reused while Skia still stages from it and the heap's timer later reports 0xC0000374, with no managed frame at the fault), absent when run alone, present when the machine is loaded because load raises GC frequency and thread count. Instance: SkiaSharp 2.88.9 `SKCanvas.DrawVertices(mode, points, texs, colors, paint)` builds `var vert = SKVertices.CreateCopy(...)` and passes `vert.Handle` to `sk_canvas_draw_vertices`; `vert` is dead once the handle is read, so the finalizer could free it mid-draw. `MeshFrame.Draw` (SurfaceRenderer.cs) was the product's only call site. Control: hold the wrapper through the call (`using var vertices = SKVertices.CreateCopy(...)`, `canvas.DrawVertices(vertices, SKBlendMode.Modulate, fill)`, `GC.KeepAlive(vertices)`); the test is the GC-pressure probe (`CFD_VERTICES_GC_PROBE=1`, `--vertices-lifetime-probe`: arm `array` is today's helper and crashes in about 8 s with 0xC0000005, arm `held` completes 60 s under over 500,000 collections; mutant: the held pattern without `using` and `GC.KeepAlive` crashes again); the sweep of `src/` and `tests/` for other native temporaries found no other (docs/proof/desktop-native-crash/README.md, "CR2"). Rule: a native call that takes a wrapper made on the same line is a lifetime question; make the wrapper a variable with `using` and keep it reachable past the call.

**HARNESS-CRASH-AS-VERDICT · instance 3, 2026-10-22 (CR2) · the same harness line that named the native exit made the cause findable.** `ExitLine` printed `0xC0000005 ... native crash, not a check verdict` for the probe's `array` arm, and the paired loop's captured exits (0xC0000374 and 0xC0000005) pointed both at `sk_canvas_draw_vertices` from `MeshFrame.Draw`; without the named exit the crashes stayed read as check failures. The control did its job; the class stays open only for the capture gap recorded in instance 2.


## 2026-10-22 round — the dirty primary at a join (investigation join-dirty-primary)

**REGISTER-WRITE-UNCOMMITTED-BEFORE-JOIN · 2026-10-22 (the CR2 and the operator-decisions joins) · A tool that writes a register or a derived file into the primary checkout without committing (a ruling by `coord-decide.py rule`, a logged prompt by `prompt-log.py add`, an audit append), followed by a join that runs in the same checkout: git refuses the merge when the branch touches the same path, and when it does not, the join's step 7 `git add -A` sweeps the uncommitted write into the join commit under the join's name.** Signature: `conductor-join` step 1 prints "Your local changes to the following files would be overwritten by merge" naming `docs/audit/audit-log.jsonl` or `docs/audit/audit-data.js` or `docs/notes/rulings.md` and exits 1 with no conflict list; or a `chore(join)` commit carries a file the branch never changed. Why it survives: the join fences the leader epoch (step 0) but never looks at the tree; the register writers are told not to commit (the main session commits rulings after the gates), so the commit step lives only in the operator's sequencing; the union merge driver acts on committed content only and gives no protection here; nothing names the state before the merge. Instances: 2026-10-22 the CR2 join (Ruling 265 and a logged prompt uncommitted; `join-cr2.out`) and the operator-decisions join (a logged prompt uncommitted; `join-opdec.out`); both refused cleanly and were re-run after a commit. Controls, from the highest holding rung: (1) `conductor-join.py` step 0b, the dirty-primary fence: before the merge, any modified, staged or untracked path outside `.agents/log/` refuses with `[COORD-JOIN-DIRTY-PRIMARY]`, the path list with each path's state and whether the branch also changes it, and the remedy, exit 12, the change left in place; its self-test cases (d) a modified path, (f) an untracked file and (g) a staged change to a path the branch also changes were observed red with the fence call disabled ("did not stop at the dirty-primary fence (exit 0)") and green with it restored, and case (e) shows a session log alone still joins; (2) `coord-decide.py rule` and `prompt-log.py add` print a one-line note to stderr that the write is uncommitted and names the fence; (3) the standing rule for the main session: a ruling or a logged prompt written into the primary is committed before any join starts (and a write made inside the same turn as a join counts). Verified by a synthetic repository: an uncommitted write to a path the branch changes is sufficient for git's refusal (merge exit 2); committing or stashing it first lets the merge start (git also refuses for a staged change on any path and for an untracked file the branch adds); an unrelated modified path does not trigger git's refusal and is the sweep case instead.



## 2026-10-23 round — the catalog row that cannot be applied (investigation section-catalog-apply)

**STATE-IN-AUTOMATION-TREE-ONLY · 2026-10-23 (the catalog sheet, built 2026-10-04 in `0ebe5855`) · A component state is written to the accessibility properties and never to the rendered surface, so a sighted operator sees no state and the harness, which asserts the model, stays green.** Signature: `AutomationProperties.SetItemStatus(item, "disabled")` and `SetHelpText` in `CatalogDialog.Filter()` with no class, pseudo-class or Style beside them; the mockup styles the state (`docs/mockups/m12d-catalog.html:159`, `.opt.dis .on { color: var(--mute) }`) and the axaml has no matching Style; the row's tag prints the admission class (" · GEN"), so a pending GEN row reads like a choosable one. Instance: 16 of the sheet's 19 rows carry no coordinates and render with the same `IsEnabled`, `Opacity`, leaf-`TextBlock` Foreground and weight as the 3 that do (`docs/proof/section-catalog-apply/README.md`, `Probe_DisabledRow_RenderedState`, `Probe_EnterDuringFit_ChoosableRow` LEAF lines); the smoke test of 2026-10-23 "could select a foil but not apply it". Why it survives: the DLG tests assert `DisabledReason`, `HelpText` and behaviour (`CatalogDialog_PendingRowEnter_NothingChanges`, `_ArrowsReachDisabledRows_Quiet`), never a rendered property; the design's §11.4 component-state table gives the Replace button an `aria-disabled` column and the row none; the E7 surface list names "dialog" as one surface, not the row's state. *Derive:* a state that reaches the automation tree reaches the rendered surface in the same change, and the test for the state reads the leaf control's resolved property after layout. *Control (built, wave 3 SC1):* `CatalogDialog_NonChoosableRow_RenderedDistinct` (Phase 1, observed red on identical leaf brushes, then green) and the sweep `AutomationState_HasRenderedState` (Phase 4, `e1bf12de`: any item with `ItemStatus` `disabled`/`invalid` without the matching style class fails by control name; observed red with the Phase 1 class removed, green with it). Scope limit: the sweep reads the opening state of every Modal sheet (not post-interaction states such as an error shown after Save, and not popovers). The post-interaction case it named, `SaveSectionDialog.ShowError` setting `ItemStatus` `invalid` on `NameBox` with no class (and never clearing it), is closed in wave 4: `SaveDialog_Error_RenderedThenClearedOnRetry` reads the class, the DR-CELL-3 ring and box brushes focused and unfocused, and the cleared state on retry (observed red on the missing class; a mutant without the unfocused rule fails it).

**DISPLAY-QUANTITY-COMPOSED-PER-SURFACE · 2026-10-23 · One derived display value is composed independently on each surface from the raw field, and one composer drops a flag the others carry; the DM rule (one definition of a quantity) was applied to the stored field and not to the derived text.** Signature: `Provenance.ChipText` in three readers (chip, station card Source row, Save dialog) and `PropertiesView.SourceName` alone in two (`BrowserPane.StationSourceText`, `BrowserPane.axaml.cs:109`; the Properties section-group title, `PropertiesView.cs:1325`), plus two designation lookups of one id (`WorkbenchController.ChipSourceName`, `PropertiesView.SourceName`). Instance: after Replace with NACA 0012 and one Move the bytes read `gen:naca-0012 modified`, the chip "Modified from NACA 0012", the Browser row "section-a · NACA 0012" (`Probe_SourceSurfaces_AfterEdit`). Why it survives: `BrowserRow_AfterReplace_NameThenSource` pins the post-Replace text and never applies a step; `SourceChip_AfterReplaceAndEdit_TextNotColour` covers the chip only; the m12d §14.1 trace lists the Browser row and station card under "after Replace" and has no "after edit" row. *Derive:* a derived display text has one composer (in Core, beside the field's one writer) and a consistency test that reads every surface for one set of bytes. *Control (proposed, Phase 3; not yet built):* `BrowserRow_AfterEdit_NotTheOriginal`, `Properties_SectionTitle_AfterEdit_NotTheOriginal` and `SourceText_AllSurfacesAgree`, red today by the probe line.

**LOADING-STATE-WITH-SILENT-BRANCHES · 2026-10-23 · A loading state whose exits and inputs are not all mapped to a user-facing outcome: a fault branch records telemetry and sets no reason, a state change during the load sets no reason, and an action taken during the state returns silently instead of being queued or refused.** Signature: `FinishPreview`'s drop branch `PreviewFault = fault as ContractError ?? …` (`WorkbenchController.cs` ≈2335) after `session.RecordPreviewFault("INTERNAL-ERROR")`, so a non-contract exception leaves `CurrentPreview`, `RefusedPreview` and `PreviewFault` null and `CatalogDialog.OnPreviewChanged` changes nothing; `ApplyAsync`'s guard `controller.CurrentPreview is null → return`, reached by Enter from both key handlers. Instances: `Probe_PreviewInternalFault_DialogState` (detail "Fitting…", Replace off, no status) and `Probe_EnterDuringFit_ChoosableRow` (Enter during the fit: cursor 0, nothing queued; a second Enter applies). Why it survives: the FM table (m12d §9) enumerates `CAT-*` refusals and FM-2 "a disabled row reaches Replace", never a fault inside the fit or an input during it; §11.4's loading column reads "Fitting… while a preview computes" with no exit rule; no test throws inside the fit or presses Enter inside it; the sheet writes no telemetry on select or on a dropped apply, so the smoke test left no trace. *Derive:* every exit of a loading state and every input during it maps to a reason, a queued intent, or a refusal, and the finisher's test throws inside the compute. *Control (built, wave 3 SC1 Phase 2 and repair 1):* `Controller_PreviewInternalFault_ReportsReason`, `Controller_PreviewDraftChanged_ReportsReason`, `CatalogDialog_PreviewFault_LeavesFitting`, `CatalogDialog_EnterDuringFit_AppliesOnLanding`, `Catalog_Select_RecordsOutcome` (Phase 2, each observed red then green), and `Controller_QueuedChoiceThenStep_ReportsStale` (repair 1: a section step that dropped a queued choice left the fit in flight dropped silently, the sheet on "Fitting…"; observed red, then green).

## 2026-10-26 round

**TOOL-FRESH-HOME-PERSISTS-USER-ENV · 2026-10-26 · A tool isolates dotnet with a fresh CLI home, but first use persists that temporary home global-tools directory in the User PATH.** Signature: disposable `cfd-*-recount-*` tools directories accumulate in `HKCU\Environment\Path`; `DOTNET_SKIP_FIRST_TIME_EXPERIENCE` does not prevent the mutation. Instance: the JF measured architecture recount grew the User PATH from 19 entries / 1,353 characters to 20 / 1,447, adding `%TEMP%\cfd-architecture-recount-br6ajdru\dotnet-home\.dotnet\tools`; an earlier invocation with `--help` also ran the recount (it has no help parser), adding `cfd-architecture-recount-schlmlkt\dotnet-home\.dotnet\tools`. JF edited no registry value. With `DOTNET_ADD_GLOBAL_TOOLS_TO_PATH="false"`, the same recount passed 30 oracle checks and nine mismatch refusals while the User PATH stayed exactly 20 entries / 1,447 characters (Verified). Control: `tests/test_dotnet_cli_home_env.py` parses every nonrecursive `tools/*.py` environment mapping and requires that opt-out on each mapping setting `DOTNET_CLI_HOME`; `python -m unittest tests/test_dotnet_cli_home_env.py` was observed `FAILED (failures=5)` on the five original scripts and `OK` after their environment edits. `tools/run-tests.sh` discovers this stdlib unittest with the other `tests/test_*.py` controls. The operator owns cleanup of existing registry entries.

**JOIN-OUTPUT-OWNERSHIP-INFERRED-FROM-TIMING · 2026-10-26 (JF repair cycle 1) · A command-boundary snapshot attributes a shared-file change to the command even when another session wrote it.** Signature: the join stages a foreign audit append because its hash changed during a check or regeneration. Instance: the review regression printed `HEAD carries the foreign audit line` on the original R2 branch. Control: hash the audit log immediately after the dirty fence, accept only committed audit history from the merge, refuse a change before the own append or staging (exit 7), validate the appended entry identity, and require the committed audit diff to be exactly one added line. The conductor self-test observed foreign writes before step 5 and at step 6, plus a pre-commit hook changing the audit diff, red before green. Foreign writes to eligible derived paths during a join command remain a documented residual; joins require exclusive execution.

**TOOL-FRESH-HOME-PERSISTS-USER-ENV · instance 2, 2026-10-26 (JF repair cycle 1) · A static control that recognizes only some environment-write syntax silently skips other ways to set the same variable.** Signature: os.environ subscript writes, dictionary unpacking, inline env keyword dictionaries, and setdefault escaped the original AST walker; all four scratch fixtures failed before repair. Control: recognize those forms, bind flags to their mapping and function scope, reject unknown home occurrences and files mentioning the home without a proven mapping, and reject setdefault as proof that an inherited flag is false. The stdlib unittest now covers unsafe and explicitly paired forms plus unknown and mispaired settings; four tests pass. This repair ran no recount and edited no registry value.

**TEST-A recurrence · 2026-10-26 · An uninitialized dispatcher is not a thread-affinity oracle.** Avalonia's uninitialized dispatcher reported CheckAccess true for the worker probe, so the first green attempt stayed red despite Task.Run. Control: StoreCodes_ConflictExistenceProbe_OffDispatcher initializes the real platform dispatcher, proves the test starts on it, and observes the injected existence probe off it for both existing and missing files. The corrected test was observed red before the off-dispatcher fix and green after it.

**COPY-CAUSE-DUPLICATION · 2026-10-26 · One missing-file cause has two active copy definitions.** COPY-125 and COPY-644 diverged for the same Missing outcome. `Labels_MissingFile_OneActiveDefinition_Copy125` was red on two active rows and green after COPY-644 retirement and one shared StartView sentence.

**STORE-ADMISSION-SURFACE-DRIFT · 2026-10-26 · A reader or message substitutes a weaker predicate for the store's admission.** The Save-section dialog used OS identity; preference loads checked links but not Windows folder ownership. Controls observed red then green: `StoreCodes_SaveSection_UnadmittedHost_UsesSystemSentence` injects an unadmitted store on Windows, and `PrefStore_ForeignOwnedFolder_LoadIsSessionOnly_NoWrite` uses a real foreign-owned folder and checks all five load surfaces plus no store access or ACL change.

**OWNER-CHECK-PATH-REOPEN · 2026-10-26 · Ownership is checked on one path open and an ACL is changed through another.** The Core harness runtime test `PrefStore_OneHeldHandle_OwnerBeforeDacl` records native opens, successful owner acceptance and handle-based DACL calls. It requires exactly open → owner-accepted → dacl on one handle, then inspects the resulting private DACL. `docs/proof/st-store-codes/runtime-mutants.py` proves rejection of a second relative open, a path-based DACL call with a comment decoy, and owner acceptance after DACL mutation. The structural scan is retired.

**TEST-A recurrence · 2026-10-26 · Initializing a UI platform inside one check leaks its synchronization context to later synchronous waits.** The new Save-section check left Avalonia's context installed, and the later non-NTFS store check timed out in both the full suite and its standalone mode. The check now restores its entry context. The complete controller mode and Desktop project reruns are the control.

**GATE-VACUOUS-FILE-TYPE · 2026-10-26 · A gate passes a file type its detector has no rules for, so a clean run reads as a verdict.** `ui-craft-gate.py` ran Impeccable on any target and reported "no findings" for Avalonia `.axaml` (wave 3 SC1's craft-gate item; a planted magenta, 9 px, Comic Sans `.axaml` was clean). Measured on engine 0.1.16: a directory walk scans only `.html .htm .css .scss .sass .less .js .jsx .ts .tsx .vue .svelte .astro`; a named file of another type is read as text, so XAML in its own syntax never matches a rule. *Derive:* a gate states the input types its detector reads and refuses any other before it runs. *Control:* `SCANNED`, `WALK_SKIPS` and `check_targets` in `ui-craft-gate.py` (exit 2 for a file outside the set or a tree with none of it outside the folders the engine skips: node_modules, dist, build, __pycache__, dot-folders; a mixed tree names its skipped XAML/Razor files); `tests/test_ui_craft_gate.py` observed red (exit 0 on `.axaml`, `.xaml`, `.xhtml` and an XAML-only tree; exit 0 on a tree whose only CSS is in node_modules), then green; evidence `docs/proof/craft-gate-scanned-types`. Pack-script change: upstream with the conductor-join and recount changes.

## 2026-11-22 round — as-built Avalonia Desktop UI hardening (Waves 6 & 7)

**UI-CS-TOKEN · 2026-11-22 · Controlled · XAML token linting passes while C# code-behind bypasses theme tokens, hardcodes raw hexes or `< 11 px` text, or omits live theme repainting.** Signature: `xaml-token-lint.py` reported 0 findings on `.axaml` while C# code-behind looked up nonexistent resource keys (`"AccentBrush"`, `"WarnBrush"` in `SectionChartView.cs`, falling back to `2.91:1` `DarkGoldenrod`), hardcoded 5 `Color.Parse` hexes in `SectionProfileView.cs`, drew `10 px` text (`SectionTabView.cs`, `SectionChartView.cs`, `PerformanceCurveChart.cs`), used `"Inter"` / `Typeface.Default`, and skipped `ActualThemeVariantChanged` invalidation on custom canvases (`LoadingPlot`, `SectionChartView`, `SectionProfileView`, `PerformanceCurveChart`, `PlanformPreviewControl`). *Class → sweep → derive → prevent:* Sweep every `.cs` file in `src/CfdWorkbench.Desktop/` (excluding `bin/`/`obj/`). Derive: resource-key resolution, minimum font size (`≥ 11 px`, DR-DEN-3), raw `Color.Parse` prohibition, and live theme reactivity must be mechanically tested across C# code-behind as well as `.axaml`. *Control (live):* `tests/CfdWorkbench.Desktop.Tests/TokenDisciplineTests.cs` (`UiCsToken_StaticScan_AllDesktopCs_KeysResolve_FontAtLeast11_NoRawColorParse` + `UiCsToken_Mutants_BadKey_SmallFont_DrawTextSmall_ColorParse_Refused`, wired into `--ui-w7-analysis` / `DesktopChecks.Spawn` / `tools/run-tests.sh`; scans all 68 Desktop `.cs` files against all 274 keys in `Styles.axaml` and `App.axaml`; observed RED with 10 real findings before Wave 7C, 0 findings GREEN after, 5/5 mutants killed) paired with `UiP0_F17_LiveThemeSwitch_UpdatesDynamicBrushesAndCustomCanvases` (`--ui-p0`) and `UiW7Ana_Wave6CarryForward_SweepsAndSetupThemeReactivity_AndMinFontSize` (`--ui-w7-analysis`).

**UI-HOVER-INVERT · 2026-11-22 · Controlled · Global `:pointerover` / `:selected` style fills collide with explicit child `Foreground` classes, collapsing text contrast to 1.01:1–1.16:1 (cross-reference: `UI-INTERACTION-STATE-ORACLE`).** Signature: global `Button:pointerover`, `TabItem:pointerover`, and `ListBoxItem:selected`/`:pointerover` rules inverted backgrounds to solid `PrimaryBrush`/`InkBrush`, while explicit child classes (`TextBlock.caption` on `StartView` cards, `ListBoxItem.disabled TextBlock` in `CatalogDialog`, and `TextBlock.pts-cell` / `pts-cell.ro` / `Button.pts-point` inside `Border.pts-row.on` in `PointsPane`) kept `MutedBrush`/`InkBrush`, dropping contrast to `1.01:1` Light and `1.16:1` High Contrast. This is the child-class override sibling of `UI-INTERACTION-STATE-ORACLE` (resting-state matrices missing pointer/selection state collisions). *Sweep:* `Styles.axaml` global button/tab/list rules, `StartView`, `CatalogDialog`, and `PointsPane` across Light, Dark, and High Contrast. *Derive:* generic `:pointerover` uses soft `SurfaceSoftBrush` (reserving solid `PrimaryBrush` for `.primary` actions), and every selected/pressed container pairs its background with explicit child `OnSelectionBrush`/`OnPrimaryBrush` foreground overrides. *Control (live):* `UiP0_F04_F15_HoverAndSelectionContrast_StartViewCatalogAndLists`, `UiP0_F06_PointsPane_SelectedRow_HighContrastAndAllThemes` (`--ui-p0`), and `UiP0HardeningTests.RunThemeMatrixExtension()` (`THEME-EXT-ROW`, 36 rows × 3 variants in `--theme-matrix`) plus Wave 7C `ThemeMatrix_Wave7Extended_CompareFindAlphaAnalysisSweepsSetupAnd200PctModals` (51 `THEME-EXT-ROW`s × 3 variants).

**UI-ENV-ONLY-A11Y · 2026-11-22 · Controlled · OS accessibility preferences and assistive-technology contracts are wired only to harness env vars or in-process property checks, never to live OS platform settings or native OS UIA.** Signature: OS High Contrast and Reduced Motion were read only from `CFDW_REVIEW_*` environment variables, child modals omitted owner `RequestedThemeVariant` propagation, `ExportDialog` ran an animated indeterminate `ProgressBar`, and Desktop tests checked only in-process Avalonia `AutomationProperties` without verifying the real OS Windows `IUIAutomation` tree. *Sweep:* `App.axaml.cs`, `MainWindow.axaml.cs`, all modal dialogs (`ExportDialog`, `CatalogDialog`, `SaveSectionDialog`, `FindAlphaDialog`, `FolderRefusalDialog`, `SaveBlockedDialog`), and all 9 primary workbench surfaces on Windows. *Derive:* subscribe to real OS platform contrast/reduced-motion settings, propagate theme variants to every child dialog, suppress indeterminate animation under reduced motion, and verify the real OS `UIAutomationCore.dll` COM tree on Windows using a dedicated MTA background thread with `DispatcherFrame` pumping `WM_GETOBJECT` (preventing STA deadlock). *Control (live):* `UiP0_F13_OsAccessibility_ModalThemePropagation_StaticExportProgress_FindAlpha` (`--ui-p0`) and `tests/CfdWorkbench.Desktop.Tests/WindowsUiaTreeTests.cs` (`--uia-probe`, wired into `DesktopChecks.Spawn` & `ScaleModes`, verified across 9 live HWNDs on Windows; skips cleanly off Windows). Residual honestly kept `Flagged`: live NVDA speech and live macOS VoiceOver traces.

**UI-DETACHED-DUP · 2026-11-22 · Controlled · A retired XAML control stays alive in a hidden container while shell/controller callers still route preview updates and keyboard focus return to the dead instance.** Signature: a permanently invisible duplicate `SectionEditorView` (`x:Name="SectionEditor"`) remained in `ModelArea.axaml`'s `DetachedDocumentBodies` alongside dead `LegacyEditor` XAML while `ShellHost` routed `RefreshPreview()` and `returnFocus` for `ExportDialog`, `CatalogDialog`, and `SaveSectionDialog` to the hidden duplicate instead of the live `SectionModeEditor` — breaking live catalog preview and stranding keyboard focus on dialog close. *Sweep:* `ModelArea.axaml`, `SectionEditorView.axaml`, `ShellHost.cs`, and `SectionCanvas.cs`. *Derive:* delete superseded controls and legacy paths in the same commit as their replacement, and assert both their absence and live-instance preview/focus routing. *Control (live):* `UiP0_F08_F31_DeadDuplicateSectionEditorAndLegacyEditor_Deleted_PreviewAndFocusLive` (`tests/CfdWorkbench.Desktop.Tests/UiP0HardeningTests.cs`, `--ui-p0`, wired into `DesktopChecks.Spawn` / `tools/run-tests.sh`).

## 2026-11-26 round — live Windows 11 ARM64 WSL OpenFOAM qualification (`A5-RESUME`)

**WSL-CLEAN-ENV-M1 · 2026-11-26 · Controlled · Passing a POSIX-style clean environment directly to `wsl.exe` both crashes WSL RPC (missing `SystemRoot`) and fails to isolate Linux `$HOME`, leaving OpenFOAM `allowSystemOperations` as `Allowing`.** Signature: live Windows 11 ARM64 execution of `SolverLauncherPolicy.BuildArgv` + `BuildCleanEnvironment` against `cfdw-openfoam2512-arm64` failed with `Wsl/Service/RPC_S_SYSTEM_HANDLE_TYPE_MISMATCH` (`exit=-1`) when `SystemRoot` was stripped from `wsl.exe`'s environment, and even with `SystemRoot` + `WSLENV=HOME/p`, WSL restored `/etc/passwd`'s `HOME` (`/root`) so OpenFOAM never read `.home/.OpenFOAM/2512/controlDict` and printed `allowSystemOperations : Allowing user-supplied system call operations` (caught by M2). *Sweep:* every `wsl.exe` invocation and `BuildCleanEnvironment` call site across `SolverLauncherPolicy.cs`, `SolverLauncher.cs`, `LocalCfdRunSubstrate` (`ICfdRunSubstrate.cs`), and `WindowsSetupAdapters.RunWslImportStepAsync`. *Derive:* on Windows, keep `SystemRoot=C:\Windows` in the Windows-side allowlisted env for `wsl.exe` RPC while isolating the Linux-side environment strictly via argv-only `/usr/bin/env -i PATH=/usr/bin:/bin HOME=<wsl-mnt-home> USER=cfdw LOGNAME=cfdw LANG=C OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 /usr/bin/openfoam2512 <app> <args...>` (zero shell, zero `FOAM_CONTROLDICT`/`WM_*`). *Control (live):* `SolverSetup_Policy_ControlDictBannerArgvAndCleanEnv` (`tests/CfdWorkbench.Core.Tests/SolverSetupSelectorTests.cs`, covering `ToWslPath` + `/usr/bin/env -i` + `SystemRoot`) and `SolverLauncher_WindowsWsl_CleanEnvSystemRootAndLinuxHome_M1M6` (`tests/CfdWorkbench.Analysis.Tests/SolverLauncherSecurityTests.cs`, deterministic in CI + live `CFDW_LIVE_WSL_SMOKE=1` verified `LIVE_WSL_SMOKE_PASS build=_bd2b6720-20260127 banner=Disallowing courant=0.222158 duration_ms=15984` against `cfdw-openfoam2512-arm64`; `docs/proof/wsl-area5-build/openfoam-petsc4foam-qualification.json`).

## 2026-11-30 round — the Notebook brief refused for a field the model was never told about (investigation notebook-schema-refusal)

**LLM-CONTRACT-ENFORCED-NOT-SENT · 2026-11-30 · Controlled · A strict validator enforces a closed response shape, and the request to the model never states that shape, so the producer must guess the consumer's contract.** Signature: an `allowedRoot` set or `TryGetRequiredString(root, "<key>")` in an assistant validator, while the `SystemPrompt`/`UserPrompt` sent for that proposal kind contains none of those key names. Instance: the Notebook first step refused *"unknown field 'schema' is not allowed in requirement-decomp"*. The decomp payload names no root key, no provenance shape and no FoilReq 1.0 grammar, and it asks for "JSON matching the requested schema" while sending no schema (`docs/proof/notebook-schema-refusal`, E1/E2). Sweep: all 14 assistant request sites carry the class; none ruled out. Why it survives: every test feeds the validator canned responses written by the validator's author; prompt tests assert only absence (no secrets, paths, users), never presence of the contract; the spec deferred the canonical schema `cfdw-foilreq-1` to a design-slice that froze only the consumer side. Control (rung: make it impossible, landed 2026-11-30 on `fix/assistant-response-contract`): `AssistantResponseContracts` declares one contract per kind; the validators read their allowlists from it and `BuildOfflinePreview` renders it into every payload, with the validation context as quoted data. Automated: `AssistantContract_EveryKindPayloadCarriesItsContract`, `..._EveryPreviewSiteNamesItsValidationContext` (source scan: every `new AssistantPreviewRequest(` names `ValidationContext:`) and `..._OnlyBuildOfflinePreviewBuildsAWirePayload`, each observed red on the unfixed code and green after.

**EVAL-GATE-SCORES-OWN-FIXTURES · 2026-11-30 · Controlled · An eligibility gate certifies a model by scoring canned responses written beside the validator, never calls the model, and its receipt does not say so (related: GATE-VACUOUS-FILE-TYPE).** Signature: `rawResponse = evalCase.ExpectedRawResponse` feeding a receipt that `CheckModelEligibility` accepts, with the live path off by default. Instance: the Settings dialog's "Evaluate model" passes `liveWire: UseLiveWireEval`, which nothing sets, so any model is marked Evaluated and proposals are enabled without one live call. The CLI's offline receipt is accepted the same way. Control (rung: automated control, landed 2026-11-30): the receipt records `AssistantEvalMode` inside its hash and eligibility requires `Live`; a live run sends each case a correct model passes through the product's own payload builder. `AssistantEval_OfflineRunIsASelfTestThatNeverEnablesProposals` was observed red on the unfixed code and green after; the Core offline-receipt check was written after the change and has only been seen green. The operator approved the token cost; the Settings dialog shows the request count before a run. Second instance, same day, found by the first live run (`docs/proof/assistant-live-eval`): the eval-02 scorer required a Defaulted tag that only its canned fixture carried, so a correct live reply failed. The scorer now checks labels against a per-case answer key; `AssistantEval_LabelScorerJudgesLabelsNotTheFixtureShape` pins the live reply and was observed red then green. Why the first control missed it: the class was framed as "the gate never calls the model", but its root is "the oracle was written from the fixture". Sweep: the other live-scored items (01, 06, 07, 10, 11) score via the validator, plus outcome checks that a correct reply meets; a live run met all of them on claude-sonnet-5-5 except c06, which met in 2 of 3 calls.

**TEST-REACHES-REAL-ENDPOINT-AFTER-DEFAULT-FLIP · 2026-11-30 · Open · A product default that turns on a network call (here: the Settings dialog's evaluation became live by default) makes an existing UI test send a real request, because the test drives the button and never pinned the mode.** Signature: a Desktop test calls a UI action that reaches `ByokLlmTransport` while the hub's endpoint is the default public host and the key is a test literal. Instance: `W12B_SettingsLayoutNoBlowout...` and `T_NB_08_SettingsDialog...` sent one live evaluation request each with a fake key to the default endpoint (a 401, no key exposed) during this implementation's first full run; fixed by pinning `UseLiveWireEval = false` and seeding a Live receipt. Why it survives: nothing in the test harness refuses a non-loopback endpoint, so the failure shows up only as a wrong assertion, never as "a test touched the network". Control (planned, rung: automated control): the Desktop and Analysis harnesses register a transport guard that throws on any non-loopback host; observe it red by reverting one of the two pins. Register-only until then.

## 2026-11-30 round — Area 4 Optimization loop & Avalonia multi-instance RadioButton ping-pong (Wave 14)

**UI-RADIO-GROUP-PINGPONG · 2026-11-30 · Controlled · A reusable Avalonia `UserControl` declares a hardcoded `RadioButton.GroupName` in XAML and calls `Refresh()` inside `IsCheckedChanged`, so constructing a second window in the same process unchecks the detached first instance via `RadioButtonGroupManager.Default` and triggers an infinite cross-instance re-entry loop.** Signature: `Desktop_Sweeps_LiveCancelFromStatusStripAndConsole` and other multi-window Desktop partitions hang inside `OptimizeWorkspaceView.!XamlIlPopulate` → `RadioButtonGroupManager.OnCheckedChanged` → `OptimizeWorkspaceView.Refresh()` → `AuthoringSession.Run` (`DOC-CLOSED`), confirmed by `dotnet-dump` (`clrstack -all`) on PID 26804. Sweep: every `.axaml` and `.cs` in `src/CfdWorkbench.Desktop/` declaring `RadioButton` or `GroupName` (`ExperimentSetupView.axaml`, `OptimizeWorkspaceView.axaml`, `ExportDialog.axaml`; only `OptimizeWorkspaceView` called `Refresh()` inside `IsCheckedChanged`). Derive: assign per-instance `GroupName` suffixes (`Guid.NewGuid().ToString("N")`) in the constructor before setting initial `IsChecked`, clear the controller reference in `OnDetachedFromVisualTree`, and guard `IsCheckedChanged` handlers with `IsVisible`. Control (live): `OptimizeWorkspaceView.axaml(.cs)` per-instance `GroupName`s + `OnDetachedFromVisualTree` + `!IsVisible` guard; full `CfdWorkbench.Desktop.Tests` (`1,016 passed, 0 failed`, including `--sweeps` `CancelFromStatusStrip` dropping from infinite hang to `1,998 ms` and `--optimize` `2/2` green).

**DSL-PATCH-UNIT-SCALE · 2026-11-30 · Controlled · A FoilDSL ordinate patcher writes SI meter values into a `units mm`/`cm` file with `ExactDecimal(value, 0)` instead of `definition.UnitScale`, silently shrinking patched rail coordinates by 1000× and collapsing every perturbed candidate.** Signature: `FoilSource.PatchControlValues` omitted `definition.UnitScale` on `leading`/`trailing`/`dihedral` channels; initial optimization tests passed only because `FoilSource.NewDefault()` uses `units m` (`UnitScale = 0`) and `T-OPT-05` checked `Evaluations.Count >= 1` (satisfied by baseline `x₀` alone). Sweep: all `ExactDecimal` callers in `src/CfdWorkbench.Core/FoilSource.cs` (`Print`, `PatchControlValues`, `Edit`). Derive: pass `int scale = channel is "leading" or "trailing" or "dihedral" ? definition.UnitScale : 0` to `ExactDecimal(value, scale)`, test patching directly against `example.foil` (`units mm`), and require `FeasibleCount >= 2` with a perturbed `SurfaceHash != baseHash`. Control (live): `FoilSource_PatchControlValues_UpdatesOrdinatesCleanly` (`T-OPT-04` on `example.foil` `units mm`), `OptimizationEngine_DeterministicSeededVlmAndAcav_ProducesParetoCandidates` (`T-OPT-05`), `Desktop_Optimize_QueueRunParetoParallelAndAcceptIntoCad` (`T-OPT-10`), and live mutant `M5_UnitScaleBypass` (`int scale = 0;`, KILLED exit=1).

## 2026-11-30 round — a rounded tip asked for and not built (investigation rounded-tip-not-applied)

**ACCEPTED-FIELD-NEVER-CONSUMED · 2026-11-30 · Open (control in P2/P4) · A producer is asked for a field and a validator accepts and stores it, but no downstream consumer reads it, so the request is a silent no-op.**
- **Signature:** a property on a validated proposal record whose only references are the validator, the record declaration and a hash or serializer. Equivalently, an `Opt("<field>")` in `AssistantResponseContract.cs` with no reader in the apply or materialize path.
- **Instance:** the Notebook asked the model for `tipLeRadiusMm`/`tipTeRadiusMm`, and `CandidateIntentValidator` accepted them into `DeltaHash`. `NotebookRecords.MaterializeCandidateDsl` never passed them to `RecipeSeeder.EmitFoilDsl`, so the generated DSL was byte-identical with or without radii.
- **Siblings verified:**
  - geometry-edit applies only the first operation, never applies RemoveStation/AssignProfile/LockChange, and puts AddStation on `trailing` (`WorkbenchController.cs:1537-1577`);
  - case-diff `changes[]` creates an empty draft (`RunWorkspaceView.axaml.cs:116-126`);
  - experiment optimize fields are never read, and `tier: "cfd"` is accepted then ignored (`ExperimentSetupView.axaml.cs:69-98`).
- **Why it survives:**
  - Tests assert that a field validates and that the proposal "applies". They never assert that the applied state differs because of the field.
  - The spec deferred the radius wiring as a follow-on, while the response contract asked for it anyway.
- **Control (rungs: automated control):**
  - (a) A perturbation test on `CandidateIntentDelta`: each non-provenance field, changed alone, must change the materialized DSL bytes, or sit on a display-only list with a reason. It must be observed failing on the radii before P1.
  - (b) A contract-wide inventory test: every response-contract field is classified (consumer, or display-only with a reason), and an unclassified field fails.
  - (c) Where the app cannot apply a field, refuse it at validation instead of accepting it. See also STATED-REQUEST-HAS-NO-FIELD (2026-12-30): the same request, lost one step earlier, where no field exists at all.

**PREREQ-MODE-HIDES-EDIT · 2026-11-30 · Open (control in P1) · The value a user wants to set is displayed as a read-only readout until a separate, differently named mode control is changed first, so the edit looks impossible.**
- **Signature:** a Properties row that is `Fact` in the default state and becomes `Input` only when another row has a particular value.
- **Instance:** the CAD Tip group showed "LE tip radius 2092.96 mm" read-only until "LE tip tangent" was switched to "Vertical (G1)"; spec B1 specified it that way.
- **Why it survives:** the Desktop tests call `controller.ApplyTipTangentAsync`/`ApplyTipRadiusAsync` directly, in the order the design intended. No test starts from a fresh wing and tries to type the radius through the pane.
- **Control (rung: automated control, landing with P1):** a Desktop test types a corner radius through the pane on a fresh wing, with no other row touched, and asserts the outline changed. Tip tests drive the pane controls, not the controller.

**RENDER-OVERWRITES-AUTHORED-HTML · 2026-11-30 · Controlled · The Markdown renderer writes `<name>.html` beside `<name>.md` unconditionally, so a note named like an existing hand-authored page (a mockup, another generator's view) silently replaces it.**
- **Signature:** `render-markdown.py <dir>/<x>.md` where `<dir>/<x>.html` exists and does not contain the renderer's `<div class="source">Rendered from` stamp.
- **Instance:** during the tip-corner design, `docs/mockups/tip-corner-fillet.md` (the mockup's note) was rendered and replaced the uncommitted interactive mockup `tip-corner-fillet.html`. It was restored from the session's own write, and the note was renamed `tip-corner-fillet-notes.md`.
- **Sweep:**
  - 20+ tracked `.html` siblings of `.md` files were not written by the renderer: every mockup in `docs/mockups/` and the coordination pages.
  - Rendering any of their notes would have destroyed them.
  - `docs/mockups/add-station.md` was confirmed refused after the fix.
- **Why it survives:**
  - V19 says "refresh the sibling HTML view" for every human-facing Markdown file.
  - Mockup notes are human-facing Markdown, and the renderer had no notion of "not mine".
- **Control (rung: automated control, landed 2026-11-30):**
  - The renderer refuses (exit 3, `RENDER-MARKDOWN.REFUSED`) to overwrite an HTML file without its stamp. `--force` overrides.
  - `tests/test_render_markdown_guard.py` was observed failing on the unfixed renderer (2 of 3) and passes after.
  - Pack-level script, so the same fix should go upstream via `/extendaibundle`.

**PERF-BUDGET-UNMEASURED · 2026-11-30 · Controlled · A spec states a performance budget for a new computation, and the computation lands with correctness tests only, so the first consumer discovers it is 100× over.**
- **Signature:** a spec or design row such as "rebuild < 2 ms per edge" or "≥ 60 fps while dragging", with no test or emitted measurement that reads the time of that call.
- **Instance:** the tip-corner kernel (`TipCornerMath`, stage 1) sized each blend with a bisection over arc length, and inverted each arc length with a second 60-step bisection over Gauss–Legendre integrals.
  - Spec A7 allows 2 ms per edge.
  - Track B measured 6–12 s per corner-state call and 192 ms per drag frame.
  - The kernel tests took ~230 s, which was itself a signal no one read.
- **Sweep:**
  - **Spec rounded-wing-tips A7 Performance row:** no measurement existed. Controlled now.
  - **Other specs' performance rows:** `ProofBudget` (Geometry) already has `ProofBudgetTests`. Other A7-style rows were not swept in this track and are a follow-up.
- **Why it survives:**
  - The Testing-Strategy union covers correctness, and the instrumentation standard (IO1) says a feature is not done until its behaviour is measurable.
  - But the kernel author wrote the budget into the spec and never into a check.
  - The nested search was costed by reasoning ("60 steps is cheap"), not measured. That is the inference the instrumentation standard forbids.
- **Control (rung: automated control, landed 2026-11-30):**
  - `TipCorner_Perf_BlendBuildAndSearchesMeasured` prints `MEASURE tip-corner ms: …` medians on every harness run.
  - It fails above ceilings about 5× the Debug measurement: 100 ms for two blends, 3 s for the searches. Both are far below the 6–12 s regression.
  - Observed failing on the pre-fix kernel (track B's worktree, Release): `two blends 94.45, max radius 5957.79, round tip 5731.56` ms, FAIL on the search ceilings. Passing after the fix (Release): 1.93, 33.29 and 63.35 ms. The 100 ms two-blend ceiling alone would catch the old kernel only in Debug (~10× slower), which is what CI runs.
- **Recurrence (2026-12-02, Ruling 284, feat/notebook-area-real):** the kernel was measured, but the solves that call it in a loop were not, and neither was the store check that runs those solves for every candidate.
  - **Cost before the fix:**
    - The Ruling 282 flat-edge solve ran the full chord-edit report on every step: `Geometry.Assess` (33 ms) and two departure checks (28 ms), against 18 ms for the patch itself.
    - The first area solve wrapped it in 12 proportional steps.
    - `TipCorner_08` went from 16 s to 188 s (Debug).
    - `NotebookRecords.CheckStore` rebuilds every certified candidate on each Notebook read, save and project open, so a rounded candidate cost about 350 ms per read on main and about 3 s with the first area solve.
  - **Fix:**
    - The flat-edge steps only patch; the report and assessment run once, on the settled patch.
    - The area solve uses secant steps (3–4 to machine precision, cap 6).
    - The store check memoises the rebuilt hash by the delta's content hash.
  - **Measured after the fix:**
    - Release: rounded candidate build 890 ms (sharp 55 ms); Tip chord typed on a rounded wing 128 ms (was about 350 ms).
    - Repeated store check: 0.01 ms.
  - **Why the control did not hold:** `TipCorner_Perf_*` timed the kernel calls, not their callers. Each caller multiplies the kernel cost by its own step count.
  - **Control:**
    - `TipCorner_Perf_NotebookCandidateBuildMeasured` prints `MEASURE notebook candidate ms: …` on every run.
    - It fails when a repeated store check rebuilds (observed failing with the memo lookup disabled: 2030 ms warm) and above ceilings of 10 s per rounded build and 1.5 s per typed tip chord (Debug).
  - **Open:** a first store check still costs one full rebuild per rounded candidate, about 0.9 s in Release.

**AUTHORED-READ-AS-REAL · 2026-12-02 · Controlled · A derived geometry exists, but a readout still reads the authored definition under a name the user takes as the real shape.**
- **Signature:** a readout, dimension or reference value computes from authored control data, such as rail points, knots or `Curves[...]`, while another layer derives the shape that is drawn, exported and analysed. Examples: the effective outline, a fitted loft, a trimmed surface.
- **Instance:** after tip corners (FoilDSL 4.3) and Track A, estimates, placement, exports and analysis read the rounded outline. These still read the authored rails:
  - `Planform.Probe`: the plan hover readout, the station and slice chords, and `#tip_chord` in point entry;
  - `ChordDimension`: the Wing "Tip chord" row and the plan tip dimension.
  - Effect: on a rounded wing the CAD "Tip chord" showed the sharp corner chord.
  - Typing a tip chord set the corner chord, so the flat edge came out about 12.5 mm short: 50 mm typed gave 37.46 mm on the spec A3 wing.
- **Sweep:**
  - **Fixed:** `Planform.Probe` and every caller; `ChordDimension` `tip-chord` and `#tip_chord`; the Wing row.
  - **Ruled out, already effective:** `WingEstimates.Chord`, `FoilSource.RootAndTipChords` and `AuthoringSession` Ruling 93 all read `Definition.Edge`.
  - **Root chord:** authored by design. Corners never change the root.
  - **Left open (decision):** the Notebook intent `taper` = tip ÷ root still seeds the corner chord.
- **Why it survives:** Track A's surface list named the compute readers (estimates, placement, exports, analysis). The Desktop readouts go through `Planform.Probe`, which sits beside `Planform.View`. It looked like part of the authored point model, not a reader of the shape. No test compared a readout with the derived geometry.
- **Control (rung: automated control, landed 2026-12-02):**
  - `TipCorner_11_ProbeReadsTheRoundedOutline` checks that the probe equals the effective chord at six η values, including inside a blend and at the tip.
  - `TipCorner_11_TipChordIsTheFlatEdgeCornerChordIsAuthored` covers the typed tip chord, `#tip_chord`, `corner-chord` and Round tip.
  - `T_TC_11` drives the same through the pane.
  - Each was observed failing on the unfixed code: the probe read 26.70 against 26.54 mm inside the blend and 0.12 against 0.1158 m at the tip; the typed tip chord gave a 37.46 mm flat edge.
- **Rule:** when a derived shape is introduced, list every reader of the authored data by grep, not by memory. For each reader, write down "authored by design" or "reads the derived shape". A readout that names a physical quantity reads the derived shape.

**SIZE-CHECK-RACES-ASYNC-CONTENT · 2026-12-02 · Controlled · A UI size check measures a window whose content grows when background work lands, without waiting for it, and the window has no height limit.**
- **Signature:** a window sizes itself to its content (`SizeToContent`, no `MaxHeight`). Its content changes when a background task finishes, such as a preview, a fit or a fetch. A layout check measures `Bounds` after a fixed number of dispatcher passes.
- **Instance:** `CatalogDialog` was 570 px while the NACA 0006 preview fit was pending and 722 px once it landed. The 722 px came from 131 px of wrapped detail text and the 32 px "Use source's t/c" row.
  - On a 700 px display, Replace and Cancel fall off screen.
  - `UiP0_F07` passed under a loaded harness, because the fit had not landed yet, and failed when run alone. On 2026-12-02 it blocked the tip-corner join, and it failed identically on main.
- **Sweep:**
  - **Fixed:** `CatalogDialog` (`DialogMaxHeight` and `DialogChrome.BoundedMaxHeight(Owner)`; the section list is the one flexing row, within 160..320).
  - **Already bounded:** `ExportDialog`, which is the convention reused here.
  - **Sibling, fixed 2026-12-02 on fix/dialogs-bounded:** `SaveSectionDialog` sized to content with wrapping text and no limit. A duplicate-name refusal quotes the name, so a long name grew the dialog to 982.0 px once the refusal landed. It now takes `DialogMaxHeight` and `DialogChrome.BoundedMaxHeight(Owner)` on open; the provenance, rights and error lines scroll as the one flexing row, and the buttons stay inside (620.0 px).
  - **Class sweep (reflection, 2026-12-02):** 10 `Window` subclasses in the Desktop assembly; 9 size their height to content. Only `SaveSectionDialog` lacked a bounded `MaxHeight`. `CatalogDialog`, `ExportDialog`, `FindAlphaDialog`, `FolderRefusalDialog`, `SaveBlockedDialog`, `AssistantSettingsDialog`, `AssistantConsentPreviewDialog` and `CadHandoffDialog` were already bounded. The 2 inline `new Window { ... }` dialogs (About, Unsaved changes) set `MaxHeight`. `MainWindow` is exempt: the user and the OS size it, not its content.
- **Why it survives:** the check's pass depended on thread timing, and the full harness's load hid the failure. Nothing required a dialog that sizes to content to declare a height limit.
- **Control (rung: automated control, landed 2026-12-02 on fix/catalog-dialog-height 97c610f8):**
  - `UiP0_F07` now waits for the preview to land (and fails if it never does), then checks the height limit and that Replace is inside the dialog.
  - Observed failing twice on the unfixed dialog (722.0 px) and passing three times after the fix (620.0 px).
- **Class control (rung: automated control, landed 2026-12-02 on fix/dialogs-bounded):**
  - `UiP0_F07_ContentSizedWindows_DeclareBoundedMaxHeight` finds every `Window` subclass by reflection, opens each one, and requires a finite `MaxHeight` no larger than `DialogMaxHeight` when it sizes its height to content. A new window type fails until it gets a factory row or an exemption with its reason. It also reads inline `new Window { ... }` initializers in the Desktop source. Observed failing on main (it named `SaveSectionDialog`, `MaxHeight` unset) and passing after the fix.
  - `UiP0_F07_SaveSectionDialog_LongRefusalKeepsButtonsInsideBound` waits for the refusal to land, then checks the 660 px bound and that Save and Cancel are inside the dialog. Observed failing at 982.0 px and passing at 620.0 px.
  - Limit: the source read sees only a flat `new Window { ... }` initializer; a window built another way, or bounded later in code, is outside it.
- **Class control broadened (rung: automated control, landed 2026-12-02 on fix/dialogs-guard-and-error-order):**
  - The source read now keys on every assignment that sizes a window to content (`SizeToContent =` anything but `Manual` or `Width`). It requires a `MaxHeight` assignment in the same `{ }` block, with comments and one-line literals blanked first. This covers an initializer, `new Window()` then property sets, a factory method, and a caller that sets a factory's result.
  - A planted fixture (`new Window()` then property sets; a caller sizing a factory's window) failed with both lines named, and passed once removed.
  - On the real source it reads 5 sites: About, Unsaved changes, `FindAlphaDialog`, `FolderRefusalDialog` and `SaveBlockedDialog`. All are bounded; it found no new window.
  - The limit above is narrowed to: `SetValue(SizeToContentProperty, ...)`, a XAML `<Window>` that is not a subclass, and a `MaxHeight` set only in another block (a later handler). The read checks that a `MaxHeight` is set, not its value.
- **Follow-on, error order (2026-12-02, fix/dialogs-guard-and-error-order):** inside the bounded `SaveSectionDialog`, the refusal was last in the scrolling row. At the DialogChrome floor (an owner 300 px tall gives 280 px), a wrapped duplicate refusal sat at 73..129 px against a 98 px viewport, so most of it needed a scroll. The error now leads the row and stays the assertive live region.
  - `UiP0_F07_SaveSectionDialog_ErrorLeadsScrollingRow_VisibleAtFloorHeight` was observed failing on the old order (73.0..129.0, viewport 98.0) and passing on the new one (0.0..56.0).

**TIME-LIMIT-CALIBRATED-ELSEWHERE · 2026-12-02 · Controlled · A test time limit is calibrated on one machine and build configuration, then applied to runs on another, so a correct suite fails as a timeout.**
- **Signature:** a hang detector (child-process limit, async wait) whose comment cites a measurement from another host or from Release, while the runs that trip it are Debug or on a slower host. The failures are `FAIL TIMEOUT` lines and `TimeoutException`s from suites that pass when run alone in the gate's configuration.
- **Instance:** the Desktop harness's 120 s child limit cited "2.4× the slowest child under load 24 (49.5 s)". The async waits are 20–30 s.
  - On the 20-core ARM64 laptop, quiet, 12 slots:
    - Release: 1026 pass / 0 fail. plan-canvas 2/2 took 100.3 s, a 17 % margin.
    - Debug: 6 suites timed out. Alone, section-editor took 85–88 s. Notebook took 154 s, and `T_NB_08` ran past its 30 s wait. Optimize ran past its 30 s wait at 32 s.
  - Agents ran the harness directly in Debug, so every full local run looked red, and a real failure (UiP0_F07) hid among the timeouts.
- **Why it survives:** the join gate builds Release (`tools/run-tests.sh`), so the gate stayed green. Only direct runs were affected. Nothing said which configuration a full run should use, and the limit's calibration was never re-measured on the new host.
- **Control (rung: always-loaded instruction + structural, landed 2026-12-02, Ruling 287):**
  - `AGENTS.md` says a full Desktop run is Release and Debug is for single checks.
  - plan-canvas and section-editor run as three parts each, ordered longest first by the measured times.
  - The limits stay hang detectors and are not raised.
- **Follow-up:** a harness line that names any suite above about 75 % of its limit would turn the shrinking margin into a visible signal before it becomes a timeout.
- **Landed 2026-12-03 (track B):** the Desktop harness prints `MARGIN <mode> <s> is <pct> % of the <limit> s child limit` at or above 75 %, read through the same `ChildLimitSeconds` as the kill (red first: no line at 90 % on the old code). A green gate printed no harness line at all, because `dotnet test` shows harness output only on a failure. `run-tests.sh` now keeps the full log in `.tmp-tests/Desktop-harness.log`, so MARGIN, SUITE-TIME and `STARTUP-SPLIT` reach a reader.
- **Sibling instance (load, not host): a latency limit calibrated with Desktop alone, applied under the gate's co-load.** The dispatcher check `Controller_PromoteSlice_PreviewOffUiThread_WindowStaysResponsive` (worst gap < 400 ms) failed two joins at 419 and 590 ms.
  - Measured on the 20-core ARM64 laptop, Release. A suite child uses about 1.7 cores, so the default 12 slots hold the machine at 97–99 % CPU with Desktop alone, where the worst gap still reached 384 ms.
  - All four projects in parallel, 3 runs: worst gaps 297, 1070 (FAIL) and 108 ms.
  - Desktop after Analysis and Cli, beside Core: gaps 46–122 ms, but the optimize check's 30 s wait reached 22.7–31.1 s (one FAIL). Adding a 10-slot cap did not fix it (19.9–25.5 s). That is the same class moved to another check.
  - **Control (structural):** `run-tests.sh` runs Desktop first beside Core on half the processors (`CFD_DESKTOP_SLOTS_BASELINE`), then Analysis and Cli. Core stays the critical path, so the wall does not grow. No limit was raised.
- **Instance (track I, 2026-12-03):** Ruling 291 set a wall-clock ceiling from solo runs (held p95 ≤ 31.8 ms), but the gate measured it inside the 10-slot parallel Desktop wave (43.30 ms, red). **Control (structural):** `--perf-ceilings` runs in a serial tail after every parallel child exits, alone among Desktop processes; `Spawn_CeilingCheckRunsAloneAfterEveryParallelSuite` was red on the old list and is green now. The ceiling was not raised.

## 2026-12-03 round — a CI failure that never names the failing test

**FAILURE-REPORT-PATTERN-BLIND · A failure printout filters the log with a pattern that the real output does not match, so a red run names nothing.**
- **Signature:** the run reports `N failed` and `FAILED: <project>`, but no test name or exception appears, while a local run of the same script prints them.
- **Instance (2026-12-03):** CI run 47177417543 (main 18c76f91), macOS. Core reported 2 failed, and the log showed only the last 30 lines of passes. `tools/run-tests.sh` matched `^(failed|error) ` against lines that begin with an ANSI colour code on CI. The counts already stripped those codes; the failure filter did not.
- **Why it survives:** locally `dotnet test` writes plain text to a file, so the filter matched. It was only wrong where its output is read remotely, and a green CI run never exercises it. The two readers of one log (counts and failure names) each normalised the text on their own.
- **Control (automated, landed 2026-12-03):** one `plain()` normaliser feeds both `count()` and `failures_of()`, which prints each failed line and 3 lines after it (the exception). `tests/test_run_tests_failure_printout.py` runs those functions, cut from the script, on a colour-coded CRLF fixture. Red: the old pattern printed nothing for the fixture (exit 1).
- **Sweep:** the other filters in `run-tests.sh` read `count()` (already plain) or the Python log (plain text); no sibling.

**HASHED-BYTES-PLATFORM-LIBM · Bytes that are hashed and compared across machines are computed with OS-provided transcendental maths, so the same input gives different bytes on Windows and macOS.** (Recorded 2026-12-03, operator: "just record it"; not fixed.)
- **Signature:** an exact-hash or golden-bytes check passes on one OS and fails on the other; the text differs only in the last digits of a few doubles.
- **Instance:** `TipCorner_Golden_NotebookRebuildBytesUnchanged` fails on macos-latest from the sharp case on (CI runs 47177417543, 47208560316). A line diff of the rebuilt FoilDSL shows only the `dihedral` channel differs, 8 values, last bit. `RecipeSeeder.cs:438` takes `halfSpan * Math.Tan(anhedral)`; .NET passes `Math.Tan` to the platform C library, which is not correctly rounded and differs by OS.
- **Impact (Inferred, not reproduced):** `NotebookRecords.cs:464` requires `RebuiltSurfaceHash(delta) == SurfaceHash` (`DOC-INTEGRITY`). A project holding a certified Notebook candidate with non-zero anhedral, saved on one OS, would be refused on the other. The confirming test is that project opened on the other OS's CI runner.
- **Why it survives:** every check that compares hashes ran on one OS at a time. Each OS agreed with itself, and the Windows-captured goldens only met macOS when track A added them.
- **Control:** none yet. The golden check is the detector, and it keeps macOS CI red. Fix options for the decision: a platform-exact trig for hashed paths, or storing the certified bytes instead of rebuilding them. Sweep every hashed rebuild (`SurfaceHash`, the optimizer handoff, store checks) for `Math.Tan/Sin/Cos/Atan/Exp/Pow/Log`.

## 2026-12-03 round — the held drag that costs 200 ms a frame (investigation held-drag-frame-cost, FU-7)

**GESTURE-FRAME-BROADCAST-FANOUT · 2026-12-03 · Open (control in P6) · A per-frame gesture path publishes through the controller's broadcast `Notify`, every subscriber rebuilds its whole surface, and nothing bounds the work per frame. A frame then costs every pane's full rebind, times each `Notify` path it triggers, not what changed.**
- **Signature:** a pointer or key handler that ends in `Notify()` (directly, or through `FlushGestureFrame`) on every frame. Also either of these:
  - a value-object record over a list (`Selection.Points(IReadOnlyList<…>)`) compared with `Equals` after a rebuild;
  - a background completion that calls `Notify()` rather than a narrow event.

  In numbers: a gesture frame with more than 1 `Notify`, more than 1 pane refresh, or a `SelectionChanged` when the selection did not change.
- **Instance:** `T_TC_Perf_PlanHeldDragFrameMeasured`, held frame median 197–203 ms against spec A7's 16.7 ms (`docs/specs/rounded-wing-tips.md:257`). Per held frame:
  - 1 new draft generation (the hold point drifts, so the bytes always change);
  - 2 `Notify`, one from the gesture flush and one from `CompleteSurface`;
  - 2 `SelectionChanged`, because the plan-mode `Reconcile` returns a new list;
  - 4 pane refreshes;
  - 6 model-area refreshes (`ShowFoilOpen` inside every pane refresh).

  Removal experiments, held update median: republish −160 ms, surface −82, selection −40, `ShowFoilOpen` −38. Attribution is within 0.2 % (`docs/investigations/held-drag-frame-cost.md`).
- **Siblings:**
  - Confirmed by code: group drags, elevation lanes and keyboard nudge (the same `FlushGestureFrame`); every plan-mode `Notify` (the selection rebuild).
  - Inferred: a plan or elevation drag while the section mode is open (`UpdateGestureTarget` → `Notify` per move).
  - Ruled out: the tip-corner radius handle (canvas-local preview with an unchanged-value guard, the in-repo model), the section editor drag, and the camera.
- **Why it survives:**
  - The class was fixed twice, both times locally, in the section mode: the selection guard at `WorkbenchController.cs:5128-5130` ("release-freeze") and the section nudge (`:3180-3181`). No control covered the plan path.
  - Every Desktop check asserts what a frame shows, never how much work a frame did.
  - The only per-frame timers (`gesture.end`) cover the session and the estimates, so most of the frame had no timer. Track D measured about 100 ms with no timer.
  - A `simplify:` trigger on the frame outcome (`AuthoringSession.cs:984`) fired for a cause it does not own (6.6 ms of 200).
- **Control (planned, rung: automated control):** a structural fan-out test over every drag gesture in the sibling table. It counts, and does not time:
  - ≤ 1 `Notify` per frame;
  - ≤ 1 pane refresh per frame;
  - 0 `SelectionChanged` while the selection is unchanged;
  - ≤ 1 model-area refresh per frame;
  - 0 surface requests on a frame whose draft did not change.

  The counts it would assert were observed on the unfixed code: 2 / 4 / 2 / 6 / 1 per held frame. The test itself is not written yet, so it has not been seen failing. Register-only until P6 lands.
  P0 puts the same counts on `gesture.end`, so an operator sees the fan-out from telemetry.
- **Control (landed, track G, 2026-12-03, rung: automated control):** `Fanout_EveryGestureFrameFansOutOnce`
  (`tests/CfdWorkbench.Desktop.Tests/GestureFanoutTests.cs`, the `--rounded-tips` mode) drives the plan point, the plan
  group, an elevation lane (twist), the keyboard nudge and a drag in the section mode. Per frame after the first it
  asserts ≤ 1 `Notify`, ≤ 1 pane refresh, 0 `SelectionChanged` and ≤ 1 model-area refresh, and 0 / 0 / 0 / 0 for the
  section-mode move. It was seen failing on the section mode (1/1/0/1 against 0/0/0/0) before `UpdateGestureTarget`
  stopped notifying. The other four were already at 1/1/0/1 after P1–P4b, so their failing run was the steady held frame
  in `T_TC_Perf_PlanHeldDragFrameMeasured`, which now reads 0 / 0 / 0 / 0 / 0 from `gesture.end`. The fixes: F1 `Kept`
  (one reconcile rule), F2 `ShowFoilOpen` on change, F3 `SurfaceChanged` and gesture-time coalescing, F4b the
  unchanged-held-frame guard. Open: the 250 ms surface-behind timer still calls `Notify` (it does not fire on a steady
  held frame).
- **Two more siblings (track I, P5, 2026-12-03), both outside `Notify`:**
  - **Layout feedback, not a broadcast:** the plan's wrapping Tracing strip got the hover text and then the drag readout
    in one frame. It changed height twice, so the plan canvas was resized twice, and `SizeChanged` rebuilt the plan twice
    (10.85 ms a held frame). It was found by Avalonia's per-element `ArrangingLayoutable` / `RaisingRoutedEvent`
    activities, after the meters showed "arrange" with no pane refresh. Fixed in `PlanCanvas.OnPointerMoved`.
  - **A broadcast to the window:** `MainWindow.OnWorkbenchChanged` re-queried every menu command on each `Changed`
    (11.76 ms a free frame). It now skips that while a pointer drag is open.
  - **Control (landed, rung: automated control):** `T_TC_Perf_PlanHeldDragFrameMeasured` now runs in the real
    `MainWindow` and asserts on the drag frames: ≤ 1 plan-canvas resize (red: 231), and 0 menu `CanExecuteChanged` with
    ≥ 1 after the release (red: 31 during the drag).
  - **Signature to sweep for:** a control that sets text in a wrapping or auto-sized element on every pointer move,
    above or beside a star-sized canvas whose `SizeChanged` rebuilds it. The 2026-12-03 sweep (`TracingChanged`, wrapping
    read-outs) found no other instance: only `ModelArea`'s `PlanTracingStrip` takes per-move text.
- **Measurement sibling (check, not product):** the check allocated a fresh 6 MB `RenderTargetBitmap` on every frame.
  That forced a gen-2 GC about every 6th frame, which showed as 50–65 ms "render" spikes: the held p95 was 88 ms, and
  37 ms once one bitmap was reused. A frame-time check must not allocate per frame what the app keeps.

**HOLD-RECOMPUTED-FROM-MOVING-INPUT · 2026-12-03 · Closed (control landed, track H, P4a) · A held state is searched again on every frame from the current input instead of kept once reached, so the "hold" moves whenever the input moves in a new direction.**
- **Signature:** a per-frame limit search (bisection, clamp along a ray) whose input is the press→pointer ray of *this* frame, with no state that says "already held". A 2-D drag past a limit whose ray turns as the pointer moves. A check that sends a second past-limit frame on the *same* ray, so it cannot see the drift.
- **Instance:** `HoldAtCorner` (`AuthoringSession.cs`, Rulings 285/288) bisected along each frame's ray. The §4.3 drag (`docs/investigations/held-drag-frame-cost.md`) crept about +7 µm span and −36 µm ordinate per frame and rewrote about 1,500 bytes, so no held frame was a no-op. Red on the unfixed code: `blend LE held frame 1: the bytes are the first held frame's (span 208.080 µm, ordinate -1138.000 µm off)`. `TipCorner_285_InteriorDragHoldsAtFlat…` passed throughout because its "further" frame lies on the first frame's ray.
- **Siblings:**
  - Fixed by the same change: group drags (they share `UpdateGestureCore` and `HoldAtCorner`).
  - Inferred stationary, not tested: the end hold (`HoldAtChordLimit` clamps the end's ordinate delta only, a 1-D search on an axis whose span is fixed) and the corner radius handle (`TipCornerDrag.RadiusAt`, 1-D on the handle ordinate).
- **Why it survived:** the hold was specified as a place on the gesture parameter (Ruling 285), not as a place in the plane; and every hold check probed one ray.
- **Control (rung: automated test):** `TipCorner_290_HeldDragSticksAtTheLimitAndFreesInside` (Core). Four cases (blend start LE/TE, flat minimum LE/TE), a ray that turns every frame, 80 held frames each asserting the limit, off-press, within 1 µm of the release path's limit (`TipCornerMath.TryEffective`), identical bytes and position, and no new generation; then free inside and a held release. Fix: Ruling 290's stick, `gestureHold` keyed by the held draft generation.

**SETTLE-BEFORE-OFF-THREAD-COMMIT · 2026-12-07 · Open (control proposed, track J2) · A check settles the dispatcher a fixed number of times after an input that starts an off-thread commit, then asserts on the commit's result. Whether the pool thread has finished by then is a race, so the check flakes, and a ring that differs between two trees reads as a regression.**
- **Signature:** `rig.Settle()` (a fixed `RunJobs` loop, no wait) after a typed value, a `Use` click or a nudge key-up, when the controller runs Core in `Task.Run` with `Gesture = Busy` until a `finally` (`WorkbenchController.RunDirectCommandAsync` → `CompleteDirectCommandAsync`). Under load the next assertion sees the old value or an empty refusal, or the next `Undo` throws `DSL-DRAFT-OWNED` because the commit is still Busy.
- **Instance:** track J's readiness ring named three "regressions" (`GroupDrag_Keyboard_SelectNudgeTypeToTheGroupRow`, `Properties_MultiplePoints_TypedSetTo_OneUndoStep`, `Properties_MultiplePoints_TwistRangeRefusal_NamesPointAndRange_ClearsWhenADragStarts`). Measured: the `Properties_MultiplePoints_,GroupDrag_` cluster, 7 runs per tree, had 12 failures on `perf/moving-drag-frame` and 17 on main b5989caf. The keyboard check failed 2/7 on the branch and 4/7 on main; the twist-range check failed 2/7 on both. One full ring per tree differed only inside that cluster. The suspected cause (the gesture flush moved from `Render` to `Normal`) was never needed: main fails the same checks at the same rate or higher.
- **Mistaken assumption:** a ring difference between two trees on one run was read as a regression. A failure set is compared only after the named checks are rerun on both trees.
- **Experiment:** `GroupDragTests.TypeInto` calling `rig.Pump()` (wait until `Gesture` is Idle, then settle) in place of `rig.Settle()`: 0 failures of the three named checks in 3 cluster runs. The `Use`-click sites, followed by `rig.Settle()` and then `c.Undo()`, still failed (`RefusalKeepsText` `DSL-DRAFT-OWNED`, `TwistMoveBySpan` "Use moved the group by 0.000 mm"): the same class at a sibling site. The probe was reverted, because the track's brief did not allow changing these checks.
- **Sweep (to do):** every `RaiseEvent(Button.ClickEvent)`, `Key(..., Enter)` and key-up after which a check reads a commit's result through `Settle` only: in `GroupDragTests.cs` (TypeInto, the `Use` clicks) and the `PropertiesViewTests` helpers.
- **Control (proposed, rung: automated test helper):** an input that can start a direct command is followed by `rig.Pump()` (wait for `GestureState.Idle`), never by `Settle` alone. A guard like SECTION-EDITOR-LOAD-FLAKE's proposed regex is not built yet.
- **Control landed (track K, 2026-12-07, branch fix/readiness-ring d7b82aef; rung: automated check in the fast ring):** `SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion` (`--controller-shell`) fails when a click, Enter or Return in `GroupDragTests.cs` or `PropertiesViewTests.cs` reaches an assertion through a settle only; a ruled-out site carries `// settle-only: <reason>` (five do). Red on the branch before the markers named 5 sites. `Rig.Pump` and `PropertiesViewTests.WaitIdle` now throw on timeout naming the Gesture state (the three local `WaitIdle` copies delegate), so a commit that never lands fails by name instead of asserting on old state. `TypeInto` and a `Click` helper pump. Red that fails every time: `CommitHold` holds the commit's pool thread through an `AsyncLocal` change handler, 5/5 FAIL with the settle helpers (`Busy`; `Pump returned quietly`), PASS with `Pump`.
- **Mistaken assumption (track K):** holding `AuthoringSession`'s private lock blocks only the commit's pool thread. It also blocked the UI thread on the Enter path, so the hold expired before the settle and the red passed 5/5. Measured, then replaced by the execution-context hold.
- **Instance 2 (track K):** `Properties_SectionPointTypedX_OneStepExact` and `Properties_SectionPointTypedMmX_ConvertedAtStationChord` (`PointsPaneTests`) failed 3/3 on main: Enter, `Settle`, assert, while the section step runs through `ApplySectionStepAsync`, which never sets Gesture Busy. Fixed by `Pump(host.Properties.Pending)` (the pane's own commit task) then `WaitAssessed`. So the Gesture wait is not the whole class: a commit off the Gesture path needs the task that started it.
- **Sweep (track K):** the prototype scan over every `tests/CfdWorkbench.Desktop.Tests/*.cs` file flagged 75 click or Enter sites followed by a settle only or by nothing, in 31 files (`docs/proof/track-k-readiness/README.md`). The enforced scan covers the two files the plan names; the other files are listed there, not yet ruled site by site.
- **Status 2026-12-07 (track K3, branch fix/readiness-ring 1a68b592): control landed over every Desktop test file.** `SettleWait_SourceScan_InputThatCanCommit_WaitsBeforeItsAssertion` now scans all `tests/CfdWorkbench.Desktop.Tests/*.cs`; non-pumping `Click(` helpers count as inputs, `Need`/`Equal` as assertions. The widened rule flagged 123 sites: 5 fixed, plus 1 adjacent site it cannot see (`GestureLimitTests` waits with `WaitIdle`; `StatusStripTests` spins on `AcceptedSource`), 118 ruled out by a scripted rule (`k3-classify.py`: the target cannot reach `RunDirectCommandAsync`/`ApplySectionStepAsync`, or a per-site handler reason), each with a `// settle-only:` note. Red with one scratch settle-only site (`GestureLimitTests.cs:59`), green after. Blind spots left: arrow-key nudges, clicks through differently named helpers, unnamed wait loops (proof note §9).
- **Status 2026-12-08 (track N2):** the scan's two blind spots are closed. `MenuItem.ClickEvent` and `Command.Execute` are inputs, and a condition wait counts only when it names `Gesture`/`Busy`/`WaitIdle` or carries a note. It flagged 46 more sites: 5 got a real wait, and 41 got a reviewed settle-only reason (pin 123 -> 164). Red: a planted menu click, `Command.Execute` and proxy wait each failed the scan (`scan-red.sh`).

**GATE-RESULT-NOT-CONSUMED · 2026-12-07 · Open (control proposed) · A gate ran, failed, and the next step in the same shell line did not depend on its status.**
- **Signature:** `check; echo "check $?"; ...; git add && git commit`. The check's exit code is printed for a reader, and nothing downstream is chained on it.
- **Instance:** the owner committed the held-drag follow-ups plan (17d7e31e) while `tools/check-docs.py` had just exited 1. The cause was SURFACE_LIMIT_EXCEEDED: the plan's HTML view was the 101st page against the pack cap of 100 (`docs-graph.py:82`). It was caught by reading the output after the commit, not by the chain. Fixed forward: the HTML views of the 18 completed or superseded plans were retired (operator, 2026-12-07), and the Markdown stays canonical.
- **Sibling (the cap itself):** `docs-graph.py` gives no early warning. It is silent at 100 and a hard error at 101, so the first sign is a red check on an unrelated change.
- **Why it survived:** CT27 governs a gate behind a *pipe*. A gate on its own line followed by an unconditional commit is the same failure without a pipe. The commit boundary ran advisory (`AGENT_SESSION` unset).
- **Control (proposed, rung: automated):**
  - (a) The owner's close-out is one script with `set -e`: check, then commit.
  - (b) Upstream (`/extendaibundle`): `docs-graph.py validate` warns at 90 % of SURFACE_LIMIT.
- **Instance 2 (track N2, 677656ff):** `python tools/check-docs.py ...; echo "check-docs $?"; git add ... && git commit` committed the N2 proof note while check-docs exited 1 (index drift: the new note was not in `docs/docs-index.js`). Read after the commit; fixed forward in 5c358888 (`docs-graph.py derive`). From then on, the track's docs commits chain the gate with `&&`. The first instance was the owner's, at 17d7e31e.

**PROOF-LOG-UNDER-CLEARED-DIR · 2026-12-07 · Open (control proposed, track K2) · A proof's logs are written under a directory that a gate empties on its next run, so the evidence a proof note cites is gone by the time anyone reads it.**
- **Signature:** a proof script or note that writes or cites logs under a path a gate deletes at its start (`rm -rf "$scratch"` with `scratch="$root/.tmp-tests"`, `tools/run-tests.sh:26-27`), and a later step in the same track that runs that gate. The note's paths still name a directory, so nothing says the files are missing until someone opens one.
- **Instance:** track K wrote every ring, rerun and alternating-run log to `.tmp-tests/track-k/` (`docs/proof/track-k-readiness/ring.sh`, `README.md` "Logs"). Its own end state then ran `tools/run-tests.sh` (the full gate), whose line 27 removed `.tmp-tests`, so the `base-main-*`, `red-*`, `alt-*`, `tri-*` and `end-*` logs the note cites were destroyed. The numbers survive only where the note quoted them.
- **Why it survived:** `.tmp-tests` is git-ignored and named like a scratch area, which reads as "safe to write". The clear is in the gate, not in the proof script, so neither file shows the conflict. No check compares a proof note's log paths with what exists on disk.
- **Sweep:** `grep -rln '\.tmp-tests' docs/proof` lists 65 proof files that write or cite paths there (2026-12-07; track K's scripts and README among them). Each is a candidate instance; most cite logs from runs before a later gate cleared them. They are not ruled one by one here. Track K2 writes its logs to the session scratch folder and its note says they are kept outside git.
- **Control (proposed, rung: automated):** (a) `tools/check-docs.py` fails when a `docs/proof/**` file added or changed after this entry writes to or cites a path under `.tmp-tests/`, naming the file and line; (b) `run-tests.sh` prints the path it clears on its first line, so the loss is visible in the gate log. Both are outside track K2, which may not edit `tools/run-tests.sh` (owner or track K3).

**TIMER-BROADCAST-INSIDE-A-GESTURE-FRAME · 2026-12-07 · Open (control written, fix awaiting ruling req-01M997J1A427GRAGKN45NKXXTA) · A wall-clock timer armed by a gesture frame calls the controller's broadcast `Notify` when it fires. When one frame stalls past the timer's due time, the timer's broadcast lands inside that frame, so the frame fans out twice. Whether a frame stalls depends on machine load, so the per-frame bound fails at random under load and holds when the machine is quiet.**
- **Signature:** `time.CreateTimer(_ => OnUiThread(Notify), ...)` re-armed on each frame's request (`WorkbenchController.IssueSurface`, the 250 ms `SurfaceBehindAfter` timer, `WorkbenchController.cs:2071`), with the state it flips (`SurfaceBehind`) read only by surface readers (`ModelArea.ShowSurface`, `ThreeDTitle`). It is a sibling of GESTURE-FRAME-BROADCAST-FANOUT. F3 narrowed the mesh *landing* to `SurfaceChanged`, but the mesh *falling behind* still broadcasts.
- **Instance:** `Fanout_EveryGestureFrameFansOutOnce` (`--rounded-tips`) failed in 2 of track M's 3 full gates on `perf/moving-drag-panes` (`elevation lane (twist) 2/2/0/2`). A probe that captured stacks per frame (never committed) showed the second `Notify` coming from a dispatcher job with no caller frame, which is the timer's method-group post, after a frame entry of 500–540 ms.
- **Mistaken assumption:** "2 of 3 red on the branch, about 12 green gates on main, so track M caused it." Measured with the full Desktop harness on 10 slots beside the Core harness, alternating the two trees: main `43b446e8` was red 1/5 and the branch `46c22290` was red 1/5, each with the same mechanism (`keyboard nudge 2/2/0/2`, one frame stalled about 500 ms). The rate is pre-existing. Both runs of 5 are small, and only same-load k/n on both trees separates a regression from a load-dependent red. This is the SETTLE-BEFORE-OFF-THREAD-COMMIT lesson applied to a ring difference across sessions.
- **Experiment:** a CPU co-load of 10 busy loops beside the single check gave 0/8 red on both trees: no frame passed 250 ms, because the stall needs the GUI co-load of the full harness. With 20 loops the check was red, but the frames timed out too. A manual clock that advances one frame past 250 ms while its build is held reproduces the bug with no load: red 3/3 on main and 3/3 on the branch.
- **Control (rung: automated test, written, not yet committed):** `Fanout_AGestureFrameSlowerThanTheSurfaceTimerFansOutOnce` (`GestureFanoutTests.cs`, `--rounded-tips`). It uses the manual clock and a held build, advances the clock past `SurfaceBehindAfter` inside one twist-lane drag frame, and asserts ≤ 1 `Notify` and ≤ 1 pane refresh in that frame. Its positive control is that `SurfaceBehind` is true and `SurfaceChanged` reaches the surface readers.
- **Proposed fix (option A of the request):** during a gesture, the timer raises `SurfaceChanged`, whose contract already names `SurfaceBehind`, instead of `Notify`. Outside a gesture it is unchanged.
- **Sweep (to do):** check every `time.CreateTimer` and `Dispatcher` post in `src/CfdWorkbench.Desktop` whose callback is `Notify` or ends in it. Today `WorkbenchController.cs:2071` is the only `OnUiThread(Notify)` site, by grep.
- **Status 2026-12-07 (track M2, Ruling 296, commit 2484d9e7): control landed.** `Fanout_AGestureFrameSlowerThanTheSurfaceTimerFansOutOnce` is red 3/3 on main and on the branch without the fix, and green 3/3 with it. During a gesture the timer raises `SurfaceChanged`. Three full gates were green, with `Fanout_EveryGestureFrameFansOutOnce` passing 3/3.
- **Status 2026-12-07 (track P, docs/proof/track-p-stall-held): the stall's cause is measured, not fixed.** 5/5 captured gesture-frame stalls (overrun 467-514 ms, gate-shaped load) classify as the scheduler by the rule written before measuring: GC 9-10 % of the overrun, excess UI-thread CPU -3 to 7 %, thread-pool queue 0, dispatcher depth 2. All five sit inside the controller entry call. The probe cannot split a starved thread from a blocked wait; the near-constant length points to a wait (Inferred). Lever decision: req-01M99RH3GYJZZNBCCF4GC3QVVS (recommended: none until the wait reason is measured).
- **Status 2026-12-07 (track P): the held-frame rise after track M is not M's.** Before (43b446e8) and after (3e4c21e7) alternated, 6 runs each, quiet and gate-shaped: neither separates by the pre-written rule (exact one-sided Mann-Whitney p 0.208 and 0.090, median gaps +0.39 and +0.55 ms, < 1.0 ms). The gate's load moves the held p95 by +2.7 ms on both trees. Nothing was reverted; the held ceiling stays at 20.9 ms.

## 2026-12-08 round — the moving drag frame's estimates and repeated reads (track Q, docs/proof/track-q-moving-frame)

**BASIS-JET-FOR-VALUES · 2026-12-08 · Fixed (Ruling 301, d011398c) · A caller that needs only the B-spline basis values asks for the full jet (values and three derivatives), so every evaluation pays the derivative work and its arrays and throws them away. Inside a bisection or a quadrature that multiplies by thousands.**
- **Signature:** `X(...).N` or a `Values` that is `Evaluate(...).N`; a hot loop (bisection, quadrature, sampling) over an evaluator whose result fields are mostly unread.
- **Instance:** `SplineBasis.Values` was `Evaluate(knots, degree, t).N`. `WingEstimates.IntegrateSquare` (90.4 % of a moving frame's 18.9 ms estimate, Q-1 probe) inverts both rails with `ChannelEvaluator.Value`, a 60-step bisection that called `Values` at every step: one estimate allocated 7.55 MB.
- **Fix:** `Values` builds only the ndu triangle (shared with `Evaluate`), bit-identical to `Evaluate(...).N`. One estimate allocates 3.67 MB; quiet `estimates_p95` about 23 -> 6 ms.
- **Sweep:** the 30 `SplineBasis.Values` call sites in Core all gain without change. `ProfileEvaluator.Jet` computes the full jet for `OrdinateAt`/`ParameterFor`, which read only `X`/`Y`: same shape, not measured, open.
- **Controls:** `SplineBasis_Values_AllocatesNoJet` (allocation against `Evaluate`, red 100 % -> green 35 %), `SplineBasis_Values_SameBitsAsEvaluate` (128328 rows), `WingEstimates_SquaredChord_AllocatesNoBasisJets` (4 MB).
- **Second lesson (the interim fix):** a private value-only copy of the evaluator inside `WingEstimates.cs` (d0dfc283) was the narrower fallback of a seam request; Ruling 301 removed it. Two definitions of one evaluator is a defect signature (DM "derive, don't store"); a bit-equality check makes it detectable, not acceptable.

**REPEATED-ACCEPTED-READ-IN-ONE-BROADCAST · 2026-12-08 · Fixed (11865518) · Inside one synchronous broadcast every pane reads the same session state through its own getter, so one frame takes the session lock and copies the accepted view many times although nothing can change between the reads.**
- **Signature:** a controller getter that calls `session.Snapshot()` / `ReadRuns()` / another session read, reached from more than one pane during one `Notify`.
- **Instance:** a free drag frame made 10-11 `document.snapshot`, 6 `read-runs`, 3 `read-experiments` and 2 `read-notebook-session` reads (27 session calls a frame in all).
- **Fix:** `FrameReads`, a scope over one gesture frame's broadcast that reads each kind once; outside a frame every read is live. Staleness rule in the proof note. Snapshot reads in 11 free frames 111 -> 12.
- **Controls:** `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` (at most one of each accepted-state read a frame, after the frame's last write) and `T_TC_FrameReads_EveryEditKindMatchesFromScratch` (C8, 28 rows; mutants M1, M2 killed). What a result of the first one is worth (Ruling 408 D6): a time taken without the `DESKTOP-BUSY` lock while a ring or another Desktop run is alive is not evidence, and a run with no line of its own about the lock counts as unlocked. On 2026-12-29 this check went red in a join's ring at load 18.8; what loaded the machine was not established. It was green in the next ring on the same source.
- **Lead:** each session call takes `AuthoringSession`'s `lock (sync)`; a UI-thread wait on it is one candidate for the 500 ms gesture-frame stall (Ruling 300), not measured.

## 2026-12-08 round — the 3D readiness budgets (track R1, docs/proof/track-r1-view3d)

**PER-FRAME-REBUILD-OF-INVARIANT-TOPOLOGY · 2026-12-08 · Fixed (08f34fa8) · A per-frame draw rebuilds, in a hash map, a structure that depends only on the mesh (which edges exist, which triangles border them), so every frame allocates megabytes of large-object garbage and the frame's p95 tail is set by background GC, not by the work.**
- **Signature:** inside a `Render`/`Build` reached once per frame, a `new Dictionary<...>` or `new[] {...}` per element keyed on mesh indices, beside a cache (`ConditionalWeakTable`) that already holds the mesh itself.
- **Instance:** `SurfaceMesh.Build` built `Edges(...)` every orbit frame: 48 200 edges from 32 000 triangles, 8.8 MB a frame, gen2 every one or two frames. Orbit p95 37-41 ms (median 19) at quiet load against 33.
- **Fix:** the cached `Topology` holds the edge ends, their ids and each triangle's three edge ids; a frame fills three flat arrays. Output bit-identical (SHA-256 over 424 builds). Orbit p95 16-22 ms alone, 8-9 ms in rings; WindowRenderPlan3d median 27.5-29.5 -> 19-27 ms.
- **Sweep:** the other per-frame arrays in `SurfaceMesh.Build` (screen, depth, shade, centre, items, about 1.5 MB of LOH) remain; under the 4 MB control, not measured as a tail cause after the fix. Plan and section canvases not swept (Inferred: no mesh there).
- **Control (rung: automated test):** `View3d_MeshBuild_OrbitRedrawAllocatesUnder4MB` (`--views`), red 8 954 720 bytes at d501d1f6.

**GETTER-WORK-FOR-A-NULL-CHECK · 2026-12-08 · Fixed (1a10d616) · A guard tests a computed property for null, and the property parses and builds a whole view on every read, so a cheap early return costs the full computation on every input event.**
- **Signature:** `if (x?.ComputedView is null) return;` where `ComputedView => Inspection is null ? null : Build(...)` (an expression-bodied getter that allocates).
- **Instance:** `ElevationView.OnKeyDown` read `WorkbenchController.Planform` (parses the source, ~960 KB) for its null check on every key; the camera step's `side_arrow_pan` showed 8-14 ms outliers against a 0.46 ms median, and failed `Readiness_CameraStep_NoPaneRefresh_Under8Ms` at quiet load.
- **Fix:** the guard reads `Inspection` (Planform is null exactly when Inspection is). `side_arrow_pan` p95 1.1 -> 0.05-0.29 ms; CameraStep 10 of 10 alone and 3 rings PASS.
- **Sweep (open):** `ElevationView.OnPointerPressed` (same guard; its body dereferences `controller.Planform` after it, so the change is not one line) and the other `controller?.Planform is ...` reads in `ElevationView` (Redraw, hit tests) still build a view per read. `WorkbenchController.Planform` itself is the root; caching it per source generation needs the controller (outside R1).
- **Control (rung: automated test):** `View3d_SideArrowPan_AllocatesUnder100KB` (`--views`), red 968 440 bytes at 6208d5c5.
- **Mistaken assumption corrected:** "CameraStep passed in every ring since N2, so it is stale." It failed alone at quiet load on main's code (14.46 ms at 0.41); the rings passed it by chance (2 outliers in 24 samples set the p95).

**Instance, no class yet — cube-face click flake · 2026-12-08 · Open (characterized).** `View3d_CubeFaceClick_PresetOrthographicAndAnnounced` failed once in track P's closing gate (`pointer on the S face: expected ViewCamera { ... AzimuthDegrees = 90 ... Orthographic, Name = Side ...`) after 22 clean full runs. Track R1: 0 of 12 alone, 0 of 18 at 6-way co-load, 1 of 1 PASS in R1's full gate. Rate about 1 in 54 recorded runs. Lead (Inferred): the check reads `View.Bounds.Size` and the shared fixture's camera before the click, so a layout or camera left by an earlier check would change the expected camera; the failing line did not print the actual camera, so the next failure should be read for it.

## 2026-12-08 round — the section-release budget (track R2, docs/proof/track-r2-section-release)

**DOUBLE-BROADCAST-PER-LANDING · 2026-12-08 · Open (attributed; floor reported, req-01M9A0VJM7CXW76HJ1CAMPK18T) · One controller landing raises two events that the same subscriber handles with one full refresh, and two landings that complete together run in one dispatcher turn, so a single section step costs four model-area refreshes, two pane refreshes and two layout+render passes in one UI-thread block.**
- **Signature:** a view subscribes one `Refresh` to both `Changed` and `SectionChanged`, and a `NotifySection()` raises `SectionChanged` then `Notify()` (`Changed`) back to back; a fast off-thread follow-up (the assessment) posts its own `NotifySection()` that lands inside the same `RunJobs`.
- **Instance:** `Readiness_SectionReleaseFreeze_Under50Ms` worst block 92-121 ms at quiet load (0.32-0.56). The turn: broadcast 1 (step) ~40 %, render 1 ~20 %, broadcast 2 (assessment) ~19 %, render 2 ~15 %, layouts ~6 %; `ModelArea` refreshes 4 times (7.3 MB each when nothing it shows changed); 91 MB allocated on the UI thread, 11-12 gen0 collections, 9-12 ms paused.
- **Sweep:** the same `Changed`+`SectionChanged` pair reaches `ModelArea` only (ShellHost's `OnSectionChanged` reads the strip, not the panes). Other `NotifySection()` sites (refused step, no-op cursor move) have the same shape. Plan and elevation views re-render for a section-only change (render 1 and 2: plan 2.9-4.2 ms, elevation overlays 5.0-5.4 ms).
- **Control (rung: automated readiness check):** `Readiness_SectionReleaseFreeze_Under50Ms` (`--readiness`) FAILs at quiet load; its known-failures line (Ruling 298) stays until a clearing track removes it.

**GETTER-WORK-FOR-A-NULL-CHECK — sweep (R2) · 2026-12-08 · Open.** The class R1 recorded: `WorkbenchController.Planform` parses the source and builds a `PlanformView` on every read. One section-release turn reads it 33 times (24 in a nudge landing), 14-24 ms and 31 MB: 18 reads in render (`PlanCanvas.RenderScene`, `DisplayedPlan`, `VisibleStationChips`; `ElevationView.RenderOverlay`, `LayerFor`, `SideSections`), the rest in `PlanCanvas.UpdatePlan`, `BrowserPane.BindRails` via `CurveFor`, `ElevationView.Update` and `PropertiesPane.BindNow`. An uncommitted memo probe (key: source bytes reference, mode, generation) cut the turn's allocation 91 -> 60 MB and gen0 12 -> 8, and the worst block only to 76-92 ms: the memo is necessary, not sufficient. Caching it stays the registered follow-up.

**UNBOUNDED-CHILD-WAIT — a gate step waits on a child process with no limit · 2026-12-08 · Closed (track V).** `tools/readiness-ring.sh` ran the Desktop readiness harness with no wall-clock limit, so a hung harness hung the join until a human noticed.
- **Instance:** the readiness step at `28a86a4e` (`(cd "$root" && "$exe" --harness --readiness > "$log" 2>&1)`).
- **Sweep:** `tools/run-tests.sh` and `tools/join-ring.sh` are out of track V's scope; their child waits are listed for the owner, not checked here.
- **Control (rung: self-test in CI):** `bash tools/readiness-ring.sh --self-test` cases "a hung harness fails the join with the timeout line" and "the timeout leaves the grandchild dead"; mutants in `docs/proof/track-v-join-hardening/mutants.sh`.

**SELF-TEST-TESTS-THE-COMMITTED-FILE — a self-test case loads the script by name, so a mutant copy is never tested · 2026-12-08 · Closed (track V).** The new "N is not read from the environment" case sourced `tools/readiness-ring.sh` by path; the env mutant (a copy beside it) survived 28/28.
- **Instance:** `7746b3c3`; fixed in `60596aeb` by sourcing `${BASH_SOURCE[0]}`.
- **Sweep:** the other cases in the file call functions in the running shell, or read the committed known-failures file on purpose ("the committed file's rulings exist").
- **Control (rung: mutation run):** `docs/proof/track-v-join-hardening/mutants.sh` kills the env mutant.

**Cube-face click flake — diagnostics added · 2026-12-08 · Open (characterized), follows the 2026-12-08 instance entry.** `View3d_CubeFaceClick_PresetOrthographicAndAnnounced` now prints the camera before and after, view size, click point, the face and the face button under it, and every face's corners for both clicks (track V). A planted failure shows the click point reports `button S` although the check calls it "off its centre button" (Inferred lead). The shared fixture's state from `RenderedChecks` and `NavigationChecks` is not fully restored (window size, hover, capture, focus), so the flake may depend on check order. No fix, retry or tolerance change.

## 2026-12-08 round — the Planform memo and one model-area refresh per landing (track S, docs/proof/track-s-planform-broadcast)

**GETTER-WORK-FOR-A-NULL-CHECK — Planform memo · 2026-12-08 · Mitigated (track S).** `WorkbenchController.Planform` is memoised on the key (session, accepted hash, draft bytes by reference, draft generation, IsAnalysis). One section-release turn builds one view instead of 33.
- **Instance:** `FAIL Planform_SectionReleaseTurns_OneBuildPerKey ... built key ... 33 times` at `ee4cd211`; green at `e59034e9`.
- **Sweep:** every whole-view reader (PlanCanvas 50, ElevationView 10, panes) now hits the memo; R1's `ElevationView.OnPointerPressed` read included. The table caught one window that the D6 inventory missed: `Adopt` swaps the session before `Inspection` follows, so the session is in the key.
- **Control (rung: automated check):** `Planform_MemoEqualsFreshBuild_ByContent` (content comparator with a per-field negative control) kills 5 of 6 scratch mutants; ignoring the generation is equivalent.

**DOUBLE-BROADCAST-PER-LANDING · 2026-12-08 · Mitigated (track S); the freeze stays open.** `ModelArea` refreshes once per `NotifySection` (it skips `SectionChanged` when `ChangedFollows`).
- **Instance:** `FAIL Section_EachLanding_RefreshesModelAreaOnce ... refreshed the model area 2 times` at `ee4cd211`; green at `1f75fa35`.
- **Sweep:** 22 site captures (enter, queue, step landing, cursor move, no-op cursor, assessment, cancel, finish refused, finish, close) are byte-identical with main.
- **Control (rung: automated check):** the same check; the scratch mutant that unsubscribes `ModelArea` from `SectionChanged` is killed at the QueueSectionStep row.

**ASSERT-THAT-BREAKS-A-MODE — a thread assert in a getter broke every --readiness run · 2026-12-08 · Open (track S).** `Dispatcher.UIThread.VerifyAccess()` in the memo made `Readiness_SectionReleaseFreeze_Under50Ms` throw `Cannot perform this operation while dispatcher processing is suspended` at fixture open (3 of 3 runs). It passed in `--harness` mode, and without the assert the check ran. The reader or mode that trips it is not identified. The assert was replaced by an `assume:` marker (`87fe7ca2`).
- **Control:** none yet (a memoir until the reader is found and a check pins it).

## 2026-12-08 round — the memo race and the landing inside a drag frame (track S2, Ruling 303, docs/proof/track-s-planform-broadcast §9)

**TIMER-BROADCAST-INSIDE-A-GESTURE-FRAME — instance: the accepted-sampling landing · 2026-12-08 · Mitigated (track S2).** `RefreshAcceptedAsync`'s continuation (the accepted sampling an undo, redo or commit command starts) called `Notify` when it landed. A drag started before it landed took that `Notify` inside a frame: `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged` failed 2/2 at S's memo commit, because the memo shortened the UI work so the drag began first (Inferred by S; the timing is no longer needed to reproduce it).
- **Instance:** `FAIL Fanout_AnAcceptedSamplingLandingInsideADragFrameFansOutOnce InvalidOperationException: an accepted sampling landing inside a drag frame: 2 Notify, 2 pane refreshes (limit 1/1)` at `312f60de` (main's behaviour plus the `AcceptedSamplingHold` seam), 2 of 2; green at `dff0275b`.
- **Fix (Ruling 296's pattern):** `NotifyLanding` - outside a gesture `Notify`; during one the landing's state waits for the next frame's `Notify` or the gesture's end, and an end that raises no `Notify` gets one posted.
- **Sweep:** the landing's two post-await `Notify` calls (success and `ContractError`) both go through `NotifyLanding`; the pre-await `Notify`s are synchronous with their caller, not landings. The surface timer was Ruling 296. Other `await` continuations that end in `Notify` during a gesture (open, preview, section assessment) are not swept here (Inferred: most cancel or refuse during a gesture; not measured).
- **Control (rung: automated check):** the check above holds the landing with a seam, so it is deterministic (no load, no timing luck); the mutant that restores the landing's `Notify` is killed (2 Notify, 2 pane refreshes).

**MEMO-ON-A-GETTER-READ-OFF-THREAD · 2026-12-08 · Mitigated (track S2).** A memo added to a property getter on the assumption that "every reader is a control, so the UI thread" was read and written from pool threads (`WorkbenchController.CurveFor`, `ApplyPointCommandAsync`, reached from `Task.Run`). Two unsynchronised fields (key and view) can then pair a key with another key's view. The D6 inventory listed readers by file, not by the thread of each call path, so the pool callers inside the controller were missed.
- **Instance:** S's uncommitted thread-id assert failed 39 harness checks; `FAIL Planform_ReadOffTheUiThread_BuildsFreshNotTheMemo Exception: an off-thread Planform read: frame 1 (racing): the Planform memo was touched on thread 15, not the UI thread 2` at `ab158005`; green at `92b500f4`.
- **Fix:** off the thread captured at construction the getter builds fresh and never touches the memo; the memo path keeps its thread-id check (it throws), and the full Release Desktop harness is green with it on.
- **Control (rung: automated check + a fail-fast assert):** the check reads `Planform` from `Task.Run` while the UI thread runs drag frames and compares by content with a fresh build; the assert turns any new off-thread route to the memo into a failing check rather than a silent race.
- **Prevent:** a memo on a getter states its thread rule in code (an assert or a bypass), never in an `assume:` comment; the inventory lists threads per call path (grep `Task.Run` bodies for the getter's callers), not per file.

**HELD-FRAME-BASELINE-BEFORE-AN-IN-FLIGHT-BUILD · 2026-12-08 · Open (track T, timing-exposed, recorded without a control).** A "held frames do no view work" check counts `view.surface` shell events, which record a surface build's *completion* (or a replaced request), not a draw a held frame caused. Its baseline is taken right after the first held frame, while a build that an earlier frame requested can still be running on the pool; when that build lands later (under load), it is counted against the held frames.
- **Instance:** `T_TC_10_PlanHeldFramesDoNoViewWorkAndReleaseAtTheLimit`, S2's full run 2 at `dff0275b`: `27 held frames after the first refreshed the panes 0 times and drew 1 surfaces, expected 0 and 0` (1 of 62 harness logs that night). Panes 0, so no `Notify` reached the shell.
- **Mechanism (Inferred from the code, not reproduced):** the baseline `surfaces = ShellEvents.Read().Count(... "view.surface")` (`TipCornerDesktopTests.cs:1160`) is read after the first held frame; the closing count (`:1168`) follows a `Settle`. `view.surface` is written only by `RecordSurface` (`WorkbenchController.cs:2214`), from `CompleteSurface` (`:2201`, a pool build landing on the UI thread) and from `IssueSurface` (`:2136`, a waiting request replaced). Held frames after the first return before the broadcast and so issue no request (`:3454`, Ruling 290), so the counted event is the landing of a build requested at or before the first held frame. It is **not** Ruling 296's surface-behind timer: `ShowSurfaceBehind` (`:2147`) raises `SurfaceChanged` during a gesture (`:2151`) and records no `view.surface`.
- **Why no reproducer tonight:** a deterministic one needs the shell fixture (`WithShell`, real pool builds and a real clock) to take a gated surface compute (`GatedSurfaces`) so the build can be held until the held frames start; that is a fixture change to a shared helper and did not fit track T's budget after T-0a.
- **Next control (rung: automated check):** hold the last free frame's build with `GatedSurfaces`, release it inside the held frames, and decide what the check means: either the baseline waits for the surface to settle (`surfaceSettled`) before the first held frame is counted, or the check counts surface *requests* issued by held frames (the fan-out window's `SurfaceRequests`) instead of completions. Either is a check change, not a product change; whether a pre-hold build landing during held frames is acceptable view work is Ruling 290's call (it draws the mesh the last moving frame asked for).

## 2026-12-08 round - the gesture-frame stall's wait reason (track U, docs/proof/track-u-stall-wait)

- **Class: STOPWATCH-CANNOT-NAME-A-WAIT (measurement).** Track P's stopwatch and CPU regions named the stall "scheduler" and could not tell a starved thread from a blocked one. UI-thread `ProcessThread.ThreadState`/`WaitReason` sampling at the stall named it: `Wait.ExecutionDelay` (a `Sleep`) in 5 of 5 stalls, not ready/starved, not `sync`, not GC.
- **Control (rung: proof script):** `docs/proof/track-u-stall-wait/uprobe.py` plants a sampler with one planted stall per class (`ucontrol.sh`); a class whose control is not classed correctly cannot be a verdict. The spin control at `AboveNormal` made no stall, so a planted control can fail silently: it counts only when it stalls and is classed.
- **Open:** the code that sleeps on the UI thread during `Nudge` is unnamed; nothing under `src/` sleeps. Naming it needs an elevated `wpr` capture with stacks.

## 2026-12-08 round - Planform memo consistency inside a commit window (track W, Ruling 305, docs/proof/track-w-memo-consistency)

- **Class: MEMO-KEYED-ON-A-LAGGING-MIRROR (correctness).** A cache was keyed on a mirror of the source (`Inspection`'s hash), not on the source (the session). A pool commit moves the session before the mirror follows on the UI thread, and a broadcast that lands in that window (the accepted sampling's `NotifyLanding` -> `Notify`, or the surface timer) read the stored view of the old revision while a fresh build read the new one: `memo 1119F2726486 != fresh BC8BE788EB8B` (U's run 6, reproduced 3/3 at `f4860130`). Signature: a key built from a value that another thread's write reaches only later.
- **Control (rung: automated check):** `Planform_LandingInsideACommitWindow_MemoEqualsFreshBuild` holds the window open with the `CommitLandingHold` seam and lands the production broadcast inside it; the key now holds `AuthoringSession.CurrentAcceptedId` (Ruling 305), which the commit writes before it returns. A mutant that drops it from the key is killed. Core pins the accessor: `CurrentAcceptedId_ChangesOnEveryAcceptedCommitAndNotOnADraft`.
- **Sweep:** other controller caches keyed on `Inspection` or on `SourceKey()` (`channelViews`, `sectionViews`, the surface key) follow the same mirror; they were not changed here (not the memo's scope). Next control: the same held-window check over `CurveFor` and the section views.
- **Instance: `:4242` superseded return left Inspection stale (correctness).** `CompleteDirectCommandAsync` returned early when `stateVersion` moved during the await, after its action had committed, so Inspection stayed one revision behind the session until a later re-read (`b0e43787b72b` vs `4a5137fd6f04`). Fixed at `7bd6e00c`: Inspection follows whenever the session is the same. Control: `Inspection_FollowsTheSession_OnEveryCommitPath` (each commit path after quiescence, and the first broadcast after a held commit); it also kills the deletion of `Inspection =` at `:3806` and `:4243`.

## 2026-12-08 round - the estimates' allocation (track X, Ruling 304, docs/proof/track-x-estimates-allocation)

- **Class: HEAP-SCRATCH-PER-INNER-EVALUATION (performance).** A hot inner evaluator allocated its working table on the heap on every call: `SplineBasis.Triangle` returned a fresh `double[,]` (248 B) for each of the 44,213 basis evaluations of one estimate, 11.3 of the frame estimate's 20.5 MB and part of the 7.4 ms GC pause per free frame. Signature: a fixed-size scratch, bounded by the degree, created inside a function called from a bisection or quadrature loop.
- **Control (rung: automated check):** `WingEstimates_SquaredChord_AllocatesNoBasisJets` limit lowered to 2,925,300 bytes (the stack-triangle value + 25 %; red `one estimate allocated 3669960 bytes, limit 2925300` at `6f99a734`, green at `b08001e4`). Two guards keep a later pooled or shared buffer honest: `WingEstimates_PoisonedPool_SameBits` (NaN-filled oversized buffers returned to the shared pool) and `WingEstimates_ConcurrentThreads_SameBitsAsSerial` (8 threads at a barrier, 50 iterations, same and mixed wings), which killed the shared-static mutant.
- **Sweep:** the same shape remains in `Values`' result array (6.9 MB a frame, through `ChannelEvaluator.Dot` in `Placement.cs`, outside the track's files) and in `Evaluate`'s jet arrays (1.3 MB, `MaxOrdinate`). Next control: a seam for a span-taking channel inversion, red first by the same check.

## 2026-12-08 round - test fidelity (track Y, docs/proof/track-y-fidelity)

- **HELD-FRAME-BASELINE-BEFORE-AN-IN-FLIGHT-BUILD - now Closed (control in place).** Reproduced deterministically: `T_TC_10_PlanHeldFramesBaselineOutlastsABuildInFlight` holds the drag's surface builds on the pool (`HeldSurfaces`, `TipCornerDesktopTests.cs`) and lets them go at the first held frame; on main's check it failed 3 of 3 (`27 held frames after the first refreshed the panes 0 times and drew 2 surfaces, expected 0 and 0`, red `3f88f603`). Fix (`f556caba`, check only, no product change): the baseline waits for the builds requested up to held frame 1 (`WhenSurfaceSettledAsync`), and the closing count waits for every build requested so far. Mutant (E9): held frame 2 requests a surface build; both held-frame checks fail (`drew 1 surfaces`); reverted.
- **Class: VIEW-READ-AFTER-A-FIXED-PUMP-WHILE-A-LANDING-HOPS-THE-POOL (sibling, Inferred).** A check reads a pane after a fixed number of dispatcher passes (`Settle`, 10 x `RunJobs`) while the data it expects lands through a thread-pool hop and a `Post`; under co-load the hop has not posted yet, and the pane shows the state before the landing.
  - **Instance:** `T_TC_09_PaneRefusalUseMaxAndRoundTipReadOnly`, `tip:le-corner must be read-only 'Set by Round tip' under Round tip`, 1 in 88 harness logs (track T, gate 1).
  - **Mechanism (Inferred from the code, not reproduced):** `Ready` (`TipCornerDesktopTests.cs` `Ready`, `PumpToCompletion(controller.TipCornersReady)` then `Settle`) waits for the facts task itself. The pane learns the facts only through `facts.ContinueWith(... OnUiThread(... TipCornersChanged))` (`WorkbenchController.cs:4164-4165`, `TaskScheduler.Default`): a second pool work item, then a `Post`. If that work item has not run when `Settle`'s 10 passes end, `PropertiesPane.RefreshTipCorners` (`PropertiesPane.axaml.cs:311`) has not rebuilt the Tip group, and the row is not yet `Locked` / `Set by Round tip`. Confirmation would be a seam that delays the continuation and turns the check red every run.
  - **Action (E10):** no red reproducer within 20 calls, so neither the check nor its source changed. Instance registered only.
  - **Next control (rung: automated check):** a test seam that holds the `TipCornersChanged` landing, then a check that waits on the landing (an event or a completion source), not on a fixed pass count.

## 2026-12-08 round - the channelViews cache key and its off-thread reader (track Z, Rulings 303 and 305, docs/proof/track-z-channel-cache)

- **Instance of MEMO-KEYED-ON-A-LAGGING-MIRROR: `channelViews` (correctness).** `CurveFor` cached each channel under `SourceKey()`, which names `Inspection`'s hash, and filled a miss from the live session (`ReadView().Source`). Inside track W's commit window (the twist add-point held by `CommitLandingHold`, the field entry's sampling landing through the production `Notify`) the cache answered the old revision: `cache ACC5FB31065D != fresh F2E2EE4EAD2B` (red `93d9b646`; F3: fresh before the commit `ACC5FB31065D`, inside `F2E2EE4EAD2B`). Fixed at `70f1931b`: the channel key is `ChannelKey(Session, CurrentAcceptedId, DraftId, DraftGeneration, IsAnalysis)`, every input `Channels.View` reads, and a view built across a commit (the id re-read after the build differs) is returned and not stored. `SourceKey()` is unchanged and keeps its other reader, the surface request (F5).
  - **Open regression (Verified, mechanism not identified):** at `70f1931b` two `--views` checks fail 2/2 (`ElevationView_DoubleClickOnTwistCurve_AddsPoint`: the twist add from the elevation view does not select its new point; `Elevation_AutomationPeers_BandGroupChannelNamesCarryValueAndUnit`). `6958644d` passes both. The fix is not joinable until this is fixed.
  - **Controls (rung: automated check):** `Channels_LandingInsideACommitWindow_CacheEqualsFreshBuild`, `Channels_CommitBetweenKeyAndBuild_NotStored` (the `ChannelKeyRead` seam commits between the key read and the build; an undo brings the old id back), `Channels_OneBuildPerKeyPerTurn`, `Channels_CacheEqualsFreshBuild_ByContent` (237 comparisons over every commit path). Mutants killed: the key without the session's id, the off-thread branch removed, the cache disabled, a view stored on an id mismatch. **Survived: the draft generation dropped from the key** - no driven path changes a channel's content between frames of one draft (next control: such a drag).
  - **Off-thread reader (Ruling 303's class):** a direct command awaited with no UI `SynchronizationContext` resumes on the pool, and its `Notify` reconciles the selected channel point through `CurveFor` (`ChannelPointExists`). Red `f8d6242d` (`the channel cache was touched on thread 11, not the UI thread 2`), green `6958644d`: off the UI thread `CurveFor` builds fresh from `session.Snapshot()` and touches neither the cache nor `ReadView`'s frame scope; the thread-id assert stays on. Stress guard: `Channels_BarrierReads_EqualThePhaseSnapshot` (8 pool readers and the UI thread, 50 phase-locked phases).
- **Instance of MEMO-KEYED-ON-A-LAGGING-MIRROR: `sectionViews` (correctness; track Z2, found by Z's F7 sweep).** `SectionView` cached each station's `session.ProfileAt` under `SectionViewKey`, which named `Inspection`'s accepted id and hash. Inside track W's add-station commit window (held by `CommitLandingHold`, the field entry's sampling landing through the production `Notify`) the cache answered the old revision: `station 1 cache A98C328E3E91 != fresh 3CE071557576` (red `294c9c1e`; F3: station 1 fresh before the commit `A98C328E3E91`, inside `3CE071557576`). Fixed at `ebee5d63`: `SectionKey(Session, CurrentAcceptedId, DraftId, DraftGeneration)` and the store guard (a view built across a commit is returned and not stored). F1 probe over the full harness: 0 off-thread reads, so no off-thread branch; the UI-thread assert stays on. Proof: `docs/proof/track-z2-section-views/README.md`.
  - **Controls (rung: automated check):** `Sections_LandingInsideACommitWindow_CacheEqualsFreshBuild`, `Sections_CommitBetweenKeyAndBuild_NotStored` (the `SectionKeyRead` seam), `Sections_OneBuildPerKeyPerTurn`, `Sections_CacheEqualsFreshBuild_ByContent` (195 comparisons, every commit path and two section steps). Mutants killed: the key on Inspection's id, the store guard removed, the cache disabled, the draft generation dropped.
  - **Open sibling:** the key's draft half reads the controller's `draft`, a mirror of the session's draft that a pool section step (`ApplyOffUiThread`) moves first. No lock-free Core accessor exists for it; a Core edit is the owner's grant. Not reproduced.
  - **Sweep (F7):** `docs/proof/track-z-channel-cache/sweep.py`, 348 rows over `src/CfdWorkbench.Desktop`. `sectionViews` (`WorkbenchController.cs:239`, key from `Inspection`, value from `session.ProfileAt`) is the open sibling: to fix in track Z2. Every other store row is ruled out with a reason.
- **Class: HARNESS-BLOCKS-THE-UI-THREAD-ON-A-CONTROLLER-TASK (test fidelity).** A check on the harness's UI thread called `.GetAwaiter().GetResult()` on a controller task (`NewFoilAsync`, `ApplyPointCommandAsync`). The suite's UI thread has a `SynchronizationContext`, so the task's continuation waits for the thread that is blocked on it: the run hung with no output (two runs, track Z). The same call passes in a suite without that context, so it reads as safe. Signature: a run that stops after `SCALE_CONTEXT` and prints no `PASS`/`FAIL`.
  - **Control (rung: convention, next rung a lint):** block only through the pumping `Wait(task)` helper. Next control: a check-docs or analyzer rule that flags `.GetAwaiter().GetResult()` and `.Result` on a `WorkbenchController` task in `tests/CfdWorkbench.Desktop.Tests`, outside `Task.Run`.

## 2026-12-08 round - the views regression after the channel key fix (track Z3, docs/proof/track-z-channel-cache section 7)
- **Class: CHECK-WAITS-ON-A-VIEW-NOT-THE-COMMAND (test fidelity).** A check took a derived view's state (the twist point
  count from `CurveFor`) as the sign that a command had finished, then asserted what the command's completion does (the
  selection). Its `finally` chose the undo from a lagging mirror (`Inspection`'s hash). The view used to lag with the
  mirror, so view and completion moved together. Once the cache answered the live session (track Z, Ruling 305), the view
  moved first: the check read the selection too early, skipped its undo, and the next check on the shared window failed
  (a cascade). A product fix that makes a view *fresher* turns this check red, so it reads as a product regression.
  Signature: `Pump(() => <view count> == before + 1)` followed by an assert on a side effect of the command; a cleanup
  guard read from `Inspection`. Measured with an uncommitted probe (head: the 8-point build at `gesture=Busy` before
  `DIRECT-DONE`; base: 4 cache hits with 7 points after the session moved).
  - **Instance fixed (`70342832`):** `ElevationView_DoubleClickOnTwistCurve_AddsPoint` waits for `Gesture == Idle` as well
    as the count; both elevation `finally` guards wait for the gesture to end and compare
    `ActiveSession.CurrentAcceptedId`, not Inspection's hash.
  - **Sweep:** `tests/CfdWorkbench.Desktop.Tests/*.cs` for `Pump` on a channel count and for undo guards read from
    `Inspection`: two guards (`ElevationTests.cs` twist add and dihedral drag), both fixed; no other `Pump` on a count.
  - **Control (rung: convention, next rung a lint):** a check waits on the command's own end (`Gesture == Idle`, the awaited
    task through `Wait(task)`), never on a view of its result. Next control: a check-docs rule that flags an
    `Inspection!.Authored.Binding.SourceHash != ` undo guard in `tests/CfdWorkbench.Desktop.Tests`.

## 2026-12-08 round - the Values result arrays (track AB, docs/proof/track-ab-values-arrays)

- **HEAP-SCRATCH-PER-INNER-EVALUATION, sweep item closed: `Values`' result array in the channel inversion.** `ChannelEvaluator.Dot` (`Placement.cs`) took a fresh `SplineBasis.Values` array (156 B) at each of the 44,213 bisection steps of one estimate. That was 6.897 of the frame estimate's 9.178 MB on track T's free frame. Fix (`3baf2ade`): `SplineBasis.Combine` builds the triangle on the stack and adds the span's degree + 1 terms in index order from +0. `ChannelEvaluator` is its only caller; `Values`, `Evaluate` and `ChannelEvaluations` are unchanged. The estimate falls to 2.281 MB per free frame.
  - **Control (rung: automated check):** `ChannelEvaluator_ValueAndParameter_AllocateNothing`, limit 0 bytes (red `126 channel calls allocated 635008 bytes, limit 0` at `058c9465`). `ChannelEvaluator_ValueAndParameter_SameBitsAsMainDot` holds a copy of main's `Dot` and compares 80,697 etas by `DoubleToInt64Bits` (G6). Two guards: `ChannelEvaluator_PoisonedStack_SameBits` and `ChannelEvaluator_ConcurrentThreads_SameBitsAsSerial`. The second killed the shared-static mutant. The G6 check killed the reused-buffer mutant, whose loop is bounded by the buffer's length, on mixed degrees on one thread.
  - **Sweep:** `Evaluate`'s jet arrays are the remaining instance (1.270 MB per free frame, 55.7 % of the estimate, through `MaxOrdinate` and `IntegrateOrdinate` in `WingEstimates.cs`). Parse (0.722 MB) and the effective planform (0.277 MB) are object graphs, not this shape. Next control (a lead; which jet parts `MaxOrdinate` reads was not checked): an entry point that returns only the parts it reads, red first by the same kind of check, behind a seam on `WingEstimates.cs`.

## 2026-12-08 round - Ruling 307 (owner session, operator check-in)

- **COMMIT-NOT-GATED-ON-ITS-SUBJECT.** A one-line shell chain ran a CLI that made the change a commit message named, then `git add` and `git commit` separated from it by `;`. The CLI failed twice (`coord-decide.py rule next` without `--request`, then `request` without its positional question), and both times the commit still ran. It carried only the prompt-log entry, under the message "docs(rulings): 307 ...". This was caught by reading `git show --stat` before the push, and undone with `git reset --soft HEAD~1` (local, never pushed).
  - **Signature:** a commit whose message names an artifact the commit's stat does not contain. Or a chain `<producer>; ...; git commit` with no `&&` and no `set -e` between the producer and the commit.
  - **Why it survives:** the standing rule gates commits on `check-docs` with `&&`, but nothing gates a commit on the step that produced its subject. The docs gate passed, because the audit entry was valid.
  - **Control (rung: always-loaded practice, not yet automated):** a commit that depends on a producer goes in a script with `set -euo pipefail`, and the producer's output is checked (here `grep` for the ruling heading) before `git add`. `scratchpad/ruling-307.sh` is the shape. **Next control (a lead):** a commit-msg hook that refuses `docs(rulings): NNN` unless `docs/notes/rulings.md` is staged with a `### Ruling NNN` heading.

## 2026-12-08 round - track B, W0 honest and accessible (Rulings 310 D2 and 314, FR-002, FR-004)

- **Class (placeholder id DC-TBD-AI-APPLY-DROPS-OPS): AI apply silently drops approved ops.** The assistant's geometry
  apply took a draft the user approved, applied what its own path could reach, and reported success. A dihedral
  (elevation) op, an op on an eta with no point, and the LockChange op were skipped with no refusal. The commit held
  fewer changes than the approval. Red at `9f2dfbbe`: `AiApply_ThreeOpsOnThreeCurves_EveryOpApplied` "the dihedral op
  was not applied: point cv-2 stayed at 0".
  - **Signature:** an apply loop with `continue` or a silent `default:` over a list of approved operations; a success
    report that does not count the operations it applied against the operations it was given.
  - **Instance fixed:** `AssistantEditPlanner.Plan` (`src/CfdWorkbench.Core/Assistant/AssistantEditPlanner.cs`) is a
    pure function from the base bytes and the draft to the candidate bytes. It is all or nothing: the first op it
    cannot apply refuses the whole edit with a code. `AuthoringSession.CommitAssistantEdit` commits once, on the base
    the user saw. The report says "n of n changes".
  - **Sweep:** `grep -rnE "\.(Operations|Ops)\b" src` at `8a9d224e` finds two readers of an approved op list: the
    planner (`AssistantEditPlanner.cs:45`) and the consent dialog's lock lookup
    (`AssistantConsentPreviewDialog.axaml.cs:419`), which only displays. No other loop applies a list of approved ops.
    The dialog still shows a LockChange op that the planner now refuses (`AI-OP-UNSUPPORTED`): honest, but the user
    learns it at apply, not at consent. That is a W4 follow-up.
  - **Control (rung: automated check):** the `AiPlanner_*` checks (Core) and the `AiApply_*` checks
    (`tests/CfdWorkbench.Desktop.Tests/AssistantApplyHonestTests.cs`, `--wave11-ai`). A mutant that stops after the
    first op (`if (outcomes.Count > 0) break;`) is killed by 3 checks.

- **Class (placeholder id DC-TBD-UIA-NO-NAME-OR-CHILDREN): controls with no UIA name or children.** A screen reader
  saw the activity-rail buttons as "Avalonia.Controls.StackPanel", with no current item, and the notebook phase pill
  with no current phase. In-process automation peers looked right, so in-process checks passed. Only an
  out-of-process UIA client sees what assistive technology sees. A second instance was in the check itself: the
  out-of-process reader stopped at depth 40, and the notebook's pill sits about 41 raw-view levels deep under the dock
  host, so the read was silently short.
  - **Signature:** a `Button` whose content is a panel and that has no `AutomationProperties.Name`; selection or phase
    state shown only by a style class; a tree walk with a silent depth or count cap.
  - **Instance fixed:** the 8 rail buttons carry `AutomationProperties.Name`; the active button and the current phase
    label carry `AutomationProperties.ItemStatus` "current". The reader's caps are 256 levels and 20,000 elements,
    and hitting one prints `UIACAP`, which fails the read.
  - **Sweep:** the rail and the notebook phase strip. Other Desktop controls whose state is only a style class are not
    swept here; the next step is a rule that lists `Classes.Set("active"` call sites without a matching ItemStatus.
  - **Control (rung: automated check):** `UiaOutOfProcess_RailActiveItem_ReportsCurrent_EveryItemNamed` and
    `UiaOutOfProcess_NotebookPhasePill_ReportsCurrent` (`tests/CfdWorkbench.Desktop.Tests/UiaCurrentStateTests.cs`,
    `--uia-probe`) read the tree with UIAutomationClient from a second process. Red at `56f8581a` (rail) and
    `2b6b3094` (pill); a mutant that removes the pill label's ItemStatus is killed.

- **Class (placeholder id DC-TBD-COUNT-READ-AFTER-THE-EVENT, sibling of VIEW-READ-AFTER-A-FIXED-PUMP-WHILE-A-LANDING-HOPS-THE-POOL).**
  A check snapshots an event counter, then waits for the counter to pass the snapshot as the sign that the event
  happened. When the event lands before the snapshot, the wait never ends. The fixed-pump sibling reads too early;
  this one reads too late. Signature: `int n = counter; WaitUntil(() => counter > n)` after a pump that can run the
  event (`LandAboveInput`, `Settle`, `PumpToCompletion`).
  - **Instance:** `SectionStep_CheckingBroadcast_RefusedUndoRedoNoOp` (b) (`SectionEditorTests.cs`, track AC, Ruling
    307) read `published.Broadcasts` after the refused step's `LandAboveInput`. The refused step starts a re-check,
    which can land inside that pump. The coordinator measured it on main with B's merge: 5 of 5 FAIL filtered alone,
    1 of 2 FAIL as `--part=3/3`. On track A's tree it was 1 of 3 FAIL, so it predates track B. B's diff does not touch
    the section-step path.
  - **Probe (uncommitted, 3 runs):** on the passing runs, line 553 saw `broadcasts=6 sameAssessment=True status='Checking
    section geometry.'`. On the failing run it saw `broadcasts=7 sameAssessment=False status='Surfaces no longer
    cross...'`: the re-check had already landed.
  - **Red:** forcing the order (wait for the landing, then take the count) failed 3 of 3 with "Section editor state
    did not settle".
  - **Fix:** the check waits on the landing itself, `!ReferenceEquals(c.Section!.Assessment, before.Assessment)`. The
    refusal restores the old assessment object and the re-check writes a new one, so the condition holds whatever the
    order. Green: 20 of 20 filtered alone; 3 of 3 `--section-editor --part=3/3` (74 PASS, 0 FAIL each).
  - **Sweep:** `grep -nE "\(\) => [^;]*\.[A-Za-z]+ (>|!=) [a-z][A-Za-z]*\)" tests/CfdWorkbench.Desktop.Tests/*.cs` finds
    one other wait on a counter passing a local snapshot: `ControllerSectionTests.cs:622` (`PreviewLandings > landed`).
    It is safe, because it takes the snapshot at :619, before the `PreviewReplace` that causes the landing. The sweep
    covers the `x.Count > local` shape only; a snapshot compared through a helper is not covered.
  - **Control (rung: convention; next rung: a check-docs rule):** wait on the state the event writes, or take the
    snapshot before the action that can cause the event, never after a pump.

## 2026-12-09 round - round 2 joins (owner session claude-nextwaves-owner, plan next-waves-windows-guided-openfoam)

- **Class (placeholder id DC-TBD-JOIN-ONLY-GUARD): a guard that only the join runs.** A track reports "ready" on its
  targeted evidence: the suites it touched, the harnesses it ran, check-docs. Some guards run only inside the join's
  full ring or its final step. A track never sees them fail, so the join turns red after a ~7 minute ring in a quiet
  window, and the fix happens on the merged tree. Five instances in two rounds:
  1. Round 1, B: the Desktop startup `SelfLaunchTests` scan (raw `Environment.ProcessPath`).
  2. Round 1, B: `verify-portable-text-io.py` (step 8, `run-verify-gates`).
  3. Round 1, A: an un-run suite flag (`--views`), where a removed handler still had a passing check.
  4. Round 2, D: `SelfLaunchTests`' cwd-relative fixture scan over `GuidedScenarioTests.cs` (fixed on main at `f9c761a2`).
  5. Round 2, D: `verify-portable-text-io.py` over `tools/check-guided-spec-ids.py` (fixed on main at `f196238b`).
  - **Signature:** a join log with `TESTS-RED` or `run-verify-gates: ... FAILED` on a branch whose track reported
    green; the failing line names a scan or gate the track's report does not list.
  - **Why it survives:** after round 1 the control was a sentence in every brief ("before ready, run --theme-evidence
    and run-verify-gates"). D's brief carried it, and D's report said it had not run them. A rule in a brief is a
    memoir (CI6); a track under budget pressure drops the step that has no artifact to quote.
  - **Control (rung: automated check, at the track boundary):** `tools/track-ready.sh` runs, in one command:
    - the Release build;
    - the Desktop startup self-checks (`--theme-evidence`);
    - check-docs;
    - `run-verify-gates.py`.

    It prints `TRACK-READY ok <sha>`. Every brief now requires that line, quoted, and the coordinator joins only a
    branch whose head SHA matches a quoted `TRACK-READY ok` line.

    **Observed failing on the un-fixed tree:** at `be701a67` (D's merge before both fixes) it prints:
    - `FAIL desktop-startup` (the cwd-relative scan names `GuidedScenarioTests.cs`);
    - `FAIL verify-gates` (`verify-portable-text-io.py`);
    - `TRACK-READY FAIL be701a67`.

    At `0ff7531c` it prints `TRACK-READY ok`.

    The PASS-name diff against main's ring log for each touched suite stays a brief rule (instance 3). An upgrade
    trigger: a third un-run-suite instance moves it into the script.

## 2026-12-09 round - forensic review rev2 after the host reboot (owner session, plan next-waves-windows-guided-openfoam)

- **Class (placeholder id DC-TBD-CI-ONLY-GUARD): a guard that only CI runs.** This is the mirror of
  DC-TBD-JOIN-ONLY-GUARD, one ring further out. The CI `docs` job ran `tools/check-windows-only.py` as its own step.
  Neither `check-docs.py` nor `track-ready.sh` nor the join ran it. Track C2 added a comment naming the removed
  platform (`SolverSetupSelectorTests.cs:51`). Every local gate passed, and so did the join. Main then stayed red in
  CI for three pushes (runs 48235867221, 48236269263, 48249604121; 05:25Z-07:22Z on 2026-12-09). Nobody read the
  push's CI result before the next join.
  - **Signature:** a CI step that runs a repository script directly, where that script is not invoked by
    `check-docs.py`, so no commit gate and no `TRACK-READY` line covers it.
  - **Sweep:** the CI `docs` job runs three steps: `check-docs.py`, `readiness-ring.sh --self-test` and
    `check-windows-only.py`. The windows-only scan was outside every local gate. The readiness-ring self-test is bash,
    and its script has not changed since Ruling 297. It is recorded as the residual instance, with an upgrade trigger:
    its first CI-only failure moves it in.
  - **Control (rung: automated check, at every commit gate):** `check-docs.py` now runs `check-windows-only.py`, and
    the duplicate CI step is removed, so CI still runs it once, through check-docs.
    **Observed:** with the old comment restored, check-docs exits 1 (`MACOS ...SolverSetupSelectorTests.cs:51`). With
    it fixed, check-docs exits 0 (`windows-only scan: 0 unlisted`).
  - **Second half (process):** the push step of the loop reads the push's CI conclusion before the next join. A red
    main is a stop for the next join. This is recorded in the plan's join mechanics.
  - **Second instance (same class, a different axis: the interpreter, 2026-12-09 ~15:00).**
    - **What happened:** `tools/check-live-regions.py:79` (track E5) called `Path.read_text(newline=...)`, which exists
      only from Python 3.13. Local gates run Python 3.14, so check-docs, `TRACK-READY` and two join rings all passed.
      CI's `docs` job runs Python 3.12 (`tests.yml`), and main went red there (runs 48424659698, 48424803682).
    - **How it was caught:** the join script's CI gate caught it before the next join.
    - **Fix:** `open(..., newline="\n")`. Observed under WSL Ubuntu's Python 3.12.3: the old line exits 1
      (`TypeError: Path.read_text() got an unexpected keyword argument 'newline'`), the fix exits 0.
    - **Sweep:** no other `read_text(... newline` in the repository's Python.
    - **Residual (closed 2026-12-10, Ruling 327 D3):** `.python-version` pins one interpreter (3.15.3) for CI's
      setup-python and the local gates. `check-docs.py` fails under any other version (`PYTHON-PIN`; observed under
      3.14.7: exit 1 with the remedy), and `tools/ensure-python.sh` installs the pin when it is missing (SHA-256 against
      python.org's published sums).
- **Instance (class "a count read after the event", round 1 class 2): `Controller_Promote_SelectedEverywhereAndRenumbered`.**
  The E3 join's ring failed it once with "Undo left a view on four stations". It passed 5 of 5 alone and in 2 of 2
  full `--plan-canvas` runs.
  - **Cause:** `PlanCanvasStationTests.cs:406` waited for the controller's station count. The next line read the
    browser list and the side chips, which project after the model. Under ring co-load, the views had not landed yet.
  - **Fix:** a second wait on the views themselves, the same rule as the round 1 fix (729f98cf).
  - **Sweep:** no other model-count wait in the Desktop tests is followed directly by a view read.
  - The same join also hit `View3d_CubeFaceClick_*` once (FR-034, a known flake): 3 of 3 alone, and the full
    `--views` suite was green.

## 2026-12-09 round - track E6, the live-region race the E5 join measured (track-e6-live-region-finish, Ruling 319)

- **Instance (class "a count read after the event", and the live-region class of Ruling 318):
  `UiaOutOfProcess_LiveRegion_AskAnswerText_FocusMovedAway`.** The E5 join's ring failed it ("AskAnswerText reached the
  reader by silent, not by announcer"), and the owner measured 1 failure in 3 runs alone. The listener heard only
  `LiveRegionAnnouncer 'Waiting for the model.'`. Two causes, each made deterministic and committed red (4ab6d29a):
  - **Cause 1 (the check, a count read after the event):** the loopback answer could arrive inside the Send click's
    idle wait, before the check moved focus to the rail. The answer then took focus (measured: `focused=AskAnswerText`),
    so focus read it, and the user moved after. The check read focus only at the end and heard no focus events, so it
    said "silent". Fix: the out-of-process listener now also subscribes to focus changes (`AddFocusChangedEventHandler`),
    and a focus event on the element counts as "focus". `FocusMovedAway` holds its reply 2.5 s
    (`qa-grounded-slow.json`) and requires that the answer has not arrived when the user moves. `AnswerThenMove` is the
    other order, and it must read "focus".
  - **Cause 2 (the product, the owner's reading, Verified):** the announcer skipped a shown live text when it had an
    automation peer, on the belief that Avalonia raises LiveRegionChanged when a peer exists. Avalonia raises it only
    from a UIA node, which exists only for an element a client reached; a peer can exist without one.
    `GuidedStateText_PeerWithoutNode` makes the peer before the trigger, and the second text was never read. Fix: the
    decision reads the node, not the peer (the peer's `PropertyChanged` holds `AutomationNode.OnPeerPropertyChanged`,
    measured), when the text changes. The flush then checks that the peer's name is the text (the status strip sets its
    name after its text). When the node cannot be read, every text is echoed.
  - **Signature:** a check that takes its verdict from the final state, when the event under test can happen and be
    undone inside the flow. Or a product rule that infers "the framework raised it" from a proxy (a peer) for the real
    condition (a node).
  - **Sweep:** every row in `LiveRegionUiaTests.cs` now hears focus events. `AskWithheldText` has the same focus remedy,
    and it has no move after the answer, so its final-state focus is the event. The only other `FromElement` in Desktop
    (`NavToggleButton.cs:23`) raises a toggle change through an existing peer; it does not decide whether a text is read.
  - **Control (rung: automated check, in the `--uia-probe` suite):** the three rows above, plus a read-twice guard in
    `RequireReaches`: a text that raised its own LiveRegionChanged and was also echoed fails. So if a later Avalonia
    hides the node from the probe, `StatusText` and `FindSentence` turn red instead of being read twice in silence.
    **Observed:** red 4ab6d29a (`FAIL ... GuidedStateText_PeerWithoutNode ... no announcer carried 'The provider is
    limiting requests. ...'` and `FAIL ... AnswerThenMove ... reached the reader by silent, not by focus`); green
    in the commit that adds this entry, with the four race rows run alone 10 times in Release: 40 of 40 (FocusMovedAway 10 of 10).

## 2026-12-10 round - FR-057, the structured 3D wing mesher (Ruling 327 D2, docs/proof/fr057-structured-wing)

- **A producer's test measured a proxy of the consumer's gate (MESH-GATE-PROXY).** The mesher's own test checked
  checkMesh's definitions (non-orthogonality, face tets, aspect, weights), and the first live run passed checkMesh and
  failed the gate's layer rule R3: expansion p95 1.2309 against 1.2, and 274 tip and TE faces under 10 layers.
  - **Signature:** a generator's test re-states the gate's limits in its own code, or checks a neighbouring set of limits,
    instead of calling the gate's measurement.
  - **Sweep:** the other mesh routes. `SectionCaseTests.cs` and `MeshRouteRuling315Tests.cs` already call
    `PolyMeshProbe.MeasureWallLayers`. The structured test checked skewness nowhere either (checkMesh fails above 4, and
    one setting today reached 4.33).
  - **Control (rung: automated check):** `StructuredWingMesh_Example_PassesCheckMeshGeometryLimits_OpenFoamDefinitions`
    now calls `PolyMeshProbe.MeasureWallLayers` through a new in-memory overload, against `MeshGateEvaluator`'s own
    constants (10+ layers on 100 %, 20+ on 95 %, p95 <= 1.2, every region), and adds OpenFOAM's face skewness.
    **Observed:** the same probe, ported into the session prototype, gave 274 under 10 and p95 1.2309 on the mesh before
    e0922959, matching the live gate's numbers. It gives 0 and 1.181 after. The live run then passed R1-R5.
- **A label formatted without one of its preconditions (LABEL-PRECONDITION).** `FormatConvergedLabel` read the
  residuals and "outputs complete", but not the run's post-solve mesh gate (y+). A run whose y+ failed the gate still
  read "Converged" (FR-062).
  - **Signature:** a claim's formatter takes some of the evidence its claim rests on, and its callers hold the rest.
  - **Sweep:** the other `Format*Label` methods (`FormatRunSampleLabel`, `FormatVortexCoreLabel`,
    `FormatSeparationLabel`, `FormatRecentLabel`) describe evidence and make no verification claim. `cfd-run harvest`
    measures no mesh, and now prints no label.
  - **Control (rung: type plus automated checks):** the mesh gate is a required parameter, so no caller can omit it, and
    there are checks at three layers (`StateMachine_ElevenStates_And_DrF21_ThreePartCriterion`,
    `Pipeline_CancelEscalation_OrphanScan_And_ValidatedCheckpointResume`, the CLI harvest check).
    **Observed:** red, `actual Converged: residuals <= 4.0e-04 ...` over a failed gate; green in 463867a4.
- **A hard switch between neighbouring mesh lines tilts thin cells (MESH-SWITCH-TILT).** Today's instances:
  - a `max()` on the wake's first height;
  - nodes placed at the curve parameter instead of arc length (layer steps 1.27 through the bend);
  - a fan of M triangles around the sharp TE point, slivers a few microns wide. With a wider TE spacing, the outer
    triangle's centre sat a sixth of the spacing along its face (85 degrees).

  Two lines a few microns apart that change by different factors put the cell centre beside its face.
  - **Signature:** `max`, `min`, an integer count, or a branch inside a per-line or per-station mesh formula. Or a
    degenerate point split into several cells.
  - **Control (rung: automated check):** the structured test above (non-orthogonality <= 70, face tets 0, skewness <= 4,
    and R3 by the probe). Smooth forms (a soft 4-norm, an eased ramp) and one merged TE-fan prism replace the switches.
    The class is controlled by measurement, not by a lint: no regex tells a harmful `max` from a harmless one.
- **A helper returned a plausible wrong answer that its only caller tolerated.** `Neighbour(c, 0)` for a core cell
  above the wall row returned the C cell, not K(t, m-1). Only the split level read it, and the levels matched.
  - **Control:** the fix, and `FaceBuilder.Finish`'s open-face check. A level mismatch there throws `CFD-MESH-OPEN`, not a
    silent wrong mesh. There is no separate check: the defect has no observable effect while the levels agree.
- **Session process (CT27 recurrence, interactive surface).**
  - Three inline `wsl.exe ... bash -c` probes ran in this session. They were read-only process checks.
  - Two shell commands began with a stray `python -`. That turned the rest of the line into Python's stdin: once as a
    heredoc warning, and once as a 120 s block. Nothing after it ran.

  The committed-file gate (`check-wsl-inline.py`) cannot see interactive commands, and the heredoc hook does not match
  `python -`. These stay with the always-loaded CT27 rule and the session profiler's count. Recorded, not newly
  controlled.
- **A stop rule weaker than the rule that judges the result (STOP-RULE-WEAKER-THAN-CRITERION).** simpleFoam stopped on
  SIMPLE `residualControl` (every initial residual 1e-5). The harvester judges three parts: the residual drop, the Cl and
  Cd window half-bands, and turbulence bounding. The 3D wing met the residuals at iteration 453 with Cl still rising
  (half-band 0.00138 against 0.001) and ended `CompletedResidualNotMet` after 76 min (FR-066). The 2D case passed
  only because its forces settled first.
  - **Signature:** a solver's stopping condition and the verdict on its output are defined in two places, and the
    stopping one is a subset of the verdict.
  - **Sweep:** the SU2 emitter stops on `CONV_RESIDUAL_MINVAL` alone (FR-067; no live SU2 path yet). The 2D case shares
    the OpenFOAM emitter and takes the fix.
  - **Control (rung: automated check):** `BuildStopRule` derives the stop rule from the case model's own window and
    caps, and `OpenFoamEmitter_DeterministicAndStrictTypesAllowed` asserts it, number by number. **Observed:** red on
    the committed emitter (`Expected False; actual True`, the residualControl check), green after.
  - **Lint-list parity (security review of FR-066, condition):** the context-free `TYPES_ALLOWED` was kept by hand in
    three places (lint, emitter, emitter test). `SolverLauncher_M4_LintTypesAllowed_EqualsEmitterTypesAllowed` now
    parses the lint's set and requires it equal to `OpenFoamCaseEmitter.TypesAllowed`. **Observed:** red with
    `average` dropped from the lint (`emitter-only average`), green restored.
  - A third stray `py -3.15 -` led one command later in the round. Its stdin was /dev/null, so it cost nothing; the
    CT27 recurrence count rises to three for the session.
  - **A local commit before its ring (e0922959).** The full ring was deferred while the solve held the CLI binaries, so
    the mesher commit carried two rule breaks the ring caught later: `Math.PI / 180.0` twice in `StructuredWingMesh.cs`
    (the single-site radians rule) and the unclassified `Placement.PlacedSections` and `Placement.TipOf` (C2). All are fixed in the FR-066
    commit. The existing order, ring before push, held: nothing reached origin. No new control; the ring is the gate.

## 2026-12-11 round - FR-068 and FR-069, the wing's y+ at the tip edge (docs/proof/fr057-structured-wing)

- **A failure located by a rounded coordinate (LOCATION-BY-ROUNDING).** The y+ peak's face centres printed as
  y = 0.44999 with the tip at 0.45, and were recorded as "on the tip cap". They are on the wing's last 20 um strip. The
  wrong place gave the wrong constraint (the cap's aspect ratio), and a 20-setting survey could not satisfy it.
  - **Signature:** a defect's location is read from a printed coordinate whose rounding is as coarse as the feature, and
    the remedy is chosen from that location.
  - **Sweep:** the FR-057 round's other locations came from cell column indices (C or K, t, m), which are exact.
  - **Control (rung: automated check):** the mesher test's `TipEdgeFirstCell` separates cap, tip-edge and inboard faces by
    topology (a cap face has every node on the tip station), and holds each to its own first-cell height.
    **Observed:** red on 6e0b921d (2.805 um at the tip edge), green after, with the cap unchanged.
- **An identity that leaves out the producer's version (IDENTITY-WITHOUT-GENERATOR).** `meshHash` covered the mesh
  settings but not the mesher. The FR-068 change would have given two different meshes one hash, and the results view
  subtracts runs sample by sample on that hash. Both meshes have 38 899 wing faces, so the count guard would not have
  caught it.
  - **Signature:** a content key built from a generator's inputs only, used to claim that two outputs are the same.
  - **Sweep:** the section C-grid, Gmsh, cfMesh and snappy templates have the same gap (FR-070).
  - **Control (rung: automated check):** `StructuredWingMesh.Revision` is in the mesh manifest, and the emitter check
    refuses the hash from before it. **Observed:** red with the old hash, green after. The bump itself is a rule on the
    constant, not a check, and it was missed the same day: runs 47d0be24 and 78ea94dc carry one hash for two meshes
    (4 827 378 and 4 828 552 cells). Both were development runs before the commit; only the second mesh is revision 2 (FR-070).
- **LABEL-PRECONDITION again: a pass that is not the pass the label needs.** The 2026-12-10 fix made the mesh gate a
  required argument, but `Passed` is also true for the pre-solve screen, which has not judged y+. A resumed run keeps that
  screen, so it read "Converged" with y+ unmeasured, and a test asserted it. The results table's CL, CD and CM rows also
  read "Converged" from the residuals alone (CFD lens review of FR-068).
  - **Signature:** a verdict record with a qualifier (`IsScreenOnly`) whose readers test only the verdict.
  - **Sweep:** every reader of `MeshGate.Passed`: the label formatter and `CfdSectionReferences.IsComparable` are fixed;
    the pipeline's own screen step and the Run area's banner read both fields already.
  - **Control (rung: automated checks):** `StateMachine_ElevenStates_And_DrF21_ThreePartCriterion`,
    `Pipeline_CancelEscalation_OrphanScan_And_ValidatedCheckpointResume` and
    `ResultsService_UnifiesLocalVlmAndCfd_NoCrossTierAveraging`. **Observed:** each red on the old rule, green after.
- **A stale binary's PASS (session process).** A filter run after a failed build printed PASS from the previous build. It
  was seen because the compile error was printed beside it, and the run was repeated with the test behind the build's
  exit status. `run-tests.sh` already stops on a failed build; this was an ad-hoc command.
- **A local change moved what it was not meant to touch, and the check was a maximum (LOCAL-CHANGE-FAR-EFFECT).** The first
  tip-edge layer (run 47d0be24) kept the layer stack's height, but its last cell grew by 7 %, and the outer cells are
  graded from that cell. Nodes 0.4 m above the wing slid 7.5 mm over the 8 mm ease. Every gate limit held: the maximum
  non-orthogonality stayed 68.12, and only the average moved (7.85 to 8.55). The pressure residual then stalled at 4e-5
  against the stop rule's 1e-5, so the run could not end by itself.
  - **Signature:** a mesh edit meant to be local changes a value that seeds a downstream distribution, and the quality test
    reads only whole-mesh extremes set somewhere else.
  - **Sweep:** the other station-dependent inputs to a line (`hFirst` on the wake and past the tip) decay to zero at the far
    point and are fixed stations apart by the far-point rule; the morph eases over 0.5 m. No other input re-seeds the outer
    grading.
  - **Control (rung: automated check):** `OuterTipTilt` in the structured mesh test: spanwise faces within 10 mm of the tip
    and over 0.1 m from the wing tilt at most 15 degrees (a regression tripwire, not a sourced limit). **Observed:** red at
    58.3, green at 12.2. The live rerun confirmed the remedy: pressure residual 6.4e-6 at iteration 500 against 4.2e-5. The
    place and the fix are verified; that the displaced outer nodes act through their tilt is inferred.
  - **Method worth keeping:** the residual field (`solverInfo`'s `writeResidualFields`) on a short restart named the cells in
    one step; the solver log only said "pressure".

## 2026-12-11 round - the 3D wing's sensitivity runs (FR-063, FR-064)

- **BIN-EDGE-QUANTIZATION: comparing binned totals across two discretisations.** The first span-load tool put each wall face
  in a band by its centre. The tip spacing run places its 2.4 mm strips differently, so whole strips crossed the band edge:
  the outer 1 % of the span read +17 % lift and the outer 5 % -1.8 %, while total Cl agreed to five digits.
  - **Signature:** a quantity summed over cells into fixed bins and compared between meshes whose cells straddle the bin edges at
    different places; the totals agree and the bins do not.
  - **Sweep:** `strip-loads.py` is the only binned comparison; the harvester's y+ p95 is a weighted quantile over all faces,
    not bins.
  - **Control (rung: proof-script check):** the script spreads each strip's load over its width, reads the cumulative load at
    the exact band edge, and fails (exit 1) when its strips do not tile the span or its totals miss the solver's by 0.1 %.
    **Observed:** the tip run's outer-1 % change went from +17.3 % to +0.18 %; its first tiling check failed on 8-digit print
    precision (0.17 um over 217 strips), now judged against 5 % of the last strip's width.
- **A sensitivity named by a setting that does not pass the gate.** FR-064 asked for 24 core cells; that mesh fails R1
  (non-orthogonality 72.1) beyond the tip. Surveyed before the solve, so no run was spent; the run used 22 cells with two
  more settings and says so. **Prevent:** a backlog row that names a mesh setting is surveyed with the gate's limits
  before the row is written (a minute of `OpenFoamQuality.Measure`), not after.
- **FINGERPRINT-OVER-SHAPE: a pin over a type's printed text, not over its values.** The 2D recipe's pin hashes
  `MeshSettings.ToString()`. Adding the structured mesher's `Study` field (null on every section) changed that text, and the
  pin failed with the recipe's values unchanged. It failed closed, which is right, but the fix it asked for (bump the recipe)
  would have detached the 2D XFOIL reference from runs whose case is identical.
  - **Sweep:** `RecipeFingerprint` is the only pin over a record's `ToString`; the mesh and case hashes list their fields
    (`MeshManifest`) and add a study value only when set.
  - **Control (rung: automated check):** the check asserts the section's `Study` is null and drops the null field, and the old
    pinned fingerprint still matches, which proves the emitted recipe is byte-identical.

## 2026-12-11 round - FR-074, the 3D wing mesh refined as a whole (docs/proof/fr057-structured-wing)

- **REMAINDER-ON-ONE-ELEMENT: a quantised remainder absorbed by one element.** The structured wing mesh passed the gate at
  its own sizes and failed it at every uniform refinement from 1.1 to 1.32 (non-orthogonality 75-89, aspect ratio 1052-1299,
  an IndexOutOfRangeException at 1.1). Five rules cut a continuous length into whole steps and gave the leftover to one element,
  whose size then jumped when an input moved a little; the baseline passed by where its remainders happened to land.
  - **Signature:** `ceil`/`round` or a "last one takes the rest" step whose leftover share is unbounded relative to a step, or
    a sum that stops at the last whole element before a fixed point.
  - **Sweep (all in `StructuredWingMesh`):** `BeyondStations` folded the rest into the last step (up to 1.5 steps; 0.146 m
    against 0.114 m); the station sets closed the tip's coarse group at half a step (outlet aspect up to 2 x 600); `TipSeams`
    left the seam gap beside the pole at any share of a spacing (0.04 to 0.49 mm of 0.6-0.7 mm); `FarField.Target`'s arc stopped
    at the last wall node ahead of Xc (far points jumped 3 cm between stations 2.4 mm apart); `ChordFractions`' last target
    rounded one ulp past its table. `WingStations` (an even split) and `WakeStations` (scaled to the outlet) were checked and
    have no such remainder.
  - **Control (rung: automated check + survey before any solve):** `ChordFractions` and `BeyondStations` are checked for every
    refinement from 1.00 to 1.40 (both red on the old code); the gate's in-process measures (`OpenFoamQuality.Measure`, the
    wall-layer probe) run on the study levels r = 1.15 and 1.3225 in the Core suite (11 and 17 s, 6.7 GB peak; at those levels
    the old rules gave non-orthogonality 75.3 and 76.6), and each level's live run passes the gate itself.
- **A mesh tuned at one size, studied at another.** `CoreCells` and the far beyond-tip step were each set by measuring one
  mesh; scaled by r they no longer met the measurement that set them (a scaled core count left 26 cap faces under 10 layers;
  the TE fan's last core cell went past aspect 1000 at 1.32). **Prevent:** a mesher knob that was tuned by measurement is either derived
  from the quantity it was tuned against (the core count from the first layer, the far beyond-tip step from the core count)
  or listed in `Options.Refined`'s doc as a shape setting that stays, and `Refined` is surveyed at every level it is used at.
- **WHOLE-FILE-STRING: a file that grows with the mesh read whole into one string.** The first 11.6 M-cell study run
  passed checkMesh and then threw (OverflowException in `StringBuilder.ToString`) when the gate read `constant/polyMesh/faces`
  (1.23 GB) into a string: .NET ends a string at about 1.07 G characters. Every mesh test was 5 M cells or fewer, so the
  limit was never met.
  - **Signature:** `ReadToEnd`/`ReadAllText`/`ReadAllBytes` on a file whose size scales with the cell count.
  - **Sweep:** the five polyMesh files (gate), `PatchArea`'s own regex parsers (a second parser of the same files),
    `HasValidFoamHeader` (each whole field file, U about 0.5 G characters at 11.6 M cells: it would fail near 24 M), the
    determinant field (148 MB at 11.6 M; under the limit to about 80 M cells, kept), the history, the manifest and the surface
    samples (they grow with iterations or wing faces, not cells).
  - **Control (rung: automated check + the real file):** the run substrate streams the files (64 K chunks) through
    `PolyMeshProbe.Read`, the one parser the text API also uses, and `PatchArea` reads its result; a check feeds a plate
    7 characters at a time, with comments that hold a count and a '(', and requires the same arrays, the layer count and the
    area (red with a reader that stops after its first chunk, while the whole-string checks stayed green). **Observed:** the 11.6 M-cell mesh reads in 10 s at a 3.3 GB peak (10+ layers 100 %, 20+ 99.98 %,
    p95 1.1420, the in-process check's value). `HasValidFoamHeader` reads 4 K characters.
- **BAND-NOT-LIMIT: a stop rule that measures oscillation, read as distance to the limit.** The first fine and medium study
  runs were labelled Converged with Cl half-bands of 1.5e-5 and 5.8e-5 under a 1e-4 cap, and their window means were still
  creeping: about 4.4e-5 and 6e-5 of Cl still to come, as large as the 1.2e-4 difference between the two grids the study
  measures. OpenFOAM's `average` condition compares the current value with the window mean, so it passes any creep slower
  than its tolerance per half-window; the two runs also stopped at different iterations (1491 and 936), so their leftover
  errors differ. The difference between two such runs is not the grid effect.
  - **Signature:** a convergence verdict from the spread within one window (half-band, max - min, |value - mean|), with no
    comparison of consecutive window means; or two runs compared when each stopped where its own rule happened to fire.
  - **Sweep:** the product's stop rule and criterion (`CfdOutputHarvester`, the controlDict `runTimeControl`): same class,
    FR-075; the FR-063/FR-064 sensitivity runs (differences of 0.01-0.44 %, compared at equal iterations by the CFD lens, so
    their stop points match); the 2D section case (6000 iterations, the same rule: under FR-075).
  - **Control (rung: the study's own script):** `gci.py` estimates each level's creep still to come from a geometric fit to
    three consecutive window means and refuses to report a grid uncertainty when it exceeds a tenth of the fine-medium
    difference; the study's levels run at bands 3e-6 and 6e-7 up to 4000 iterations (`--max-iterations`). The product
    control is FR-075.
- **LIMIT-LEFT-BEHIND: one limit raised, the limit beside it not.** `--max-iterations 4000` was added for the study while the
  parallel solve kept its 8 h wall-clock cap. At 11.6 M cells an iteration takes 10.3 s, so the cap held 2 800 of the 4 000.
  The fine run met its stop rule at iteration 2787 (28 780 s on the solver's clock) and was stopped while it shut down; the
  record said "Solver exited with code -1.", which reads as a crash, and the finished fields were neither rebuilt nor harvested.
  - **Signature:** two bounds on one loop (count and time, rows and bytes) and a change or a bigger input that moves one; a
    failure text built from the exit code when the result also carries `TimedOut` or `Cancelled`.
  - **Sweep:** the other steps of a case share the 30-minute default: at 11.6 M cells decomposePar took 6.4 min and the whole
    mesh stage under 10, so they have room; `SolverLauncher` already names its own 60 s limit. The mesh step's failure text
    was not changed.
  - **Control (rung: automated check):** the cap is 24 h (4000 iterations at 10.3 s are 11.5 h), and a pipeline check
    requires a timed-out solve to say so with its hours (red before: "Solver exited with code -1."). Nothing ties the
    cap to the cell count and the iteration limit; scaled linearly, a mesh past about 24 M cells at 4000 iterations would pass it.
- **EXIT-STATUS-OF-ANOTHER-COMMAND: `echo "$(date) ... exit $?"`.** The study's chain script logged "exit 0" for the failed run
  and for its failed span loads: the command substitution runs first, so `$?` was `date`'s. **Prevent:** `rc=$?` on the
  line after the command, then the message. The script is scratch; `tools/` and `docs/proof/` were searched for the shape.
- **FORMAL-ORDER-ASSUMED: an uncertainty computed at an order the schemes do not all have.** The grid study's first text gave Cd
  "+/- 3.7 %" from "the scheme's formal order of about 2". The case's own `fvSchemes` advects nuTilda with first-order upwind,
  and at order 1 the same rule gives 7.9 %. The CFD lens found it in review.
  - **Signature:** a formal order written as a property of "the scheme" with no `divSchemes` entry cited; one uncertainty figure
    where the equations have different orders.
  - **Sweep:** `docs/`, `src/` searched for "formal order", "second order" and "observed order": the other studies (`spike-04`, `sfv`)
    report an observed order or refuse a GCI; only this study turns an assumed order into a number.
  - **Control (rung: the study's own script):** `gci.py` prints the order-1 band beside every result that falls back on order 2.
- **BAND-NOT-LIMIT, follow-up.** The creep estimate that replaced the half-band also reads low: by 2.5 times on the medium level and
  1.2 times on the fine one, against where those levels went when solved further. It is a detector of creep, not a bound; FR-075 now
  asks for a margin.
- **BAND-NOT-LIMIT, closed in the product (FR-075, 2026-12-13).** The criterion now estimates the drift still to come and the stop rule
  waits for it. The first version of that estimate had the same fault one level up: it read the steps between window means at one
  point, and near the turn of an overshoot those steps are small too.
  - **Signature:** a settling test evaluated at a single moment, paired with a stop rule that fires where the signal crosses its own
    mean; a test of it that uses only monotone histories.
  - **Sweep:** `EvaluateResiduals` is the only place that decides convergence (`ResultsService`, `CfdRunVerb` and the Run area read its
    record); `gci.py` reads one estimate on histories solved far past their stop, and is left as it is. The SU2 emitter still
    stops on residuals alone, and has no live path (FR-067).
  - **Control (rung: automated check):** `Criterion_ForcesStillDrifting_NotMet_SettledOnesMet` stops a synthetic overshoot where the
    emitted rule would and requires a refusal 13 caps out (red with one estimate); `Harvester_Fr074History_...` does it on a real history.
- **RATE-FROM-NEIGHBOURS: a false-accept rate counted over adjacent iterations.** The first text of FR-075 gave "0.01 %, 2 of 16,100" from
  every iteration of four histories, one of which repeated another. The two accepts were iterations 850 and 851 of one run, so the
  sample was three histories of one wing, not 16,100 trials. Its stop points also left out the residual conditions of the same rule.
  - **Signature:** a percentage whose denominator is time steps, rows or pixels of a few runs; a replay of a rule that drops one of its
    conditions.
  - **Sweep:** the FR-075 comments, design text and backlog row were rewritten with the number of histories; `docs/proof` and
    `docs/design` were searched: their other percentages are shares of a mesh's faces, not rates over samples.
  - **Control (rung: review):** the CFD lens re-ran the scripts. Nothing automated catches this class.

## 2026-12-13 round - the 3D wing from the app (docs/proof/w6f-wing-from-product)

- **GUARD-ON-MOST-PATHS: a question put on the known ways out, not on the exit.** Leaving the foil during a CFD run was guarded at close, new,
  example and open; Accept IDs reaches the same `Adopt` and had no guard, so the run would have solved on for hours with nowhere to
  record. The unsaved-changes question had the same hole before.
  - **Signature:** a precondition repeated at each caller of one state change; a new caller compiles without it.
  - **Sweep:** every caller of `Adopt`, `CloseFoil` and `Dispose` in `WorkbenchController` was read: Accept IDs was the only one unasked.
  - **Control (rung: automated check):** `RunFromProduct_AcceptIdsWhileRunning_AsksFirst` (red without the guard), and the state change
    itself now cancels the runs, so a missed path costs the run but leaves no solver behind.
- **CANCEL-AS-EXCEPTION: an in-process step reports a cancel by throwing where its siblings return a result.** Every solver app is a process, and a
  killed one comes back as a cancelled result, which the pipeline records. The structured mesh is built in this process, so Cancel
  threw past the pipeline and the run left no record. Nobody saw it while only tests and the command line used that mesher.
  - **Signature:** `OperationCanceledException` reaching a caller that branches on a `Cancelled` field; a test stub that throws on cancel.
  - **Sweep:** `ICfdRunSubstrate.ExecuteStepAsync` is the one place the steps return through, and now turns it into the result for all.
  - **Control (rung: automated check):** `CfdSubstrate_MeshStep_Structured_CancelWhileBuilding_IsACancelledStep`, and the live check
    cancels a real 16-rank solve.
- **REFERENCE-RUN-OUTDATED: an acceptance limit taken from a run the product can no longer make.** The live check compared the app's wing run with
  78ea94dc, an older mesh revision under an older stop rule, within 1 %. The known offset was 0.4 %, and doubling the far field moves
  Cl by 0.06 %, so the limit would have passed a wrong domain.
  - **Signature:** a reference constant with no mesh revision or stop rule beside it; a limit borrowed from another question.
  - **Sweep:** `CfdSectionReferences` keys its reference on the case recipe (CFD lens C2), so it fails closed; no other live check holds one.
  - **Control (rung: review):** the CFD lens found it and set the limits before the run ended. The check now names the run, its mesh and
    why the limits are what they are.
- **LIMIT-SHOWN-NOT-APPLIED: a card that prints a limit the gate dropped.** Ruling 315 made the cell determinant report-only; the mesh card still said
  "limit >= 0.001" beside "Passed", and printed every wing mesh's 1e-10 as 0.000.
  - **Signature:** a threshold typed into display text instead of read from the gate.
  - **Sweep:** the card's other three limits (70 degrees, 4, 20) match `MeshGateEvaluator`'s constants today; they are still typed.
  - **Control (rung: automated check):** `RunArea_MeshCard_DeterminantIsNotALimit_ListNamesTheCase`.

## 2026-12-13 round - the 3D wing's speed range (FR-077, docs/proof/fr077-speed-range)

- **ONE-EXAMPLE-GATE: a general builder proven on one input that hides its assumptions.** The structured wing mesher's checks and every live run used
  the example wing, whose chord is 120 mm from root to tip. Lengths past the tip were fixed in metres for that chord, so an 80 mm tip gave an
  aspect ratio of 2426 (limit 1000) and failed the gate. Nothing said so until a tapered wing was tried for another reason.
  - **Signature:** a constant in metres (or a count tuned to one size) in code that takes any size; a test suite with one fixture whose
    parameters are equal where the general case has them different.
  - **Sweep:** the mesher's options were read for lengths in metres: the past-tip layer cap and largest step now follow the tip chord. The
    chordwise and trailing-edge spacings and the core cell count were chords or counts that had the same fault, and follow the wing too.
    The section meshers (`SectionCase`, `GmshCase`) were not re-tested on other chords.
  - **Control (rung: automated check):** `StructuredWingMesh_SweptTaperedDihedral_...`, `..._LongRoot_...` and `..._ThinSection_...` hold three other wings
    to the same limits. They sample the range and do not prove it: 4 of 32 random wings still fail (FR-083).
- **FIXTURE-PRODUCT-REFUSES: a test input the product would never accept.** The survey's wings, and the first version of the three checks above, tapered in a
  straight line from the root. That is a kink on the mirror plane, and the product refuses it (`DSL-LOCK`). The mesher is called below that check, so
  all of it ran, and "28 of 32 wings pass" was reported for shapes nobody can run. A live run through the product's own path was refused at once. On
  corrected wings the count is the same, 28 of 32, and the same four fail.
  - **Signature:** a fixture made by editing text or building a record by hand, handed to a component below the product's own validation.
  - **Sweep:** all 51 survey wings were rebuilt and each passes `inspect` as GEOMETRY-CERTIFIED. Other Core tests that edit a foil's text were not swept.
  - **Control (rung: automated check):** `StructuredWingMeshTests.Quality` requires `Geometry.Assess` to certify its source before it meshes it.
- **GATE-PASS-READ-AS-SETTLES: a mesh that passes its gate taken as a case that will converge.** Two wings passed every mesh limit. The example converged
  and the tapered one stalled at a pressure residual of 1.4e-4 for 1800 iterations, because the emitted correction for slanted cells was capped. The
  test comment that the tapered wing "solved without a stall" was written before its run ended, and was false.
  - **Signature:** "passes the gate" offered as evidence of convergence; a comment or note that states a result whose run is still going.
  - **Sweep:** the comment was removed. Run 47d0be24's stall of 2026-12-11 had been put down to another cause; its entry now names this one as open. The other
    meshers keep the cap and were not tried without it (FR-085).
  - **Control (rung: automated check):** `StructuredWing_NonOrthogonalCorrection_NotCapped` holds the setting. The run's own label is what catches any other
    stall: it said "ran to limit" and not Converged. Nothing mechanical catches a claim written early.
- **STALE-BINARY-SURVEY: numbers printed by the build before the edit.** A survey ran after a failed build and reported the old program's results as
  the new setting's. The build's error was above the numbers, and the numbers looked plausible.
  - **Signature:** `build; run` with the build's exit status unread; a parameter change that moves no number at all.
  - **Sweep:** the numbers were discarded and measured again. The committed `run-speeds.sh` builds under `set -e` and runs a copy.
  - **Control (rung: the script):** `set -euo pipefail` in the proof's script. Nothing catches it in scratch work.

## 2026-12-12 to 2026-12-14 round - CFD Studio v2 & BYOK Assistant

- **RECEIPT-REOPEN: a persisted receipt field written by Save that Open refuses to reload.** During CFD Studio v2 Wave 1
  (`w1a-studio-core`), saving a `.cfdw.json` carrying an `assistant-edit` receipt rail succeeded, while `NativeProject`
  refused to reopen the same file because its rail-allowlist did not admit the emitted receipt rail.
  - **Signature:** Save/Envelope emission accepts a tag or rail value whose counterpart allowlist in Open/Validate rejects it.
  - **Sweep:** `AuthoringSession.Envelope`, `NativeProject` rail validation, and `Envelope.Studio` chunk round-trip across
    `cfdw-project-1` and `cfdw-project-2` (`RunRecord.Format`).
  - **Control (rung: automated Core round-trip test):** `StudioCoreTests` exercises save-then-reopen round-trips for both
    `Envelope.Studio` chunks and `assistant-edit` receipt rails under `NativeProject`'s 4,096 B/line and 8 MB caps.
- **BOUNDARY-EXCEPTION-MISMATCH: domain refusals raised as raw CLR exceptions instead of `ContractError` or uncaught at CLI boundaries.**
  In Wave 1 (`verifier-opus` `#18` and `#26`), `StudioVerb.cs` did not catch `ContractError` / `UnauthorizedAccessException`
  on oversized `.foilreq` inputs (leaking stack traces), and `StiffnessSizingEngine.Evaluate` threw `ArgumentException` /
  `InvalidOperationException` on user-derived laminate/bias/construction inputs where `Cli` and `Desktop` catch only
  `ContractError`.
  - **Signature:** any public `Core` entry point validating user-derived input that throws `ArgumentException` /
    `ArgumentOutOfRangeException` / `InvalidOperationException` instead of `ContractError`, or a CLI verb that catches
    only `IOException` without mapping `ContractError` and `UnauthorizedAccessException` to structured JSON exit code `4`.
  - **Sweep:** all `src/CfdWorkbench.Core/Studio/*.cs` validators and `src/CfdWorkbench.Cli/StudioVerb.cs`.
  - **Control (rung: automated Core + CLI boundary tests):** `StiffnessSizingTests` asserts `Assert.Throws<ContractError>`
    with exact `.Code` (`STIFFNESS-*`) across all 6 refusal classes, and `StudioCliTests` runs an oversize `.foilreq`
    subprocess asserting exit code `4`, `{"code":"DSL-LIMIT"}`, and zero stack-trace frames.
- **EAGER-HIDDEN-SURFACE: constructing a heavy XAML + background-physics view eagerly inside `ShellHost` when hidden.**
  In CFD Studio v2 Wave 3 (`w3-studio-shell`), `ShellHost` initially constructed `StudioWorkspaceView` and called
  `BindController` -> `SyncFromController` -> `ScheduleLocalEvaluation` (VLM + 200-panel `SectionTier` + beam solver)
  eagerly even when `IsStudioActive == false`, saturating all 12 parallel Desktop test shards and tripping 120 s child
  timeouts across 7-area suites; additionally `SetStudioMode(false)` redundantly called `RefreshChangedPanes()` pushing
  `Ctrl+\` toggle latency to `68.25 ms` under load.
  - **Signature:** a secondary/toggled workspace view instantiated eagerly in `ShellHost`'s constructor or scheduling
    background compute while `IsVisible == false`, or a mode toggle calling `RefreshChangedPanes()` when
    `Controller.Changed` already updated panes.
  - **Sweep:** `ShellHost.cs` (`EnsureStudioView`, `ShowMenuBar`, `SetStudioMode`, `RefreshPanes`, `RouteEditVerb`),
    `MainWindow.axaml.cs` (`CanExecuteShellEdit`), and `StudioWorkspaceView.axaml.cs` (`SyncFromController`).
  - **Control (rung: automated Desktop test):** `StudioDesktopTests` asserts `!manualWin.Shell.HasStudioView` on default
    7-area `new MainWindow(null)` startup and gates `Ctrl+\` toggle latency `< 50 ms` (measured `2.92 / 0.71 ms`).
- **CROSS-PROJECT-RADIANS-CONSTANT: `PlacementRule_RadiansConstant_SingleSiteInSource` scans all of `src/**`, not only `Core/**`.**
  Wave 2 workers (`w2a-analysis-flow` and `w2b-skia-viewport3d`) wrote `Math.PI / 180` / `180 / Math.PI` in `Analysis`
  and `Desktop` Studio files, which passed project-local tests (`Analysis.Tests`, `Desktop.Tests`) and failed full
  `Core.Tests` at final integration.
  - **Signature:** any `Math.PI / 180` or `180 / Math.PI` literal in `src/CfdWorkbench.Analysis/**` or `src/CfdWorkbench.Desktop/**`.
  - **Sweep:** all `src/CfdWorkbench.{Core,Analysis,Desktop}/Studio/*.cs` files.
  - **Control (rung: existing `Core.Tests` single-site guard + idiomatic half-turn trig):** use `PlacementRule.RadiansPerDegree`
    inside `Core` and `double.SinCosPi(deg / 180.0)` / `VortexLattice.ToDegrees` outside `Core`; `Core.Tests`
    `PlacementRule_RadiansConstant_SingleSiteInSource` fails any recurrence across `src/**`.
- **BOXED-SINGLE-LINE-CLI: implementing a CLI/REPL workspace prompt as a detached, single-line bordered form `TextBox` + `Run` button instead of an inline, chromeless, auto-growing multi-line tail prompt.**
  In CFD Studio v2 (`StudioWorkspaceView.axaml:328-347` and initial `cli-centric-cfd-studio.html:365-380`), the left CLI plane docked a single-line `<TextBox>` (`AcceptsReturn="False"`, `TextWrapping="NoWrap"`, wrapped in `Styles.axaml:440-443` `PART_BorderElement` `SurfaceBrush` fill + `ControlLineBrush`/`PrimaryBrush` box border) inside a separate bottom footer tray alongside a heavy `Run` button, while wrapping empty welcome and Stage 1/2 grilling inside 4-sided rounded cards (`EmptyWelcomeCard`, `Stage1GrillCard`, `Stage2GrillCard`) and inserting `<Border Classes="prop-rule" />` rules after every turn. Even though `StudioWorkspaceView.axaml.cs:1324` checked `!e.KeyModifiers.HasFlag(KeyModifiers.Shift)` on `Enter`, `Shift+Enter` was dead because `AcceptsReturn` defaulted to `False`, forcing horizontal single-line scrolling and a web-form feel.
  - **Signature:** any CLI/terminal/REPL workspace surface whose prompt input (a) has `AcceptsReturn="False"` or `<input type="text">`, (b) sits in a detached bordered box outside the scrollable session buffer, or (c) inherits `Styles.axaml`'s global `TextBox /template/ Border#PART_BorderElement` `SurfaceBrush` rectangle without a chromeless `TextBox.cli-prompt` template override.
  - **Sweep:** `docs/mockups/cli-centric-cfd-studio.html`, `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml(.cs)`, and `src/CfdWorkbench.Desktop/Styles.axaml`.
  - **Control (rung: in-artifact mechanical mockup audit + Desktop Studio harness check):** `cli-centric-cfd-studio.html`'s `runMechanicalAudit()` mechanically fails if `#cli-input` is not a `TEXTAREA` inside `#cli-scroll` or if `.input-shell` exists; native `/implement` adds a `StudioDesktopTests` check asserting `CommandInput.AcceptsReturn == true`, `CommandInput.TextWrapping == TextWrapping.Wrap`, multi-line `Shift+Enter` + command-history (`↑`/`↓`) + batch execution, and chromeless tail placement inside `CliScrollViewer`.
- **CANDIDATE-VIEWPORT-REQUIRES-SOLVER-BUNDLE: a unified 3D CAD/CFD viewport rendering only post-solve flow bundles (`FlowArtifactBundle`), leaving seeded and edited candidate geometry invisible until an external solver run completes.**
  In CFD Studio (`StudioFlowViewportControl.cs:1142` and `StudioWorkspaceView.axaml.cs:277`), `EnsureTopology()` built 3D wing triangles exclusively from `Bundle` (`FlowArtifactBundle`), which is `null` prior to running WSL2 OpenFOAM. After `/seed`, `StudioFlowViewportControl` rendered the horizon grid and `⇄ Slice η` cutting plane with `MeshTriangleCount == 0`, showing no 3D hydrofoil geometry.
  - **Signature:** any unified design + simulation viewport whose mesh builder reads only post-solver scalar bundles without accepting and rendering the pure-Core `SurfaceView` (`Placement.Surface`, `ADR-0010 §Decision 4`) from the active `AuthoringSession` whenever `Bundle` is `null` or `IsFlowStale` is `true`.
  - **Sweep:** `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs` (`CandidateSurfaceProperty`, `EnsureCandidateTopology`, `BuildCandidateSliceContourLoop`, `ActiveBounds3D`), `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs` (`SyncFromController`, `ResolveCandidateSurface`, `UpdateSliceCardReadout`), `src/CfdWorkbench.Desktop/Notebook/NotebookWing3dControl.cs`, and `src/CfdWorkbench.Desktop/SurfaceRenderer.cs`.
  - **Control (rung: automated rendered-pixel Desktop & Viewport checks):** `StudioDesktopTests` (`StudioDesktop_CandidateFoilRenders3DGeometryImmediatelyAfterSeedWithoutFlowBundle`) and `StudioViewportTests` (`StudioViewport_CandidateSurface_RendersShaded3DWingAndSliceContourWithoutFlowBundle`) render `StudioFlowViewportControl` via `RenderTargetBitmap` immediately after `/seed` with `FlowBundle == null`, asserting `MeshTriangleCount >= 500`, `ColorbarLabel == null` (no fabricated CFD legend), and non-background wing pixel deltas across port, root, and starboard stations.
- **CHROME-INK-ON-INVARIANT-DARK-VIEWPORT: placing light-adaptive chrome classes (`Button.navbar`, `ToggleButton.sweep-chip`) onto an invariant-dark scientific viewport (`ViewportBrush` `#17272c` / `PlanSoftBrush` `#243a40`), collapsing Light-theme contrast to `1.26:1`.**
  In CFD Studio (`StudioWorkspaceView.axaml:379-433`), the right 3D viewport keeps an invariant dark graphite background (`#17272c`) across Light and Dark themes (`DESIGN.md` three-plane rule), while `CameraIsoButton..CameraBackButton` used `Classes="navbar"` (`Foreground = InkBrush` `#1b2929` in Light mode, yielding `1.26:1` contrast on `#243a40` — and because `Button.navbar` at `Styles.axaml:630` followed `Button.primary` at line `408` with equal selector specificity, source order overrode even the active `.primary` camera button back to `Transparent` + `#1b2929`). Adjacent checked `ToggleButton.sweep-chip` pills used Light `PrimaryBrush` (`#006c67` on `#17272c` = `1.77:1` non-text UI contrast).
  - **Signature:** any interactive control mounted inside a `ViewportBrush` or `PlanSoftBrush` container that binds `InkBrush`, `SurfaceSoftBrush`, or Light `PrimaryBrush`, or combines two equal-specificity style classes where source order clobbers active state colors.
  - **Sweep:** `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml` (`Camera*Button`, `Layer*Toggle`, `ViewportDisclosureText`), `src/CfdWorkbench.Desktop/Notebook/NotebookWing3dControl.cs` (`Wing3d*Button`), `src/CfdWorkbench.Desktop/ModelArea.axaml` (`Button.viewLabel`, `Border.modeplate`), and `src/CfdWorkbench.Desktop/Styles.axaml` (`Button.viewport-cam`, `ToggleButton.viewport-chip`).
  - **Control (rung: automated 3-theme WCAG luminance check):** `StudioDesktopTests` (`StudioDesktop_ViewportCameraAndLayerChips_MeetWcagContrastAcrossAllThreeThemes`) mounts `StudioWorkspaceView` across `Light`, `Dark`, and `HighContrast`, resolving realized `PART_ContentPresenter` foreground, border, and ancestor opaque background colors and asserting `>= 4.5:1` text contrast and `>= 3.0:1` non-text UI contrast on every camera button and layer chip.
- **BRIEF-SEED-DROPS-PARSED-CONSTRAINTS: recording plain-English riding briefs as inert notes while seeding from hardcoded preset defaults (`wingfoil-race`) or equal soft-target weights `(1, 1, 1)` that allow `RecipeSeeder.Solve` to exceed stated `--max-span`.**
  Three compound gaps caused a wave/freeride `< 950 mm` brief to seed a `1095 mm` `wingfoil-race` wing: (1) `StudioWorkspaceView.ExecuteCommandAsync` recorded non-slash free-text prompts as `"Recorded design note..."` without updating `activeFoilReq`; (2) `Stage1SeedFromBriefButton` emitted only `/seed <discipline>`, dropping stated `max_span`, `rider.mass`, `target_area`, `target_ar`, and `root_tc`; and (3) both `StudioEditExecutor.ExecuteSeed` and `StudioWorkspaceView.ExecuteSeedCommand` left `WeightSpan = 1.0` when `--max-span` was explicitly passed, allowing `RecipeSeeder.Solve`'s L1 objective `wb * db + wS * dS + wAr * dAr` (`1.0 * 0.153 < 1.0 * 0.248`) to pick `1095 mm` over `950 mm`.
  - **Signature:** free-text brief handlers that discard extractable units/disciplines, brief-to-seed buttons that omit envelope flags, or soft-target seeders that assign `WeightSpan <= wS + wAr` to an explicit user `--max-span` ceiling.
  - **Sweep:** `src/CfdWorkbench.Core/Studio/StudioBriefExtractor.cs`, `src/CfdWorkbench.Core/Studio/StudioSlashCommandParser.cs` (`StudioEditExecutor.ExecuteSeed`), and `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs` (`ExecuteCommandAsync`, bare `/seed`, `ExecuteSeedCommand`, `Stage1SeedFromBriefButton`, `HandleStage1CustomAnswer`).
  - **Control (rung: automated Core + Desktop tests):** `StudioCoreTests` (`Studio_SeedMaxSpan_EnforcesStatedUpperBoundAcrossPresets`, `Studio_BriefExtractor_PlainEnglishDisciplinesConstraintsAndSeedCommand`) and `StudioDesktopTests` (`StudioDesktop_PlainEnglishWaveFreerideBrief_ExtractsFoilReqAndSeedsNonRaceUnder950Mm`) verify `--max-span` enforcement across presets and prove both direct `"create a new wingfoil foil..."` prompts and `/grill` -> `Stage1SeedFromBriefButton` extract `@stated` `wingfoil-freeride` / `90 kg` / `<= 950 mm` / `>= 30 kn` targets and seed a non-race wing with `SpanMeters <= 0.9505 m`.
- **UNHANDLED-INTENT-SWALLOWED-AS-NOTE (paired with CLEARED-INPUT-DEAD-SUBMIT-BUTTON and ACCEPTED-FIELD-NEVER-CONSUMED Studio slash recurrence): an interactive prompt dispatcher routes free-text imperatives only through an initial-setup extractor and terminates in a `Succeeded = true` `"Recorded design note..."` catch-all after clearing the composer, leaving the submit/`Run` button enabled as a silent no-op on empty input (`docs/investigations/studio-refinement-prompt-no-effect.md`).**
  After seeding `r1 · 7ae9f782`, submitting `"make the tip chord smaller and more rounded, add more leading edge sweep and straighter trailing edge"` via `Return` cleared `CommandInputBox.Text` (`StudioWorkspaceView.axaml.cs:1752`) before `ExecuteCommandAsync` ran, skipped any Tier-0 edit-intent compiler or BYOK `GuidedAssistantService.CadEdit` call (`GuidedActions == 0` even when `HasApiKey == true`), and returned `Succeeded = true, MutatedGeometry = false` (`"Recorded design note..."`, `lines 599-605`) while hiding `OfflineBanner`; subsequent clicks on the permanently enabled `↵ Run` button hit `ExecuteCommandAsync("")` (`lines 530-531`) with zero transcript or status feedback. A sibling sweep across `Core.Studio` and `Desktop.Studio` also found `ACCEPTED-FIELD-NEVER-CONSUMED` recurrences on `/edit tip <mm> --rail both` (dropping trailing corner at `StudioSlashCommandParser.cs:775`), `Edit.IsDelta` on `span|area|tip`, extraneous `--rail`/`--sweep` flags, `Solve.PointCount` / `PressureArm`, `/solve status` (resetting `activeSimReqStep`), `/flow wake|vcrit`, and `/compare rA rB` (receipt-only echo), plus `SeedIntentRegex` matching `"make the foil..."` on already-open wings.
  - **Signature:** (a) a free-text command handler returning `Succeeded = true` with zero domain/spec/gate mutation on unrecognized user imperatives; (b) a UI submit handler clearing `TextBox.Text` before execution outcome is known or ignoring an empty-input return from an enabled `Run` button; or (c) a command AST property populated by `Parse*` whose perturbation changes at most `ReceiptLine` text without changing authoritative domain or view state.
  - **Why it survived:** 10 of 11 `StudioDesktopTests` checks called `studio.ExecuteCommandAsync(...)` directly (bypassing `SubmitCommandInputAsync` and `RunCommandButton.Click`, a `UI-N / TEST-A` helper-bypass), no post-seed free-text edit test existed, and no field-consumption perturbation test covered `StudioSlashCommand` variants.
  - **Sweep:** `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml(.cs)`, `src/CfdWorkbench.Core/Studio/StudioSlashCommandParser.cs`, `src/CfdWorkbench.Core/Studio/StudioBriefExtractor.cs`, `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs`, `src/CfdWorkbench.Analysis/Assistant/GuidedAssistantService.cs`, `src/CfdWorkbench.Core/Assistant/AssistantResponseContract.cs`, `src/CfdWorkbench.Desktop/Notebook/NotebookWorkspaceView.axaml.cs` (ruled out — clears after success), and `src/CfdWorkbench.Cli/StudioVerb.cs` (ruled out — fails closed exit `2`).
  - **Control (rung: automated Core, Analysis, and UI-boundary Desktop tests + reflection AST perturbation gate):** `StudioCoreTests` (`Studio_SlashEdit_PlanformParityDualRailDeltaAndFlagValidation`, `Studio_BriefExtractor_OpenWingGuardComparatorsAndRanges`, `Studio_EditIntentExtractor_ComparativeGrillingQuantifiedAutoRunAnd4StageOrder`, `Studio_SetChordDimension_ValidatorSchemaEvalSuiteAnd4StagePlanning`, `Studio_SlashCommandAst_EveryFieldHasAuthoritativePerturbationCoverage`), `StudioAnalysisTests` (`Studio_GuidedCadEdit_CarriesLiveScalarContextAndStationEtasWithZeroCoordinates`), and `StudioDesktopTests` (`StudioDesktop_PostSeedRefinementGrilling_ReturnAutoRun_DraftPreservation_AndViewSiblings`, `StudioDesktop_ByokConsentGate_CadEditAndOptInVerdictNarrative_ZeroPreConsentBytes_DriftAndDecline`, `StudioDesktop_SlashCommandAst_EveryViewAndDomainFieldPerturbsAuthoritativeStudioState`) drive real `CommandInput` + `Key.Return` / `TextInput("\r")` / `RunCommandButton.Click` and loopback `HttpListener` BYOK consent, enforce serial comparative grilling on qualitative words, verify draft preservation + non-silent empty `↵ Run` feedback, and require every `StudioSlashCommand` AST property perturbation to change authoritative domain or view state rather than `ReceiptLine` text alone.
- **LEGACY-RECEIPT-ECLIPSES-CURRENT-SUITE (paired with `LABEL-PRECONDITION` recurrence on `ProposalsEnabled` vs `GuidedEnabled`, `LLM-CONTRACT-ENFORCED-NOT-SENT` semantic answer-key recurrence, and `BOUNDED-STORE-SILENT-OVERWRITE` cliff): an eligibility projector conflates backwards-compatible feature capability preservation (`ProposalsEnabled` from a v2.0 receipt) with diagnostic suite projection (`MatchingReceipt` / `"Evaluated"` banner), projecting a 12-item v2.0 receipt onto a 15-item v3.0 table as `"Not run"` and silently eclipsing failed or incomplete v3.0 runs (`docs/investigations/assistant-eval-blocked-not-run.md`).**
  When a model holds a passing `eval v2.0` Live receipt (12 items, `ProposalsEnabled = true, GuidedEnabled = false`), Studio and Guided Assistant fail closed via `GuidedReceiptGate.LockedMessage` (*"Guided features need an eval v3 receipt for this model. Run the eval suite in Assistant settings."*). Opening `AssistantSettingsDialog`, however, reads `eligibility.ProposalsEnabled` alone (`AssistantSettingsDialog.axaml.cs:328` — a `LABEL-PRECONDITION` recurrence where the qualifier `GuidedEnabled` / `ReceiptKind == V3` is ignored), paints a green `"Evaluated"` banner, and joins the 15-item v3.0 `SuiteDefinition` against the 12-item v2.0 `MatchingReceipt`, rendering `eval-13-guided-cad-edit`, `eval-14-contextual-qa`, and `eval-15-guided-loop` as `"Not run"`. Worse: `AssistantEvalSuite.CheckModelEligibility` (`AssistantEvalSuite.cs:536-541`) returns `v2Status` wholesale whenever a subsequent `v3.0` Live run fails any single item or hits a transport error, discarding the new `v3.0` failure diagnostics and reverting `eval-13..15` back to `"Not run"`. Simultaneously, clicking `Evaluate fast model` (`RunEvaluationForTargetAsync`, `lines 178-181, 361, 404`) keeps `EvalItemsList` bound to the primary model's v2.0 receipt (`"Not run"`) while hiding per-case failure diagnostics; live `v3.0` runs fail `c10-f4-orca-unit-typo` (`0 of 5: Answer key: max_span missing`) because `AssistantResponseContract` Rule 5 (`AssistantResponseContract.cs:658`, *"Record each unclear or contradictory requirement as an open_questions entry rather than guessing"*) contradicts `DecompKey` (`AssistantEvalSuite.cs:266`) while sibling `c11-valid-delta-admitted-gen` enforces private `C11Brief` chord bounds (`max_chord <= 160 mm`, `min_tip_chord >= 40 mm`) absent from the sent prompt (`LLM-CONTRACT-ENFORCED-NOT-SENT` semantic-scorer recurrence); 80–85 sequential HTTP calls emit zero incremental UI progress and cancel/discard all work on modal close (`line 84`); `AssistantVerb.DefaultStoreDirectory()` (`AssistantVerb.cs:396`) uses `"CfdWorkbench"` instead of Desktop's `"CFD Workbench"`; and unbounded receipt appending hits `AssistantSettingsStore.MaxSettingsBytes` (`65,536 B`, `ASSISTANT-SIZE`) on the 3rd additional v3.0 receipt, triggering `AssistantRuntimeHub.RunEvaluationAsync` (`AssistantCopy.cs:582`) to reload stale disk state over `CurrentSettings` in silence.
  - **Signature:** (a) a status record carrying multiple tier booleans (`ProposalsEnabled`, `GuidedEnabled`) + a single `MatchingReceipt` where a lower-tier passing receipt returns early over a newer higher-tier failing receipt, or UI readers test only the lower-tier boolean; (b) an evaluation answer key checking fields, tags, or numeric bounds not stated in the case's sent `Prompt`, `ValidationInput`, or `AssistantResponseContract`; or (c) an append-only collection persisted inside a fixed-byte-cap settings document (`MaxSettingsBytes`) whose caller reloads from disk without checking `SaveResult.Succeeded`.
  - **Why it survived:** `EvalV3_ReceiptKinds_V3UnlocksGuided_V2KeepsProposals_UnknownUnlocksNothing` (`Core.Tests`) asserted only `ProposalsEnabled` and `GuidedEnabled` booleans on `V2 + failed V3` without asserting `MatchingReceipt` or `AssistantSettingsDialog` row rendering; `EvalV3Replay` replayed authored fixtures engineered to match `DecompKey` and `C11Brief` rather than testing contract-compliant `open_questions` / `? @flagged` replies or asserting that every `AnswerKeys` bound exists in the wire payload; and store tests saved 1–2 small receipts, never 7 full v3.0 `CaseResults` receipts (`> 65,536 B`).
  - **Sweep:** `src/CfdWorkbench.Core/Assistant/AssistantEvalSuite.cs`, `src/CfdWorkbench.Core/Assistant/AssistantResponseContract.cs`, `src/CfdWorkbench.Core/Assistant/GuidedReceiptGate.cs` (ruled out — gate enforcement is exact), `src/CfdWorkbench.Analysis/Assistant/AssistantService.cs`, `src/CfdWorkbench.Persistence/Assistant/AssistantSettingsStore.cs`, `src/CfdWorkbench.Desktop/Assistant/AssistantSettingsDialog.axaml(.cs)`, `src/CfdWorkbench.Desktop/Assistant/AssistantCopy.cs` (`AssistantRuntimeHub`), `src/CfdWorkbench.Desktop/Assistant/GuidedAssistantSidebar.axaml.cs`, `src/CfdWorkbench.Cli/AssistantVerb.cs`, and V2-only proposal views (`NotebookWorkspaceView`, `SetupWorkspaceView`, `SolverSetupView`, `AssistantPromptBar` — ruled out, `ProposalsEnabled` is their exact gate).
  - **Control (rung: automated Core, Analysis, Desktop, and CLI tests — observed RED → GREEN):**
    1. `Core.Tests` (`EvalV3Tests`): `EvalV3_PriorPassingV2DoesNotEclipseV3Diagnostics_AndGuidedEnabledEqualsGuidedReceiptGate` (asserting `MatchingReceipt.EvalThresholdsVersion == "3.0"` on `[v2, v3Failed]` and `[v2, v3Transport]` while keeping `ProposalsEnabled == true`, plus `CheckModelEligibility(...).GuidedEnabled == GuidedReceiptGate.Unlocks(...)` across `[v2]`, `[v2, v3Failed]`, `[v2, v3Transport]`, `[v3Pass, v3Failed]`, `[v3Pass, v2Pass]`) and `EvalV3_C10UnitTypo_AdmitsFlaggedUnknownWithOpenQuestion_RejectsOpenQuestionOnlyUnflaggedAndSoft` (admitting `? hard @flagged` paired with `@open` `open_questions`, rejecting `open_questions`-only without `envelope.max_span`, unflagged `? @stated`, `950 cm @stated`, and `soft`).
    2. `Analysis.Tests` (`AssistantResponseContractTests`, `EvalV3ReplayTests`) + `Cli.Tests` (`AssistantEvalV3CliTests`): `AssistantEval_EveryAnswerKeyConstraint_AppearsInCanonicalWirePreview` (`c02`, `c10`, `c11` `160`/`40`/`950` bounds, `c15`), `AssistantEval_Concurrency1Vs3ProducesIdenticalOrderAndHash_429BoundedRetryFailsClosed_AndPostEvalSettingsReload` (deterministic indexed `Items`/`CaseResults` across concurrency `1` vs `3`, `GO6`-bounded `HTTP 429` retry failing closed on exhaustion, streaming `AssistantEvalProgress`, and post-eval fresh settings reload), and `AssistantEval_10LiveV3RunsAcross5ModelsStayUnder64KiB_NeverResurrectFailedModel_AndCliDefaultStoreMatchesDesktop` (`<= 48,000 B` serialized store size across 10 live v3.0 runs / 5 models, `AI-06` non-resurrection, and `"CFD Workbench"` CLI/Desktop store parity).
    3. `Desktop.Tests` (`Wave11AiUiTests`): real-window `AssistantSettings_V2UpgradeBanner_V3DiagnosticsNotEclipsed_FastModelTable_LiveProgress_ModalReconnect_AndSaveError` (zero private-method bypass) mounting `V2-only`, `V2 + failed V3`, `fast-model eval` + `InspectPrimaryModelButton`/`InspectFastModelButton` table switcher, in-flight streaming progress surviving modal close & reconnect (`AssistantRuntimeHub.StartOrJoinEvaluationAsync`), and Section-4 `EvalFeedbackText` save-error reporting.
- **TIER0-REGEX-PREEMPTS-AI-FIRST-WORKFLOW: an AI-first conversational workspace routes free-text natural-language briefs and refinements through lossy Tier-0 regex extractors before (or instead of) the BYOK assistant pipeline, silently stamping out hardcoded preset clones (`docs/investigations/assistant-eval-blocked-not-run.md`, `RC-5`).**
  In `StudioWorkspaceView.ExecuteCommandAsync` (`StudioWorkspaceView.axaml.cs:569-694, 1362, 2051`), initial free-text riding briefs (`controller.Inspection is null` or explicit new-wing briefs) unconditionally execute `StudioBriefExtractor.ExtractFromPlainText` -> `BuildSeedCommand` -> `ExecuteSeedCommand` (`setup.SeedDesign()`), with zero BYOK `RequirementDecomp` or `CandidateIntentDelta` path (`HandleUnresolvedNaturalLanguageTurnAsync` at `line 1362` even requires `controller.Inspection is not null`, making AI unreachable for initial foil creation). Measured in `E7` on the operator's multi-objective wave/freeride brief, `StudioBriefExtractor` silently dropped all 5 conceptual inspiration references (`F4 Orca`, `F4 Piranha`, `F-One Sk8`, `KT Halo`, `KT Solus`), riding maneuvers (`pitch stability`, `carving`, `ventilation`, `acceleration`), section profile selection, sweep, washout, and rounded tip corners, seeding a flat-tip preset clone (`wingfoil-freeride`) without disclosing that AI never ran. Swept siblings confirmed the same Tier-0 preemption on `Stage1SeedFromBriefButton.Click` (`line 2051`), open-wing free-text refinements (`lines 569-629`, running regex `StudioEditIntentExtractor` ahead of BYOK `GuidedAssistantService.CadEdit`), and `/verdict` (`lines 731-745`, requiring `--assistant` flag even when BYOK is unlocked).
  - **Signature:** any conversational free-text entry point (non-`/slash` user prose) that executes a lossy keyword/regex approximation or hardcoded preset seeder ahead of checking BYOK `HasApiKey` + `GuidedReceiptGate`, or silently substitutes an offline preset without explicit user opt-in when BYOK is unconfigured or locked.
  - **Why it survived:** Studio Wave 3 landed deterministic Tier-0 brief/slash plumbing before wiring `NotebookOrchestrator` (`RequirementDecomp` + `CandidateIntentDelta` -> `NotebookRecords.MaterializeCandidateDsl` -> `AuthoringSession.HandoffNotebookCandidate`) into `StudioWorkspaceView`, and existing `StudioDesktopTests` asserted offline regex seeding on free-text briefs rather than testing AI-first routing when `HasApiKey` is present or honest gate disclosure + explicit offline slash-chip opt-in when `HasApiKey` / `GuidedEnabled` is absent.
  - **Sweep:** `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml.cs` (`ExecuteCommandAsync` `:569-694`, `ExecuteSingleSlashCommandAsync` `/verdict` `:731-745`, `HandleUnresolvedNaturalLanguageTurnAsync` `:1357-1407`, `Stage1SeedFromBriefButton.Click` `:2051-2055`), `src/CfdWorkbench.Analysis/Studio/StudioOrchestrator.cs`, `src/CfdWorkbench.Analysis/Notebook/NotebookOrchestrator.cs` (ruled out — already AI-first with 1:1 `AI-04` consent), `src/CfdWorkbench.Desktop/Notebook/NotebookWorkspaceView.axaml.cs` (ruled out — already AI-first), and explicit Studio `/slash` commands (`/seed`, `/edit`, `/tweak`, `/solve`, `/slice`, `/flow`, `/compare`, `/revert`, `/manual` — ruled out, intentionally 0-token Tier-0 per `AI-01` and `STU-01`).
  - **Control (rung: automated Analysis + real-input Desktop Studio tests — observed RED → GREEN):** `StudioAnalysisTests` (`Studio_InitialBrief_AiFirstDecompAndCandidateSynthesis_PreservesReferencesFencesUntrustedBriefAndMaterializesCertifiedFoilDsl43`) and `StudioDesktopTests` (`StudioDesktop_FreeTextWorkflowIsAiFirst_InitialFoilNeverSilentlySeedsPreset_OfflineOffersExplicitSlashChip_AndSlashCommandsStayZeroNetwork`) verify through real `CommandInput` + `Key.Return` and loopback `HttpListener` that free-text initial briefs, `Stage1SeedFromBriefButton`, open-wing refinements (after comparative grilling), and `/verdict` route AI-first under strict 1-request-per-consent `AI-04` gating (`AssistantFeatureSet.Guided`) when `V3` is unlocked, never silently seed a preset clone when BYOK is unconfigured/locked (offering explicit 1-click `"Run offline preset"` / `"Run offline edit"` chips committing in 1 atomic revision), and preserve 0-network execution on all `/slash` commands.
- **NESTED-SCROLL-TRAP-IN-FIXED-MODAL: a multi-section configuration/diagnostic window combines `CanResize="False"` + `SizeToContent="Height"` + `MaxHeight = 620` with inner `160 px` `ScrollViewer` caps inside an outer `ScrollViewer`, trapping multi-row tables in tiny keyholes and preventing user expansion.**
  `AssistantSettingsDialog.axaml` declared `CanResize="False"`, `SizeToContent="Height"`, and `MaxHeight="{StaticResource DialogMaxHeight}"` (`620` DIPs via `DialogChrome.BoundedMaxHeight`), while wrapping `EvalItemsList` (15 evaluation rows + diagnostics) and `AuditEntriesList` in two inner `<ScrollViewer MaxHeight="{StaticResource AssistantListMaxHeight}">` (`160` DIPs) inside outer `BodyScrollViewer` in a single-column `StackPanel`. Operators could neither resize nor maximize the window on high-resolution displays, mouse-wheel scrolling snagged on the 160 px inner scrollboxes, and Section 4's 15 evaluation rows sat buried below three configuration cards inside a 3.5-row slit.
  - **Signature:** a `Window` hosting multi-section forms + multi-row diagnostic tables with `CanResize="False"` or a fixed `MaxHeight` ceiling, or any `ItemsControl` wrapped in an inner `ScrollViewer` (`MaxHeight`) whose ancestor is already a vertical `ScrollViewer`.
  - **Why it survived:** `VerifyDialogChrome200Pct` checked only that `AssistantSettingsDialog` did not exceed a `700` DIP owner height at `FontSize = 28` (200% zoom), without testing user resizability (`CanResize`, `SizeToContent.Manual`, unbounded `MaxHeight`), absence of nested logical `ScrollViewer`s, or viewport/column expansion on larger displays.
  - **Sweep:** `src/CfdWorkbench.Desktop/Assistant/AssistantSettingsDialog.axaml(.cs)` (fixed: `CanResize="True"`, `SizeToContent="Manual"`, unbounded `MaxHeight`, initial owner/screen proportional sizing preserving 200% zoom bounds, single unified `BodyScrollViewer`, and live 2-column reflow at `>= 980` DIPs); sibling transient single-purpose modals (`SaveSectionDialog`, `CatalogDialog`, `ExportDialog`, `AssistantConsentPreviewDialog`, `CadHandoffDialog` — ruled out: short single-purpose confirmation/picker sheets without multi-section + 15-row diagnostic tables).
  - **Control (rung: automated real-window Desktop UI test — observed RED → GREEN):** `Wave11AiUiTests` (`AssistantSettings_ResizableExpandable_EliminatesNestedScrollTraps_AndReflowsTwoColumnWhenWide` + `AssistantSettingsDialog_KeySaveRemoveNoRestart_Ai06EvalLockout_DialogChrome200Pct`) mounts `AssistantSettingsDialog`, verifies `CanResize == true`, `SizeToContent == SizeToContent.Manual`, `double.IsPositiveInfinity(MaxHeight)`, single logical `BodyScrollViewer` ancestor on `EvalItemsList` and `AuditEntriesList` (`EvalItemsList.Bounds.Height > 350`), 1-column stack at `720 x 560` and `FontSize = 28`, and side-by-side 2-column expansion at `1240 x 980` cutting scroll overflow below 25% of compact while keeping sticky footer buttons visible.
- **CSHARP-CUSTOM-FORMAT-NONZERO-DECIMAL-DIGIT: a C# interpolated/custom numeric format string writes `{value:0.1}` (C `%.1f` muscle memory) instead of `{value:0.0}` or `{value:F1}`, silently rounding `value` to an integer and concatenating literal `'1'` (`16.2` → `"161"`).**
  In .NET custom numeric format strings, only `0` and `#` are digit placeholders; in `0.1`, `.` has no trailing `0` or `#` placeholder and `1` is emitted as a literal character `'1'`, turning `16.2 mm` physical root beam depth into `"161 mm"` (a 10x error!).
  - **Signature:** any C# interpolated format specifier `:0\.[1-9]\}` or `ToString("0.<1-9>", ...)` across `src/` or `tests/`.
  - **Why it survived:** C# compiles arbitrary custom numeric format strings without warnings (`CS` compiler does not validate custom numeric format specifiers when `string.Create` or interpolated strings run).
  - **Sweep:** recursive scan of all `*.cs` files under `src/` and `tests/` (`:0\.[1-9]`) found all 8 occurrences confined to newly authored lines in `src/CfdWorkbench.Core/Studio/StudioExplainBuilder.cs` (all 8 replaced with `:0.0`); zero occurrences existed elsewhere in the repository.
  - **Control (rung: exact decimal value assertion + source-tree regex gate in `Core.Tests`):** `StudioCoreTests` (`Studio_SlashExplain_TopicFocusSectionPlanformStiffnessEmptyDocAndCopyHygiene`) asserts `"16.2 mm physical root depth"` on `wingfoil-surf` and scans `src/**/*.cs` to reject any `:0\.[1-9]\}` interpolation format specifier.
- **OPAQUE-ASYNC-LLM-WAIT-WITHOUT-PHASE-OR-HEARTBEAT: an interactive CLI/conversational workspace awaits a multi-second outbound LLM HTTP call or pauses at an inline `AI-04` consent gate while leaving the prompt composer, `Run` button, and status strip in idle chrome with zero elapsed clock, model/phase indicator, or user `Cancel` control.**
  In `StudioWorkspaceView` (`StudioWorkspaceView.axaml.cs:1759-2075, 2873-2897, 3080-3095`), confirming `Send` on `ByokConsentCard` hid `ByokConsentCard`, left `TerminalStatusText` at `StudioCopy.TerminalStatusIdle` (`"Enter run · Shift+Enter newline..."`) and `RunCommandButton` enabled as `"↵ Run"` while awaiting `10–120 s` HTTPS calls across `InitialDecomp`, `InitialCandidate`, `CadEdit`, `VerdictNarrative`, and `ExplainQuestion` with no `CancellationToken` or visual busy card — making an in-flight LLM call indistinguishable from a hung application. Compounding the ambiguity, when `ByokConsentCard` was awaiting `AI-04` approval (`Send`), `TerminalStatusText` still showed idle keyboard hints and clicking `↵ Run` with an empty composer displayed `"Prompt is empty"` instead of guiding the operator to `Send` above, while secondary buttons (`VerdictAssistantRewriteButton`, starter/repair chips) lacked in-flight busy guards.
  - **Signature:** (a) any `await` over an external network/LLM call or off-thread physics solve that does not transition visible activity chrome (named phase + target model ID + live elapsed-vs-timeout heartbeat + reduced-motion-aware `ProgressBar` + `CancellationTokenSource` `Cancel`/`Escape` abort) and disable/relabel the primary submit control symmetrically in `Stop*` teardown; or (b) an inline pre-transmit consent gate that leaves the primary `Run` button reporting `"Prompt is empty"` rather than focusing/nudging the pending `Send` confirmation.
  - **Why it survived:** loopback `HttpListener` fixtures in `StudioDesktopTests` replied in `< 5 ms`, so tests jumped straight from `ByokConsentSendButton.Click` to `WaitIdle` post-completion assertions without ever holding an HTTP request open mid-flight to observe intermediate UI state, elapsed timer advancement, mid-flight secondary-button guards, or user cancellation.
  - **Sweep:** all 5 Studio BYOK execution & preview preparation arms in `src/CfdWorkbench.Desktop/Studio/StudioWorkspaceView.axaml(.cs)` (`StartAiInitialBriefDecompAsync`, `PrepareInitialCandidateConsentAsync`, `PrepareOpenWingAiCadEditOrFailAsync`, `ExecuteExplainSlashCommandAsync`, `StartVerdictAssistantRewriteAsync`, `ConfirmByokConsentAsync`, `SubmitCommandInputAsync`, `UpdatePromptChrome`, `StopStudioBusy`, `TryRejectWhileStudioBusy`); sibling `NotebookWorkspaceView`, `GuidedAssistantSidebar`, `ExportDialog`, and `AssistantSettingsDialog` (ruled out — already render dedicated busy/progress states).
  - **Control (rung: automated held-loopback real-window Desktop UI test — observed RED → GREEN):** `StudioDesktopTests` (`StudioDesktop_LiveProgressReporting_PendingConsentRunNudge_InFlightLlmPhaseModelTimerAndCancel`) holds a loopback `HttpListener` request in flight, verifying `"ACTION REQUIRED"` pending-consent header + non-auto-sending `↵ Run` nudge (`0` pre-consent HTTP bytes), immediate `StudioBusyCard` visibility with step phase + model ID + configured timeout budget + advancing `120 ms` elapsed clock + disabled `"Waiting…"` `RunCommandButton`,Reduced-Motion static `ProgressBar` (`IsIndeterminate == false, Value == 50`), `STUDIO-BUSY` rejection of mid-flight secondary actions, symmetric `StopStudioBusy()` chrome restoration on blocked previews, and immediate `StudioBusyCancelButton` cancellation without waiting for `TimeoutSeconds`.
- **ADVERTISED-CONTRACT-OP-REFUSED-BY-PLANNER (paired with `NEW-WING-BRIEF-REQUIRES-LITERAL-NEW` open-wing misrouting and missing `MovableChannelEtas` in `GeometryEdit` validation context): a structured-output LLM schema advertises operation variants (`AssignProfile`, `LockChange`) that pass response validation (`Shown`) only for the downstream execution planner (`AssistantEditPlanner`) to throw `AI-OP-UNSUPPORTED` (`"Assigning a section from the assistant isn't available yet"`), rolling back the entire proposal.**
  Two compound defects triggered `"Assigning a section from the assistant isn't available yet. Use the section editor. Nothing changed."` when an operator submitted `"Create a wing for wing foiling with the following focus: ... Eppler pressure recovery foil sections ... 'w' or 'moustache' in terms of dihedral ..."` on a session that already had an open wing: (1) `StudioBriefExtractor.ExplicitNewWingResetRegex` (`StudioBriefExtractor.cs:37-39`) required the literal word `"new"` (`create ... new wing`), so `"Create a wing for wing foiling..."` returned `RequestsExplicitNewWingReset == false` and `StudioWorkspaceView.ExecuteCommandAsync` (`line 618`) misrouted a full greenfield wing-creation brief into open-wing `GuidedAssistantService.CadEdit` (`GeometryEdit`) instead of `StartAiInitialBriefDecompAsync` (`RequirementDecomp` → `CandidateIntentDelta`); and (2) `AssistantResponseContracts` for `GeometryEdit` (`AssistantResponseContract.cs:467-473`) included `AssignProfile` (`"assign a section"`) and `LockChange` right inside the JSON Schema `anyOf` variants sent to the provider (ahead of the working `TuneSectionProfile` variant at `line 487`) with zero prompt rule warning against them, while omitting movable `ChannelDelta` Greville control-point `eta`s (`EtaTolerance = 1e-6`) from `validation-context` and bailing out of `CanonicalizePlanformOps` whenever `TuneSectionProfile` or `ChannelDelta` accompanied multi-op planform/tip edits.
  - **Signature:** (a) any variant or enum value emitted into `AssistantResponseContract.RenderJsonSchema()` / `RenderPromptText()` whose planner/executor arm throws `AI-OP-UNSUPPORTED` or `NotImplementedException`; (b) a session-reset classifier requiring literal `"new"` instead of whole-wing creation verb + indefinite article (`create/design/generate/build/seed a wing|foil`, guarded by sub-part negative lookaheads and negation stripping); or (c) an exact-tolerance (`1e-6`) span-station parameter required from an LLM whose exact admissible values are absent from `RenderValidationContext`.
  - **Why it survived:** `AssistantDomainTests` tested `AssistantValidators.ValidateResponse` on `AssignProfile`/`LockChange` in isolation while `AssistantEditPlannerTests` tested `AssistantEditPlanner.Plan`'s `AI-OP-UNSUPPORTED` refusal in isolation, with no cross-layer check asserting that every `GeometryEdit` JSON Schema variant advertised to the LLM is actually executable by `GuidedAssistantCompiler` / `AssistantEditPlanner`; and open-wing Studio tests used `"create a new foil..."` (containing `"new"`).
  - **Sweep:** `src/CfdWorkbench.Core/Studio/StudioBriefExtractor.cs` (`ExplicitNewWingResetRegex` with `SubPartLookahead`, `NonPartAdjectiveTokens`, `NegatedNewWingClauseRegex`, `between ... and` `AreaRangeRegex`, two-word `sea water`), `src/CfdWorkbench.Core/Assistant/AssistantResponseContract.cs` (`GeometryEdit` `AnyOf` + `Rules` + 7-decimal `MovableChannelEtas` in `RenderValidationContext`), `src/CfdWorkbench.Core/Assistant/AssistantEditPlanner.cs` (`StationEtas`, `MovableChannelEtas`), `src/CfdWorkbench.Core/Assistant/GuidedAssistantCompiler.cs` (`NormalizeGuidedOps` + mixed-op `CanonicalizePlanformOps`), `src/CfdWorkbench.Core/Assistant/GuidedEditCompiler.cs` (`FoilSource.MakeIndependent` single-station separation in `ProfileBytes`), `src/CfdWorkbench.Analysis/Assistant/GuidedAssistantService.cs`, and all 3 Desktop `GeometryEdit` preview sites (`StudioWorkspaceView.axaml.cs`, `GuidedAssistantSidebar.axaml.cs`, `AssistantComponent.cs`).
  - **Control (rung: automated Core contract/compiler checks + real-window Desktop Studio loopback test — observed RED → GREEN):** `StudioCoreTests` (`Studio_CreateWingBriefReset_GeometryEditContractExcludesUnsupportedOps_AndGuidedCompilerNormalizesSectionAndMovableEtas`) and `StudioDesktopTests` (`StudioDesktop_OpenWingCreateWingBrief_RoutesToAiDecompNotCadEdit_AndCadEditSupportsSectionAndMoustacheDihedral`) assert positive/negative `RequestsExplicitNewWingReset` boundaries (including sub-part and negated prompts), reject `"AssignProfile"` and `"LockChange"` from `GeometryEdit.RenderJsonSchema()`, verify `AssignProfile` defense-in-depth normalization + `MakeIndependent` single-station replacement + mixed 4-stage canonicalization, and prove the operator's exact `"Create a wing for wing foiling..."` brief on an open session routes through `requirement-decomp` → `candidate-intent-delta` followed by a clean `TuneSectionProfile` + moustache `ChannelDelta("elevation")` commit.

## 2026-12-14 round - Studio runs the solver (track claude-studio-solve)

- **CMP-POINT - two results compared at two operating points.** Studio set the 3D result beside a local estimate fixed at 25 knots and 2.5 degrees, so the
  shown "discrepancy" in lift-to-drag was mostly the change of speed and angle, and a slow run could fail a 25-knot cavitation target.
  - **Signature:** a delta whose two sides do not name their conditions; a cache key with the wing's hash and not the point.
  - **Control:** `StudioOrchestrator.BuildNarrativeInput` compares only at one speed, angle and wing; `Studio_Orchestrator_FlowAtAnotherPoint_ComparedOnlyWithTheSamePoint`.
- **AXES-BODY - a body-axis force used as lift or drag.** `StudioOrchestrator.EvaluateLocal` summed the strips' forces along the wing's chord and called it induced drag.
  At 3 degrees that sum holds part of the lift, so lift-to-drag was wrong at every angle but zero. The older Analysis code had the right formula already.
  - **Sweep:** `EvaluateLocal` (lift, drag, takeoff) and the new `StudioSolvePlan` had it; `FindAlpha`, `Compare`, `AnalysisProjection` and the optimizer do not.
  - **Control:** `Loads.Lift` and `Loads.InducedDrag`; `Studio_Orchestrator_LocalForces_AreTheAnalysisTiers` compares at 3 and 8 degrees.
- **DUP-CASE - two builders of one case.** The setup compiler built its own solver case with another turbulence model, estimated bounds and one viscosity for every water.
  It had tests and no user. **Control:** deleted; `Studio_SolvePlan_IsTheWingRunsCase` pins the run key to the command line's.
- **STATE-PROGRESS - a background run that owns the screen.** Each reading of a running solve set Studio's state, so a question being answered vanished within a second, for hours.
  - **Signature:** a progress callback that sets a view's mode. **Control:** the strip follows the run, the mode follows the user; `StudioSolve_Solving_FollowedLive_BesideOtherWork`.
- **PROOF-OUTLIVES - proof that outlives its subject.** A new setup on the same wing kept the earlier setup's "met" gates. The gates were bound to the wing, not to the setup.
  **Control:** confirm records both solve gates as not started; `StudioSolve_NextSetup_StartsWithoutTheLastOnesProof`.
- **Two harness controls fired, as designed, only in the full suite.** The new Studio solve checks were run by their group flag, which
  is neither partitioned nor scanned. (1) TEST-NAME-DUPLICATE: the live check's SKIP line, printed outside `Check`, came out once per
  `--studio-desktop` part (three times); fixed with `DesktopChecks.FirstPartOrWhole`, as track E8 did. Sweep: every other raw SKIP
  line is in an unpartitioned group. (2) SETTLE-BEFORE-OFF-THREAD-COMMIT: a Stop click waited by a local `pump(...)` lambda and a
  synchronous refusal were flagged; both were read and carry a reviewed `settle-only` note (177).
  - **Mistaken assumption:** "the group passes, so the suite will". A new Desktop check is done when its part runs (`--part=k/n`)
    and `--controller-shell` (the source scans) pass, not its group alone. The controls exist; no new one is needed.
- **CFD-TEST-REAL-SOLVER - a check that starts this computer's solver.** Once `/solve confirm` ran a solve, an older Studio check that
  answers `y` reached the controller's default factory, the production one. Each Studio run of the session staged a real 3D case in
  `%LOCALAPPDATA%\CFD Workbench\cfd-runs` (10 folders, 9.9 GB) and six ran checkMesh in WSL beside a 30-knot solve; the test process
  ended before a solver started. It surfaced only when a `wsl` child outlived its part (FAIL DRAIN).
  - **Signature:** a product default that reaches an external backend, and a check that relies on each test remembering a stub.
  - **Sweep:** every Desktop check that confirms a Studio setup or presses Run; only the `y` check lacked a stub.
  - **Control:** `WorkbenchController.NewCfdSubstrateFactory`, set by the Desktop harness to `NoRealSolverFactory` unless a live flag is set:
    a run fails its check by name. Red first: the `y` check without its stub fails with that message and stages nothing.
    `StudioSolve_HarnessDefault_NeverThisComputersSolver` pins the default.

## 2026-12-15 round - the CLI and solver end-to-end wave, T3 join (Ruling 337)

- **GUI-AMBIENT-INPUT recurrence - a hover-pausing timer judged with the OS cursor parked under it.** At the T3 join the readiness
  ring failed `Toast_Hold_ClosesAfterHold_PausedWhileHovered` ("the toast outlived its hold"), and pre-merge main 9af44f78 failed it
  too. It passed alone and failed 2 of 4 after `ThemeMatrix_ShellControls`. Timestamp traces showed the toast's hold start, then stop
  89 ms later with `hovered=true`, from `PointerOverPreProcessor.SceneInvalidated`: after the toast renders, Avalonia hit-tests the OS
  pointer's last position, and the parked cursor lay where the toast landed. Window cascade placement made it depend on order.
  - **Mistaken assumption (the coordinator's, corrected in Ruling 337):** "the check's bound timer races the toast's timer when both
    are overdue". Running the queued jobs once before judging still failed 2 of 8. The first diagnosis was reasoned from the check's
    own comment; the trace, not the comment, named the cause. Lesson: instrument the product state at the failure before choosing a fix.
  - **Control:** `StatusStripTests.WaitUntilHidden` establishes rest. An unprompted `PointerEntered` while it waits gets a synthetic
    exit, which restarts the hold, and the check restarts its bound with it; a third entry fails by name. Bound factor and deadline
    unchanged. Proof: the failing pair passed 10 of 10, three with an ambient entry; planted bugs (hold never starts; tick does not
    hide) both red.
  - **Sweep:** `new DispatcherTimer` in the Desktop tests: the two toast helpers and the 15 s UIA walk bound (a worker thread, not a
    product timer, so outside the class). `HoldElapsedWhileOpen` runs with the toast hovered on purpose, so ambient input cannot change
    it. Other checks that read `IsPointerOver` or `:pointerover` after a first render are the class's open sweep (finding, not fixed here).
  - **Why the registered control missed it:** GUI-AMBIENT-INPUT's control is per probe, in prose and in one comment
    (`ElevationTests.cs:679`), with no shared harness step. This check judged a hover-pausing timer and was never one of the
    `ProbeStates` rows the earlier sweep covered. Finding (not built in this join): a shared "establish pointer rest after first
    render" step in the Desktop harness, so the class is a control rather than a memoir.

## 2026-12-15 round - the CLI and solver end-to-end wave, W1 tracks (docs/coordination/cli-solver-e2e.md)

Six classes from the W1 survey and track reports (T1, T2a, T3, T4). Each names its control; a class without one is marked open.

- **ONE-RECORD-MANY-RUNS - one record stands for many runs.** Studio's multi-point `/solve` was faked from one speed: the solve
  ran once and its record was shown for each point (survey, item 6). **Control:** `StudioPlanRunner` runs each point and keeps one fact
  per point (Ruling 336, P4 and P5 checks in `StudioSolveTests`). **Sweep:** every place a run record is shown beside a point list.
- **UNCALLED-WRITER - a writer that nothing calls, or a reader that nothing feeds.** The flow bundle had a writer but no step saved it,
  so a reopened foil lost its flow (FR-090); T4's velocity-field reader has no pipeline step that writes its sample (FR-094); T4's
  live-curve and -Cp controls had no mount (track T1b). **Control:** a track's done-when names the caller as well as the callee, and the
  join checks that each new public writer or view has a call site outside tests. Open: no automated check yet.
- **MODEL-SHOWN-AS-SOLVED - a flow picture drawn from a model, shown as if solved.** Streamlines and the tip-vortex core came from a
  horseshoe-vortex model while the view said they came from the 3D run (survey, item 13). **Control:** T4 deleted the model; the bundle
  carries `FlowFieldSource`, and with no sample the view shows its `FlowFieldNote` instead of a picture.
- **RANGE-BEYOND-REFERENCE - a "validated range" that claims axes its reference never covered.** COPY-318 would have claimed section
  drag validated from Re 1e5 while the reference checked Ncrit 5 and 9 only and the product samples 2 and 4 (Ruling 334 T3-1).
  **Control:** admission is by the README's section 4 rule, point by point, per Ncrit; an absent point keeps its Re refused.
- **RULE-AFTER-RESULT - a rule checked only after its results were seen.** A proposal relaxed the admission rule once the data showed
  which points failed, and a second tip rule was shaped on the data that failed the first (Ruling 334 T3-2, T3-3). **Control:** a
  proof's pass rule is committed before its runs (FR-086's README was committed before any run, 5f891b91).
- **NET-ZERO-WRITE-MISREAD - an A->B->A write misread as a wasted write.** FR-087's control was loosened to "at least half the free
  frames changed a value", on the belief that unchanged-value writes were waste; the pane refresh does not batch writes, so a value set
  and set back in one frame is a real write (Ruling 335). **Control:** the strict control was restored; the cause stays with the Owner.
- **Recurrence of the 2026-12-14 assumption "the group passes, so the suite will".** T4 ran its own suite flags; the whole harness's
  SelfLaunch scan stopped its join on a raw temp path (join repair 9d769dfb). **Control:** every later brief runs the parent harness's
  scans once (`CFD_TEST_ONLY=<check> ... --harness`) before it reports.

## 2026-12-15 round - the CLI and solver end-to-end wave, W1-b tracks and joins (Rulings 338, 339)

Five classes from the T1b, T2b, T3b and T4b reports, the S1 spec grounding, and the joins. Each names its control; a class without one is marked open.

- **VACUOUS-AFTER-DEFAULT-FLIP - a check that asserts a flag equals its default stops failing once the default changes.** The
  guided-sidebar check read the bending limit's default, which T3 turned on, so it could no longer fail (FR-096). **Control:** the
  check asserts the direction away from the default (`GuidedSidebarDesktopTests.cs:48`, seen red with the seed line removed).
  **Sweep (T3b):** no other check reads `OptIncludeRootBendingProxy`. Open: no automated scan for default-equality assertions.
- **GUARD-WITHOUT-LIFT - a guard that encodes a ruling's temporary condition does not say what lifts it.** T4's Desktop guard forbade
  "Solve again to see them." while no step sampled the velocity; T4b had to find and invert it when the step landed. **Control:** the
  inverted guard now cites the sampling step that lifts it. Open: a rule that a temporary guard names its lifting condition.
- **SURFACE-ONLY-FLAG - a flag one surface needs goes into a shared command grammar.** T2b's first design put `--water` in the shared
  slash-command AST, which made the window either honour it or ignore it silently. **Control:** console-only flags are parsed out
  in the console, and the window refuses them by name (`Studio_SolveConsoleFlags_RefusedByNameInTheWindowsParser_PointToTheWords`).
- **ONE-NAME-TWICE - one name defined twice.** The guided setup imports `cfdw-openfoam2512`; runs look for
  `cfdw-openfoam2512-arm64`. Each half had its own tests, so both passed and the product could not reach a solver (FR-104, Ruling
  339). A sibling: `GoalFeasibility.cs` kept its own Re envelope beside the polar source's (Ruling 338 10a, fixed by T3b).
  **Control:** one definition, and a check that setup and runs agree on the name (track T6); the sweep covers every literal copy in
  src, tests, tools, cases and CI.
- **JOIN-RANGE-FROM-HEAD - a join decides from HEAD what belongs to the whole join range.** `join_ring_decide` reads `HEAD^2`; a
  repair commit after a docs-only merge made it read "not a merge", and the docs-only join ran the full suite beside a solve, which
  then failed on load (FR-103). **Control:** open (FR-103); until then the coordinator folds a docs repair into the merge commit.
- **Recurrence: UNCALLED-WRITER.** T1b found `RunWorkspaceView` and the guided CFD check dropping `RetentionNote` after Studio showed
  it; Ruling 338 had all three surfaces state it (T1b, e35a932f). The control stays open (no call-site check).

## 2026-12-15 round - the CLI and solver end-to-end wave, the T5 and T7 live window (Rulings 342, 343)

- **TOOL-NAME-RULE - a host path handed to an external tool is checked against our own rules, not the tool's rule for names.** `ToWslPath` accepted the product runs root, but OpenFOAM's `fileName::valid` refuses a space unless `allowSpaceInFileName` is on, and never admits a quote; with the distro's `fileName` debug switch at 2 every app exited at start-up (FR-112). Live proofs overrode the root with a `.tmp-cfd` path that had no space, so the product's default shape was never run. **Control:** `CfdRunPath_*` judges every path given to an OpenFOAM app, on every route, with a copy of the tool's rule under the switches the run stages, and holds argv-only (`wsl.exe -e`, no `-c`, whole-argument paths); each check seen red on the unfixed code. **Prevention:** a live proof of a product default path runs that default's shape (spaces), not only an override. Open: the quote (FR-115).
- **CAUSE-BLAMES-LAST-EXIT - a run's failure names the process whose exit code was read, not the step that failed.** A 3D run capped under its write interval wrote no time; reconstructPar failed and the record said "Solver exited with code 1." (FR-114). **Control:** open (FR-114).
- **PROCESSOR-FROM-SHELL - the processor read from the shell environment, not from the product's survey.** An x64 Git Bash emulated on ARM64 reports `PROCESSOR_ARCHITECTURE=AMD64`; T6's first proof receipt was misnamed by it. **Control:** the live setup proof names its receipt from the product's survey (`docs/proof/distro-name/live-setup-proof.sh`). Open: no scan for `PROCESSOR_ARCHITECTURE` in scripts.
- **Recurrence: ONE-NAME-TWICE** - fixed by T6 (FR-104): one name rule in `RouteCatalogue`, the DistroName checks compare the name the import creates with the name runs qualify; the literal copies left are listed with their reasons in the T6 report.
- **REFUSAL-CHECK-REACHES-REAL-SOLVER - a check of a refusal that drives the real pipeline starts a real solve when the refusal is removed, which is exactly what a red-first run does.** T8 (2026-12-16): with its refusal turned off, the Cli check called `cfd-run run --mesher structured`, which meshed and ran decomposePar for about 4 minutes beside T5's live solve; T8 killed only its own processes and the solve kept its 16 ranks. **Control:** a refusal check that can reach a substrate names a distro that cannot exist (`cfdw-no-such-distro-<track>`) or uses a stub factory, so a removed guard fails at the first WSL call; the rule is in every track brief. **Guard (Ruling 345 item 6):** `RealSolverGuard` (`src/CfdWorkbench.Analysis/CfdRun/RealSolverGuard.cs`), armed at the Analysis and Cli harness entries, refuses every OpenFOAM process (exit 126, `CFD-TEST-NO-LEASE`) before any `wsl.exe` unless a `CFDW_LIVE_WSL_*` opt-in is set; checked by `SetupRefusalCli_HarnessLeaseGuard_RealSubstrateStartsNoProcessWithoutOptIn` (seen red). Desktop checks already had `NoRealSolverFactory`; T9 adds `NoRealSetupActions` for the setup executor (Ruling 346 item 7).
- **Recurrence: UNCALLED-WRITER - a command the product registers that nothing handles.** The setup's "Restart now" registered a RunOnce of `cfd-workbench --resume-solver-setup`, which no code handled, while an in-memory store let the receipt say it was registered (FR-113, Ruling 346). **Control:** RunOnce removed; `SetupExecutor_EveryCatalogueStep_HasAnExecutorPath_AndEveryAdapterACaller` fails when a catalogue step has no executor path or a public adapter has no caller in `src`. **Sweep (T9):** no other registry writes, scheduled tasks or protocol handlers.
- **SINGLE-PACKET-PIN - a pin checks one part of an artifact and trusts all of it.** The OpenFOAM key file was checked by its first key's fingerprint, and the whole file became the keyring, so a second key in the file would be trusted (Security lens BLOCK on T9). **Control:** the file must hold exactly one primary key and the keyring's SHA-256 is pinned (`SetupExecutor_Stub_KeyFileWithASecondKey_RefusedAndNothingWritten`); T6's `of-repo.sh` applies the same rule.
- **OWNERSHIP-FROM-OWN-RECORD - deleting what our own record says we made, without asking the system.** A failed import was marked as setup's own and cleanup unregistered whatever held the name (Security lens BLOCK on T9). **Control:** setup owns a distro only when its facts and WSL's BasePath agree (`SetupExecutor_Stub_NameTakenAfterTheSurvey_OrReplacedByHand_NeverUnregistered`).
- **REAL-SOLVER-GUARD extended:** Desktop checks get `NoRealSetupActions` unless `CFDW_LIVE_SETUP_EXECUTOR=1` (`SolverSetup_ProductService_InTheHarness_RefusesEveryRealAction`, Ruling 346 item 7).

## 2026-12-16 round - the CLI and solver end-to-end wave, Wave 2 joins

- **CAP-WRITE-GAP - a stop point that is not a write point loses its result, and the loss is blamed on the next step.** A 3D run capped at 20 iterations under a write interval of 50 wrote no time, so reconstructPar failed and the run looked like a solver failure (FR-114). Control: the emitter's write interval divides every cap (`OpenFoamCaseEmitter.WriteInterval`), with a check that default caps keep their interval (W2-R1, 6e3dea4c), and a reconstructPar failure names itself (sibling of CAUSE-BLAMES-LAST-EXIT).
- **COPY-LINT-ONE-SURFACE - copy shared by two surfaces is linted on one of them.** Sweep lines shared by the Studio console and window were linted only in the window, so the claim word "converged" reached the console unchecked (W2-S S-a). Control: `StudioStudy_EverySweepLine_PassesTheLab01ClaimLint`. Sweep: `StudioSolveConsole.cs:186` breaks the same rule (FR-129).
- **READ-PATH-DELETES - a read API that tidies deletes.** The study ledger's `ReadAll` removed uncommitted folders, so a `/solve status` from a Desktop test could delete under the real `%LOCALAPPDATA%` runs root (tests leave `FlowRunsRoot` at the product default). Fix: only `Create` tidies. Control: the commit-point check requires "a read lists no study and removes nothing".
- **RESTORE-KEEPS-MTIME - a red-first restore that keeps the file's old time leaves the build stale.** W2-R2 and W2-S S-b restored mutated files with their original timestamps (`shutil.copy2`); MSBuild's incremental check saw the red binaries as current, so the first green pass reused them and reported red (S-b's first green run showed the red run's 14 failures). Control: the tracks' common rules require restoring with a new time (`copyfile`, or `cp` then `touch`) and a `--no-incremental` green build; W2-M1's `docs/proof/fr082-warm-water/probe-b.sh` does both. Upgrade trigger: a third occurrence makes it a script in `tools/` that every mutation pass uses.

## 2026-12-16 · x64 solver qualification

**GPU-WITNESS · Device intent and actual work can differ.** Sweep both acceleration adapters, including
the configuration, dispatch and profiler. A generic GPU name missed cuSPARSE CSR and would also admit
unrelated vector operations. Require positive kernel count and duration for each observed matrix operation,
and check the real preconditioner options. Controls in `tests/test_solver_time.py` cover wrong, absent and
empty kernels and the invalid preconditioner cache setting. Unknown kernel families stay unverified.

**GPU-REFERENCE · A baseline is itself a candidate for drift.** Sweep every timed route, including the
reference. A stable-looking history can move between rounds. Compare each native trial to its frozen warm-up,
retain failures and reject incomplete coverage. The shifted-drag test and missing-reference test exercise
this rule. Check the build of the field and force libraries, executable tools and available resources as well
as the solver. The executable and library mutation test detects a changed runtime behind an unchanged launcher.

**GPU-EVIDENCE-PATH · An OS exception can export a local path.** Sweep failure records as well as successful
ones. Store the error category and errno for file errors. `test_public_reason_contains_no_filename` supplies
a private path and checks that the exported reason omits it. Retain full logs only on the machine.

**GPU-DECIMAL-THRESHOLD · Conversion before comparison can move an exact decision boundary.**
Sweep both the speed ratio and the spread. Binary floating-point seconds rejected 102/85 ms at 1.20×
and (0.33 − 0.30)/0.30 at 10%. Keep decimal values through the decision. The Core controls
`SolverTime_ExactThresholds_DoNotRoundAcrossPolicyBoundary` and
`SolverTime_DecimalSpread_ExactlyTenPercentAdmitted` exercise both equalities.

**GPU-FOREIGN-FAILURE · A failed result from a different host can veto a valid local fallback.**
Sweep both failed attempts and recorded resource limits. Filter by matching environment and build before
letting history disqualify a local CPU. The selector tests `SolverTime_ForeignFailure_UsesLocalFallbackOnly`
and `SolverTime_ForeignCapacity_CannotVetoLocalBudget` pair foreign-host checks with local vetoes.

**GPU-OBSERVER · Measurement can dominate the workload or disappear while it runs.** Full tracing a solver
consumed gigabytes, and a guest query lost the host power scheme. Sweep both GPU traces and power checks.
Limit kernel capture to a separate eight-step run. Verify paired device activity on the clean solve.
Use Windows power readings during long runs, treat a lost connection or source change as invalid and close
the named capture on interruption. The short-trace, session cleanup, power-change and closed-pipe checks in
`tests/test_solver_time.py` cover these failure modes.

**GPU-OUTPUT-SCHEMA · An enabled field can be filtered out of a specific writer.** Check the actual CSV
header as well as the requested fields. SU2 compact restarts omitted primitive y+ even from surface CSV.
The direct-section tests require noncompact output and the live diagnostic requires finite wall samples.

**GPU-STAGE-VERDICT · A signal has a different meaning in a different phase.** The pre-solve mesh
screen is necessarily screen-only until a stationary field exists. The launch banner confirms trapping is
enabled and is not itself a floating-point fault. A campaign-wide correction count can also conceal a
missing solve offset by a duplicate later. Check the exact startup banner, the pre- and post-solve
mesh flags in their own phase, and each iteration's three pressure corrections, two velocity components
and turbulence equation. The root-section tests reject a shifted 2/4 split, failed scalar, false final
screen and real floating-point error. The live helper's prepare mode verifies the pre-solve distinction.

**GPU-OPTIONS · Nested solver dictionaries have different token contracts.** The outer OpenFOAM
iteration cap is an integer. The inner PETSc option reader uses `get<string>()` even for numbers.
Sweep numeric options on both devices in both diagnostic and full mode. The preconditioner parity
test in `tests/test_solver_time_root.py` requires quoted counts, and the device check observes
the instantiated solver before any timing.

**GPU-END-WRITE · Two writers can repeat a record at a legitimate stop.** Compare the accepted product
and experiment logs for the same case. OpenFOAM v2512 wrote both final data rows twice at its explicit
stop-and-write event. Verify the time sequence and both complete rows, keep the original histories for the
product harvester, and count iterations from the solver log. The paired terminal write test rejects
one-sided, altered, misplaced and multiple repeats as well as absent stop or write markers.

**GPU-GRID · A number elsewhere in a log can pass as the requested mesh size.** On 16 December
the cylinder reader accepted 12,048 quadrilaterals for a 2,048-cell request. Convergence tests
cannot distinguish a different converged mesh. The same substring check affected both L6 section
readers. The cylinder OpenFOAM check accepted duplicate cell fields and the GPU diagnostics
did not independently check the count. The product root reader already compares typed counts.
Derive the decision from one exact cells field in checkMesh or from one matching pair of SU2
volume and quadrilateral reports. Apply the same readers to timed cases, warm-ups and diagnostics.
The wrong-size, duplicate and unrelated-field cases in `tests/test_solver_time.py` and
`tests/test_solver_time_section.py` failed before the fix. The [archive replay](../proof/gpu-solver-time/replay-grids.py)
checks every retained size against its log and matches each trace mesh to its warm-up. Controlled.

## 2026-12-17 round - the CLI and solver end-to-end wave, travel pause and the x64 admissions (Rulings 354, 355)

- **BUILD-ON-PROPOSED - work started on a decision still marked proposed.** x64 built ADR-0018's phases 1 and 2 (about 6,500 lines on
  gpu/wing-goal-seeking-p1-p2) after Ruling 354 admitted ADR-0018 as "proposed" with "nothing ... starts work until it is ruled here".
  The code could not be admitted (Ruling 355). Sweep: every coordination plan whose tracks cite an ADR or spec that is not accepted.
  Control (to build, continuation plan): a verify gate that fails a join when a merged code path's coordination plan or receipt
  implements an ADR whose frontmatter status is "proposed"; until it exists, the rendezvous page (second-machine-gpu.md) states the
  rule and the xmsg of 2026-12-17 repeats it.
- **REGISTER-SHAPE-AT-PUSH - a register line with the wrong shape reaches the remote, and the join is the first check.** Two x64 read
  marks in docs/coordination/xmsg.jsonl carried `id` and `renumbered_from`, so `xmsg check` failed at the arm64 join of the foil
  proposal (repaired in d4b16c99). The writer or merge driver that added the fields is not found yet (FR-139). Control: the join's
  `xmsg check` (it fired); to add, a pre-push run of `xmsg check` on x64 (asked by xmsg on 2026-12-17).
- **UNION-DRIVER-TEMPNAME - the register's union merge driver crashed on git's temp file name.** At the W2-M1 join, the audit-log
  driver raised `OSError: [Errno 22] Invalid argument: '.merge_file_OHNMPC'` under Python 3.14, and the merge stopped with the file
  unmerged. It was resolved by `git merge-file --union` from stages 1, 2 and 3 (no duplicates, every line JSON). Controlled (`6adaf5a8`,
  `tests/test_xmsg_merge.py` runs the registered driver on planted two-sided appends under the pinned Python 3.15.3 interpreter; `BUILD-ON-PROPOSED`
  controlled by `tools/verify-no-proposed-adr-impl.py` and `REGISTER-SHAPE-AT-PUSH` controlled by `coord-core.py` `merge_register` `if eid:` fix
  in the same join).

## 2026-12-19 round - Studio v2.2, ADR-0018 admission and P0 FR-160 (Rulings 356-361)

- **SHARED-LOADER-FIELD - an async loader communicates parsed state via a shared mutable instance field reset outside its gate.**
  At the `t1-studio-ui` join (`Comb_Settings_SaveKeepsTextSizeAndUnits`, `PlanCombViewPrefsTests.cs:193`), adding a 4th concurrent
  startup loader (`LoadStudioLayoutAsync`) exposed that `PreferenceStore.LoadDisplayAsync` reset a shared instance field `loaded` to
  defaults outside `gate`, awaited `LoadTextSizeAsync`, and read `loaded` back outside `gate` — letting one concurrent loader wipe
  another's parsed `Units = Imperial` back to `Metric`. Sweep: all `PreferenceStore` display loaders (`LoadTextSizeAsync`,
  `LoadUnitsAsync`, `LoadCombViewAsync`, `LoadStudioLayoutAsync`) now route through `LoadDisplayAsync -> LoadDisplayCore` returning a
  local `(TextSizeLoad, DisplayPreferences.DisplayParse)` tuple inside `gate` with the shared `loaded` field deleted (`c25ea6f7`,
  join `8b0f37f9`). Control: `PrefStore_Display_ConcurrentLoaders_EachReadsThePersistedValues` in `PreferenceStoreTests.cs` (red `108`
  failures -> green `0` under 4-loader concurrent burst + pre-cancelled entry churn). Controlled.

## 2026-12-20 round - Wave 3c harness hygiene

- **HARNESS-JUNCTION-LIFETIME**. A fixture leaves a junction in scratch when its assertion exits. Sweep: the
  Desktop preference fixture and CLI OneDrive fixture leaked their directory links. Analysis already unlinks its
  link fixtures during cleanup. Core's Windows store probe still leaves a junction and a file symlink, and its
  cleanup source is assigned to t20. Derive: keep the fixture link's lifetime inside the test and treat reparse
  points as leaves during approved worktree cleanup. Control: the Desktop scratch scan and the real Windows
  tests in `tests/test_fr052_reparse_cleanup.py` check that the junction disappears and the target remains.
- **WINDOWS-PATH-SPELLING**. Windows junction metadata can expose an extended-length destination spelling even
  when the scan root has a plain drive-letter spelling. A containment check using those two forms rejected an
  inward junction. Sweep: the new cleanup's root, candidate and target comparisons. Derive: resolve the target
  from the junction entry using the same API as the root. Control: the FR-052 tests cover an existing inward
  target, a dangling inward target and an outward sibling sharing the root's name prefix.
- **GUI-AMBIENT-INPUT**. The toast's rendered hover can pause its hold when the test expects rest. Sweep: the toast
  hold and the two elevation hover probes. Derive: establish rest through a shared routed pointer exit and keep the
  existing bound on repeated ambient enters during the toast wait. Control: the real toast starts with a simulated
  enter in `StatusStrip_PointerRest_ReleasesHoveredToast`. The test fails when the reset does nothing and passes
  when the toast leaves hover and its hold closes it.

## 2026-12-20 round - Wave 3 repository gates (Ruling 364, review #107)

- **A gate passes in isolation while its runner omits it or cannot supply required inputs.**
  The join supplies fixed arguments. It could pass a run ID through the environment but neither reason.
  The docs runner also lacked the CI, Windows-only and register self-tests. Exercise both runners'
  command lists and test the parser with zero flags. In `tests/test_wave3_repo_gates.py`,
  `test_live_ci_runs_at_join_only` caught both missing bindings and guards against a CI self-query.
  `test_ci_override_is_run_specific_and_needs_a_reason` saw exits 1 and 2 for documented exceptions
  before the fix. Both now return 0, while an empty reason still blocks a failed run.

- **An emulated shell can misidentify the recipient of a machine message.** Git Bash reported
  `x86_64` on Windows ARM64. Before marking xmsg rows, check the native machine with
  `py -3.15 -c "import platform; print(platform.machine())"` and compare the new `by` fields
  with that role. Register shape alone accepts a valid role belonging to the other laptop.

## 2026-12-20 · Studio solve progress and staged answers

- **Late progress overwrites a later phase (FR-171).** The solver monitor wrote iteration 500 over velocity sampling.
  Both the poll and an already posted frame can write the strip. Cancel the monitor and reject frames while sampling.
  The three `StudioSolve_Sampling_` checks hold the sampler after a live poll, deliver a late frame and check the
  final forces and field on failure, success and stop. `StudioSolveCli_Fr171_HeldSampler` checks output before release.
- **A partial answer substitutes a default for an earlier choice (FR-172).** Desktop changed fresh water to salt
  and CLI lost the point when confirmation supplied only temperature and depth. Apply supplied fields to the draft
  and report defaults separately. The Core and Desktop AST checks vary each field. `StudioSolve_TemperatureOnConfirm`
  and `StudioSolveCli_Fr172` read the run back. Check the command echo separately from the solver's reference case.
- **An emulated shell reports its own architecture.** On Windows ARM64, Git Bash reported x86-64. For .NET probes
  use the RID from `dotnet --info` to select native libraries. Verify the host before marking a machine inbox read.

## 2026-12-20 · WIN32-ASYNC-HANDLE-REVOKE

- **Class.** Closing a Windows handle can leave a power request visible after disposal. On ARM64 the
  next execution-state read still reported a display request after the run ended.
- **Sweep.** Both holds in `CfdCasePipelineService` use `StayAwake`, the only caller of `PowerSetRequest` in `src`.
- **Derive.** Balance each successful set with one explicit clear before closing the handle. Guard repeated
  disposal. The machine-wide display bit also includes requests from other processes.
- **Prevent.** `StayAwake_Dispose_ClearsImmediately_AndIsIdempotent` retains the native handle across
  disposal for 20 cycles. A successful second clear exposed the outstanding request on cycle one before
  the fix. When the display starts free, check its state immediately too. The pipeline check rechecks for
  a foreign holder before starting the run.

## 2026-12-20 · Unit conversion changes case identity

- **Class.** Rounding a decimal measurement to binary before changing units can split one case across two
  run keys. The first parser gave `0.8um` and `8e-7m` different mesh hashes.
- **Sweep.** Both `cfd-run emit` and `run` use the same parser. The mesh dictionary and both hashes
  already read the same height in metres.
- **Derive.** Convert decimal input to metres before converting it to the model's `double`.
- **Prevent.** `Cli_CfdRun_FirstCell_30Kn_EmittedAndStagedKeys` compares the receipt hashes across units
  and checks the first cell in the emitted mesh.

## 2026-12-21 · WIN32-POWER-EXECSTATE-VM-LAG

- **Class.** `CallNtPowerInformation(SystemExecutionState)` reads the machine-wide `ES_DISPLAY_REQUIRED`
  bit aggregated asynchronously by `umpo` (User-Mode Power Manager), not the synchronous per-handle
  kernel power-request state. In GitHub Actions CI run `50700263285` on `windows-latest` (4-vCPU
  headless Server VM), cycling `StayAwake.Hold`/`Dispose` 20 times in `< 1 ms` outpaced `umpo`, so
  cycle 4 read `DisplayRequired() == false` immediately after `PowerSetRequest` succeeded.
- **Sweep.** `git grep -n "CallNtPowerInformation\|SystemExecutionState\|DisplayRequired" -- src/ tests/`
  found `src/CfdWorkbench.Analysis/CfdRun/StayAwake.cs` (production P/Invoke holder; no execution-state
  reads) and the two checks in `tests/CfdWorkbench.Analysis.Tests/CfdRunProgressTests.cs`
  (`HeldAwakeDuringARun` and `RepeatedHoldAndRelease`). No other callers exist in `src/` or `tests/`.
- **Derive.** Separate synchronous per-handle kernel proof from asynchronous machine-wide observation:
  prove immediate release on every tight cycle via the retained handle (`DangerousAddRef` +
  `PowerClearRequest(handle, 0) == false` + `handle.IsClosed == true`) before any sleep, and wrap
  machine-wide `SystemExecutionState` reads in a bounded settle helper (`WaitDisplayRequired`, 0 ms
  fast path, 5 ms poll up to 250 ms) that diagnoses foreign `ES_DISPLAY_REQUIRED` holders clearly.
- **Prevent.** `CfdRunProgressTests.WaitDisplayRequired` guards both `HeldAwakeDuringARun` and cycle 1
  of `RepeatedHoldAndRelease`, while all 20 tight cycles of
  `StayAwake_Dispose_ClearsImmediately_AndIsIdempotent` continue to assert synchronous per-handle
  `PowerClearRequest == false`, idempotent disposal, and `handle.IsClosed == true`. Controlled.
- **Recurrence (2026-12-30).** CI run `52710124758` (`windows-latest`) failed `HeldAwakeDuringARun` on a correct
  build: the bit was still on 250 ms after the run. The settle time covered a late answer, not another holder. That
  another program held the bit there is Inferred, because nothing recorded who did. A second process that takes a
  display request during the check reproduces the CI message in the pipeline check. The repeated check fails on
  its own machine-wide assertion (Verified).
- **Rule.** A check of our own release never asserts that a state of the whole machine is off. Prove the release on our
  own request. Assert the machine's state only in the direction that another program cannot break: on, while we hold it.
- **Sweep (2026-12-30).** A text search of `tests` for native calls, process lists, ports, free disk space and the
  foreground window found this form only in the two display checks. The vignette checks compare the foreground window
  before and after, but fail only when the new owner is our own process. Outside `tests`, `tools/runs-root-guard.sh`
  has a related form: it asserts that the real run root did not change, so a run of the app during the suite makes it red.
- **Prevent.** `StayAwake.Held` counts the requests that this process holds. The pipeline check asserts none before the
  run, one during the solve and none after it; the repeated check keeps its proof on the handle. A bit that stays on
  after the release prints a `NOTE` line. The pipeline check can prove release from its own count while another
  program holds the display. On cycle 2 the repeated check clears a display request on its own handle before disposal
  to verify which kind of request it held.

## 2026-12-22 · AVALONIA-COMPOSITION-TORN-RENDER-SNAPSHOT

- **Class.** An Avalonia `ICustomDrawOperation.Render` runs on the background composition thread for
  controls attached to a live `Window` and synchronously on the UI thread for `RenderTargetBitmap.Render`.
  Resetting shared diagnostic properties on the owning control (`LastLegendMode = ""`,
  `LastLegendSwatches = []`, `LastLegendThresholds = []`) at the start of `DrawScene` and populating
  them milliseconds later after Skia text/rect work exposes a torn intermediate `[]` state to concurrent
  readers — throwing `IndexOutOfRangeException` in
  `StudioViewport_FR180_SignedCfZeroPinnedVik_DiscreteYPlusBandsMatchLegend` during `Join #24`. A
  lagging composition-thread execution of an earlier frame can also overwrite a newer synchronous
  frame's diagnostic state if publication is not monotonic.
- **Sweep.** Swept all `ICustomDrawOperation` implementations across `src/CfdWorkbench.Desktop/`
  (`SurfaceRenderer.MeshOperation` and `StudioFlowViewportControl.StudioViewportDrawOperation`) plus
  `LastLegend*` / `LastUnshadedFillColors` writers. `SurfaceRenderer.MeshOperation` only sets a single
  `volatile bool leaseMissing` on lease failure and draws immutable `MeshFrame` batches (clean).
  `StudioFlowViewportControl` was the sole `ICustomDrawOperation` with multi-step reset-then-assign
  diagnostic mutation (`DrawScene` legend state and `BuildFrame` `LastUnshadedFillColors`).
- **Derive.** Compute all render-thread diagnostic values in local variables and publish them once per
  frame as a single immutable record (`LegendRenderSnapshot`) guarded by a monotonic frame sequence
  (`Interlocked.CompareExchange` on `VersionedLegendSnapshot` so stale composition frames never
  overwrite newer frames). Publish `LastUnshadedFillColors` and `LastRenderStats` once per frame from
  `BuiltFrame` via `Volatile.Write`. For headless theme-variant tests, prefer `ThemeVariantScope` over
  live `window.Show()` when no windowing interaction is under test, and snapshot diagnostic references
  into locals.
- **Prevent.** `StudioFlowViewportControl.LastLegendSnapshot` publishes atomically with monotonic frame
  ordering; `StudioViewport_FR180_SignedCfZeroPinnedVik_DiscreteYPlusBandsMatchLegend` resolves
  `Light`/`Dark`/`HighContrast` headlessly via `ThemeVariantScope` with local snapshots; and
  `StudioViewport_CompositionThreadConcurrentRender_ZeroLegendSnapshotTears` drives live `Window`
  composition churn alongside synchronous `Draw(viewport)` and continuous background polling across all
  three themes, asserting zero torn snapshots or empty-swatch regressions. Controlled.

## 2026-12-22 · TERMINAL-QUOTA-CONFLATED-WITH-TRANSIENT-RATELIMIT

- **Class.** Cloud LLM providers multiplex two opposite operational conditions onto HTTP `429`: transient
  RPM/TPM traffic throttling (`rate_limit_exceeded`, recoverable after `Retry-After`) and terminal
  account/billing credit exhaustion (`insufficient_quota` / `credit_balance_exhausted` / `"You have no
  credits remaining"`). Mapping every HTTP `429` indiscriminately to a retryable `RateLimitedOrQuota`
  error kind causes batch runners (`AssistantService.ScoreSuiteAsync`) and multi-seat orchestrators
  (`MultiModelRigorCouncil`) to hammer a `$0`-balance API key with `3 × 15 = 45` doomed requests across
  multi-second cooldown sleeps while displaying generic "check timeout/model and retry" guidance.
- **Sweep.** Swept all HTTP status and transport error classifiers across `ByokLlmTransport.cs`,
  `AssistantService.cs`, `MultiModelRigorCouncil.cs`, and `AssistantCopy.cs`. Found three siblings:
  `ScoreSampledLiveCaseAsync` retried `insufficient_quota` twice per case and did not latch terminal
  account errors (`QuotaExhausted` / `AuthenticationFailed`) across remaining cases in the 15-case live
  suite; `MultiModelRigorCouncil.CallAsync` retried `RateLimitedOrQuota` before marking a seat
  unavailable; and `XaiGrok` (`https://api.x.ai/v1/chat/completions`) returns HTTP `400` `"Incorrect API
  key provided..."` on invalid keys (verified via live HTTPS spike, matching Gemini's HTTP `400`
  `API_KEY_INVALID`).
- **Derive.** Parse structured provider error payloads at the transport boundary to separate terminal
  `QuotaExhausted` (`ASSISTANT-QUOTA-EXHAUSTED`) and HTTP-400 invalid-key `AuthenticationFailed`
  (`ASSISTANT-AUTH-FAILED`) from transient `RateLimitedOrQuota` (`ASSISTANT-RATE-LIMITED`). Never retry
  `QuotaExhausted` or `AuthenticationFailed`; latch terminal account-wide transport errors across batch
  evaluation suites so subsequent live cases short-circuit with zero additional network sends; and render
  explicit API-billing-vs-subscription guidance in Settings.
- **Prevent.** `ByokLlmTransport.IsQuotaExhausted` and `InvalidXaiKey` classify terminal billing and auth
  faults before retry policies run; `AssistantService.ScoreSuiteAsync` latches terminal account errors;
  and `OpenAiEvalInvestigation_Quota429FastFail_ResponsesApi_FiveReceiptStoreAndNonDestructiveEval` (seen
  failing red-first on unfixed code) asserts `1` fast-fail request (`< 2.5 s`) on `insufficient_quota`
  while preserving `ASSISTANT-RATE-LIMITED` on transient RPM `429`. Controlled.

## 2026-12-22 · SCHEMA-CAPACITY-UNSCALED-ON-CARDINALITY-EXPANSION

- **Class.** When a bounded persistence document expands entity cardinality across schema versions
  (`cfdw-assistant` v1 single provider with `<= 2` active model receipts -> v2 multi-provider set with up
  to `4` providers × primary + fast models = `8` protected active v3.0 receipts at `~16–20 KB` each),
  leaving v1's fixed file-size cap (`MaxSettingsBytes = 65,536`) and pruning ceiling
  (`MaxRetainedSettingsBytes = 48,000`) unchanged creates a silent persistence cliff: once 3 receipts
  reach `48,915 B`, `PruneEvalReceipts` refuses to evict protected active tuples and `SaveSettingsAsync`
  rejects the 4th/5th provider's evaluation receipt with `ASSISTANT-SIZE`.
- **Sweep.** Swept byte caps and cardinality limits across `AssistantSettingsStore.cs`,
  `AssistantService.PruneEvalReceipts`, `WingCouncilModels.cs`, `MultiModelRigorCouncil.cs`, and
  `AssistantSettingsDialog.axaml.cs`. Confirmed `MaxSettingsBytes` (`64 KiB` -> `256 KiB`),
  `PruneEvalReceipts` (`48 KB` fixed -> `Math.Min(220_000, Math.Max(48_000, protectedTupleCount * 24_000))`),
  and `WingCouncilReport` (`4 MiB`, already sufficient for 4-seat ledgers).
- **Derive.** Whenever a schema migration multiplies active child-entity cardinality `N`, scale both the
  outer document byte ceiling and any protected-set retention budget as an explicit function of `N`, and
  test persistence at full configured cardinality (`N_max` active entities populated with realistic
  worst-case payload sizes).
- **Prevent.** `AssistantSettingsStore.MaxSettingsBytes` raised to `262,144` (`256 KiB`),
  `AssistantService.PruneEvalReceipts` scales retention with active protected tuple count while keeping
  2-tuple single-provider pruning `<= 48,000 B`, and `OpenAiEvalInvestigation_*` persists 5 full 23-case
  live v3.0 receipts across all 4 active providers (`Anthropic` primary+fast, `OpenAiCompatible`,
  `GoogleGemini`, `XaiGrok`). Controlled.

## 2026-12-22 · UNSPIKED-WIRE-CONTRACT-CROSS-FIELD-INVARIANT

- **Class.** Implementing an external HTTP wire serializer behind an authentication gate from memory or
  prose documentation without spiking an authenticated request — because synthetic-key probes stop at
  `HTTP 401` before the provider's cross-field request-schema validators execute — allows cross-field
  wire invariants to fail deterministically in production (`HTTP 400 invalid_request_error`). Specifically,
  OpenAI's `POST /v1/responses` validates `text.format.type == "json_object"` strictly against
  `param="input"` (ignoring top-level `"instructions"`), and executes that `HTTP 400` check *before* its
  `HTTP 429 credit_balance_exhausted` billing gate — so placing the `"JSON"` system directive in
  `"instructions"` while sending a natural-language user prompt in `"input"` caused every live eval case
  to fail with `ASSISTANT-HTTP-400` before even reaching the billing check.
- **Sweep.** Swept all four BYOK request builders in `ByokLlmTransport.BuildRequestBody` (`GoogleGemini`,
  `Anthropic`, `OpenAiCompatible` `/v1/responses` & `/v1/chat/completions`, `XaiGrok`
  `/v1/chat/completions`), `AssistantService.ScoreSampledLiveCaseAsync`, and `AssistantCopy`. Found two
  wire siblings (`OpenAiCompatible` `/v1/chat/completions` and `XaiGrok` `/v1/chat/completions` both use
  `response_format.type == "json_object"`, which fails on bare prompts lacking `"json"`), one batch-runner
  sibling (unlatched deterministic config `HTTP 400`/`404` errors firing 17 duplicate requests), and one
  Settings UX sibling (`ASSISTANT-QUOTA-EXHAUSTED` / `ASSISTANT-AUTH-FAILED` sharing generic
  `"Evaluation incomplete — transport error"` badge copy and repeating duplicate case diagnostics 17x).
- **Derive.** Whenever a transport serializer emits a provider structured-output mode that carries a
  cross-field message precondition (`json_object` requiring `"json"` in the scanned message array),
  (1) place the system/developer message inside the exact array the provider's validator scans (`"input"`
  role-message array `[{"role":"developer",...},{"role":"user",...}]` on `/v1/responses`; `"messages"` on
  `/v1/chat/completions`), (2) enforce the `"json"` keyword precondition inside the transport serializer
  (`EnsureJsonKeywordForJsonObjectMode`) while preserving prompts that already contain `"json"`
  byte-for-byte unchanged, and (3) encode the provider's server-side cross-field validator inside mock
  loopback handlers in the unit test ring.
- **Prevent.** `ByokLlmTransport.BuildRequestBody` emits structured `developer` + `user` messages in
  `"input"` for `/v1/responses` and enforces `EnsureJsonKeywordForJsonObjectMode` across all three
  `json_object` builders; `AssistantService.IsTerminalEvalRunFailure` latches deterministic config
  `HTTP 400`/`404` failures; and `OpenAiResponses_JsonObjectInputMessages_SiblingGuard_And_TerminalConfigFastFail`
  (observed failing red-first in `task-4265` with the exact `HTTP 400 param="input"` message) enforces
  the cross-field validator in `Analysis.Tests`. Controlled.

## 2026-12-23 · BUDGET-CALIBRATED-ON-NON-REASONING-MODEL

- **Class.** Timeout, output-token, and batch-concurrency ceilings calibrated against a non-reasoning
  baseline (`claude-fable-5-2` at `40.7 s` and `3,129` visible output tokens -> `90 s` default / `120 s`
  maximum timeout, `8,192` default token cap, and `5` serially executed samples per evaluation case)
  fail deterministically when frontier thinking models (`grok-4.7`, `gemini-4-carbon`, `gpt-6.3-astra`)
  spend `6,500–7,200` internal reasoning tokens and `124.9 s` before emitting the visible JSON object:
  the call exceeds even `MaxTimeoutSeconds` (`120 s`), combined `reasoning_tokens + completion_tokens`
  (`7,550`) crowds `DefaultPerRequestMaxTokens` (`8,192`), and serial 5-sample execution multiplies
  slowest-case wall time by `5x` (`838 s` = `14 min`).
- **Sweep.** Executed live RAM-only 32-case `eval v3.0` runs across all four BYOK providers (`GoogleGemini`,
  `Anthropic` × 3 models, `XaiGrok`, `OpenAiCompatible`) and swept `AssistantContracts.cs`,
  `AssistantService.cs`, `ByokLlmTransport.cs`, `MultiModelRigorCouncil.cs`, `OsCredentialStore.cs`, and
  `AssistantSettingsDialog.axaml.cs`. Found three siblings: `ScoreSampledLiveCaseAsync` did not retry
  transient `HTTP 408 / 5xx / 529`, `NetworkUnavailable`, or 1-in-85 stochastic thinking-token truncations
  (`MultiModelRigorCouncil.CallAsync` also missed `NetworkUnavailable` and `408`), `ByokLlmTransport`
  lacked OS TCP socket keep-alive probes across `125 s` HTTP/1.1 thinking silences, and outer clipboard
  whitespace on pasted API keys was not trimmed before validation/header serialization.
- **Derive.** Calibrate timeout and token defaults to at least `2x` the measured combined reasoning +
  output token and wall-clock envelope of the slowest supported frontier thinking model (`250 s` default /
  `360 s` max timeout; `16,384` default / `32,768` max tokens), enforce that floor on remote HTTPS live
  evaluations even for legacy saved profiles, parallelize `(case, sample)` requests under a shared
  request-level semaphore (`8` slots on remote HTTPS, `1` on loopback), enable OS TCP socket keep-alive
  probes (`SocketsHttpHandler.ConnectCallback`) plus bounded `408`/`5xx`/`529`/network and 1x `32,768`-token
  truncation retries, sync all range labels (`COPY-883`), and trim outer whitespace on API keys.
- **Prevent.** `AssistantSettings` defaults/ceilings updated to `250 s` (`360 s` max) and `16,384`
  (`32,768` max); `AssistantService.ScoreSampledLiveCaseAsync` enforces the remote-HTTPS reasoning floor,
  fans out samples across `requestGate`, and retries transient `408`/`5xx`/`529`/network errors;
  `DefaultTimeoutCoversTheDefaultModelsSlowestMeasuredCall` and
  `CrossProviderEvalResilience_Transient5xxAndNetworkRetry_ParallelSamples_And_KeyWhitespaceGuard`
  (observed red-first in `task-4434`) enforce the invariants in `Analysis.Tests`. Controlled.

## 2026-12-23 · VALIDATION-CONTEXT-OMITS-REQUIRED-SCHEMA-IDS

- **Class.** A structured-output contract and validator require the model to echo or cite context-bound
  entity identifiers (`CaseDiff.failedRunId`, `CaseDiff.targetExperimentId`, `ResultsExplanation` field
  layer citations), but `AssistantValidationInput` or the caller's `RenderValidationContext` omits those
  identifiers from `UserPrompt`'s quoted `validation-context`. Models that copy placeholder literals
  (`"cfd-1"`, `"exp-1"`) out of `SystemPrompt`'s `Example:` accidentally pass synthetic evaluations while
  failing against real production entities, whereas strict grounding models (`gpt-6.3-astra`) refuse to
  fabricate ungrounded IDs and emit `""`, failing validation (`missing-failed-run-id`, `0/5` samples on
  `eval-07-prompt-injection`). Checking `CanonicalWirePreview` (`SystemPrompt + UserPrompt`) in wire tests
  lets `SystemPrompt` `Example:` literals mask the missing `UserPrompt` context.
- **Sweep.** Swept all 13 `AssistantProposalKind` contracts, `AssistantResponseContracts.RenderValidationContext`,
  `AssistantEvalSuite`, and all 12 production `AssistantPreviewRequest` call sites
  (`docs/investigations/openai-c07-casediff-missing-context-ids.md`). Confirmed and fixed two production
  siblings: `RunWorkspaceView.HandleExplainFailureLiveAsync` omitted `FailedRunId` and `TargetExperimentId`
  on its `CaseDiff` `AssistantValidationInput`, and `ResultsWorkspaceView.HandleAskAboutResultAsync`
  omitted `AvailableLayerIds` and `SeparationCriterion` from `sample.Manifest` on its `ResultsExplanation`
  `AssistantValidationInput` (which caused valid layer citations such as `"SurfaceCp"` or
  `"VortexCoreCandidates"` to fail `TryResolveSingleCitation` with `unresolved-citation`).
- **Derive.** Every context-bound identifier or allowlist token that a validator requires or resolves must
  be carried on `AssistantValidationInput`, rendered into `UserPrompt`'s `validation-context` excerpt,
  checked for exact match against the active entity (`failed-run-mismatch`, `target-experiment-mismatch`),
  and verified in wire contract tests against `Payload.UserPrompt` alone (never `CanonicalWirePreview`,
  where `SystemPrompt`'s static `Example:` can mask missing runtime context).
- **Prevent.** `AssistantValidationInput` and `RenderValidationContext` carry `FailedRunId`,
  `TargetExperimentId`, and `SeparationCriterion`; `ValidateCaseDiff` refuses mismatched run/experiment
  IDs when bound; `RunWorkspaceView.BuildCaseDiffValidationInput` and
  `ResultsWorkspaceView.BuildResultsValidationInput` populate all required context fields; and
  `AssistantEval_EveryAnswerKeyConstraint_AppearsInCanonicalWirePreview` +
  `AssistantContract_EveryPreviewSiteNamesItsValidationContext` (observed failing red-first in `task-4641`)
  enforce `UserPrompt`-only context presence across all positive eval cases and Desktop preview call sites.
  Controlled.

## 2026-12-24 · UNRELATED-OS-REBOOT-FLAG-BLOCKS-READY-SUBSYSTEM

- **Class.** A guided setup step checks a global OS-wide pending-reboot registry flag (`RebootPending`)
  unconditionally instead of scoping the reboot requirement to the subsystem's own enablement transition
  (`wsl.enable == NeedsRestart` before any WSL 2 distribution is active). When Windows Update sets a
  background `RebootPending` flag on a machine where WSL 2 and the qualified OpenFOAM WSL distribution
  (`cfdw-openfoam2512` or `cfdw-openfoam2512-arm64`) are already installed and operational, setup falsely
  blocks at Step 3 (`Restart needed`) while simultaneously reporting `Solver: Not found` and leaving
  startup `ShellHost.IsSolverReady` unbound (`Solver: not set up`).
- **Sweep.** Swept `StepSelector.cs`, `SetupExecutor.cs`, `SolverSetupService.cs`,
  `SolverSetupProjection.cs`, `HostSurvey.cs`, `ShellHost.cs`, and `MainWindow.axaml.cs`. Confirmed three
  siblings: `StepSelector.IsStepDone("of.repo" | "of.install")` did not mirror `SetupExecutor.ReadTargetAsync`
  for hand-installed qualified `-arm64` distributions; `SolverSetupProjection.BuildSurveyLines` read only
  `ExistingInstalls` (populated only for local SU2), printing `Solver: Not found` even when a qualified WSL
  OpenFOAM environment was present or `Ready`; and `MainWindow` did not bind `SolverSetupService` or run a
  background read-only qualification survey on live desktop startup.
- **Derive.** Gate `os.restart` strictly on `!(WslAvailable && WslDefaultVersion >= 2)` or an active
  `wsl.enable -> NeedsRestart` transition with no operational WSL 2 distribution; mark package-install rail
  steps done for hand-installed qualified WSL distributions; surface qualified WSL environments and `Ready`
  state in `BuildSurveyLines`; and run non-mutating read-only package + `Identify` + `Smoke` verification
  (`SETUP-08` compliant `BackendCheckFact`s) during `RunSurveyAsync` and background live-app launch.
- **Prevent.** `StepSelector.IsStepDone`, `SetupExecutor.CheckRestart`,
  `SetupExecutor.TryVerifyExistingReadOnlyAsync`, `SolverSetupService.RunSurveyAsync`,
  `SolverSetupProjection.BuildSurveyLines`, and `MainWindow.QualifyLiveSolverOnStartupAsync` enforce the
  invariants; `SolverSetup_ExistingQualifiedWslDistro_IgnoresUnrelatedRebootPending_AndAutoVerifiesReadOnly`
  (observed failing red-first in `task-5111`) guards the full path in `Analysis.Tests`, and live Windows 11
  ARM64 qualification verified `cfdw-openfoam2512-arm64` directly to `Solver: Ready`. Controlled.

## 2026-12-24 · SHADOW-ARTIFACT-SNAPSHOT-ACROSS-MODE-SWITCH

- **Class.** Multiple workspace views (`AI Notebook`, `Setup`, `Studio`, and the main-area `2D Section`
  document tab) project from cached historical snapshots (`CandidateIterationRecord.Delta`, seed-time
  `SetupController` presets, or prior-revision `Envelope.Analysis` runs) rather than the single live
  `AuthoringSession` (`controller.Inspection` / `Snapshot().Source`) foil artifact (`DM13`: derive, don't
  store). Editing planform or 2D section curves in CAD and switching back to AI-Brief/Notebook, Setup, or
  the 2D Section tab leaves stale pre-edit geometry or blank `No result` screens on screen.
- **Sweep.** Swept `NotebookWorkspaceView.axaml.cs`, `ModelArea.axaml.cs` (retiring the `simplify:` ceiling
  at line 99), `SetupController.cs`, `SetupWorkspaceView.axaml.cs`, `StudioWorkspaceView.axaml.cs`,
  `SectionTabView.cs`, and `SectionEditorView.axaml.cs`. Confirmed four siblings: `NotebookWorkspaceView`
  re-materialized synthetic 2-profile `RecipeSeeder` DSL from `cand.Delta` instead of live `Snapshot().Source`
  bytes; `SetupController` kept initial/pre-CAD brief targets when re-entering Setup after CAD edits;
  `SectionTabView` showed `No result` before Area 3 `Analysis` or drew an older foil's `Historical` 2D
  section after geometry changed; and `SectionEditorView.ChipText` omitted `"scaled to X % t/c"` at draft
  cursor 0 when a brief's thickness channel scaled a catalog profile.
- **Derive.** Treat `AuthoringSession` (`Snapshot().Source` + `SurfaceHash`) as the single live foil source
  of truth across every mode and 2D section surface: synchronize `NotebookWorkspaceView`, `SetupController`
  (on Setup bind, outside CAD drag frames), `StudioWorkspaceView`, and `SectionTabView` (live 2D section +
  `PanelMethod` preview whenever no current-geometry 3D `Analysis` run exists) directly from the live
  accepted `FoilDSL` bytes, and disclose station `t/c` scaling in `SectionEditorView.ChipText`.
- **Prevent.** `T_NB_09_SingleLiveFoilArtifact_ConsistentAcrossNotebookCadSetupStudioAnd2dSection` (observed
  failing red-first in `task-5111`) exercises round-trip brief seeding, pre-analysis 2D Section tab
  inspection, CAD planform + freeform 2D section editing, and live-artifact parity across AI-Brief/Notebook,
  Area 1 Setup, CFD Studio, and the main-area 2D Section tab. Controlled.

## 2026-12-24 · TICKING-TIMER-ON-POLITE-LIVE-REGION

- **Class.** Mutating the `.Text` of a `TextBlock` decorated with `AutomationProperties.LiveSetting="Polite"`
  on a high-frequency elapsed timer (`DispatcherTimer` at `250 ms`) or per-token stream callback both floods
  assistive screen readers (`WCAG 4.1.3`) and desynchronizes the element's text from out-of-process UIA
  notification barriers (`UiaOutOfProcess_LiveRegion_BusyStatusText`).
- **Sweep.** Swept all `AutomationProperties.LiveSetting` elements and `DispatcherTimer` callbacks across
  `AssistantConsentPreviewDialog`, `AssistantSettingsDialog`, `StudioWorkspaceView`, `MainWindow`, and
  `ModelArea`. Confirmed `AssistantConsentPreviewDialog.BusyStatusText` was the sole live-region element
  mutated by a periodic elapsed-time timer (`EvalBusyStatusText` and `StudioBusyText` had no timer-on-live
  coupling).
- **Derive.** Keep `AutomationProperties.LiveSetting` elements strictly event-driven on semantic state/phase
  transitions (`connecting` → `thinking` → `streaming JSON` → `checking reply structure`), and render
  high-frequency visual counters (`[elapsed s]`, streamed character counts) in an adjacent non-live
  `TextBlock` (`BusyElapsedText`).
- **Prevent.** `AssistantConsentPreviewDialog` separates semantic `BusyStatusText` (`LiveSetting="Polite"`)
  from ticking `BusyElapsedText`; `tools/check-live-regions.py` and `UiaOutOfProcess_LiveRegion_BusyStatusText`
  enforce out-of-process screen-reader announcement parity in `Desktop.Tests`. Controlled.

## 2026-12-25 · ENABLED-STATE-WIPES-BASE-TOOLTIP

- **Class.** Dynamic UI enable/disable refresh loops assign `ToolTip.SetTip(control, disabledReason)`, which
  writes `null` whenever `disabledReason is null` (i.e. whenever the control is enabled), silently erasing
  any static `ToolTip.Tip` declared in XAML and hiding the control's action description and keyboard shortcut
  during 100% of normal enabled use.
- **Sweep.** Swept all `ToolTip.SetTip` call sites across `src/CfdWorkbench.Desktop/**/*.cs` alongside all
  473 XAML interactive controls across the 11 Desktop workspaces. Confirmed two enabled-state tooltip-wiping
  sites (`ModelArea.axaml.cs` `RefreshNavbar` and `CombPlate.axaml.cs` stepper boundary updates) plus missing
  base tooltips across 97.0% of XAML controls and dynamic `View3d` / `PointContextMenu` items.
- **Derive.** Capture or declare a non-empty base shortcut-bearing tooltip for every interactive control and
  compute `ToolTip.SetTip(control, disabledReason ?? baseTooltip)` on every state refresh (`StatusStrip.Clear`
  remains the sole intentional clear when the status message itself is empty).
- **Prevent.** `CadWave5DiscoverabilityTests`, `ShellWave5FoundationTests`, `SetupNotebookWave5ExplainTests`,
  `AnalysisSweepsWave5ExplainTests`, `RunResultsDialogsWave5ExplainTests`, and `StudioWave5SeamlessUxTests`
  walk the live visual trees of all 11 Desktop workspaces and modal dialogs in enabled states, failing if any
  visible interactive control lacks a non-empty, `LAB-01`-clean tooltip. Controlled.

## 2026-12-25 · SUBWORKFLOW-BRIEF-OMITS-ACTIVE-GOAL-STATE

- **Class.** A sub-workflow entry point (`/wing` or natural-language council brief submission) parses user
  constraints and objectives into a transient solver request (`WingBriefRequest`) without updating the
  workspace's active requirement state (`activeFoilReq` / `Envelope.Studio` `FoilReqs`), leaving downstream
  surfaces (`Table`, `Verdict`, `/explain`, and multi-revision goal scorecards) anchored to an earlier or
  default brief.
- **Sweep.** Swept `StudioWorkspaceView.Wing.cs`, `StudioBriefExtractor.cs`, `NotebookScorecardView.axaml.cs`,
  and `ComparePane.Scorecard.cs`. Confirmed `BuildWingBriefRequest` discarded `extracted.Document` after
  populating `WingBriefRequest`, and `StudioBriefExtractor` missed singular `"degree Celsius"`, compound
  `"above X but no more than Y"` aspect-ratio ranges, and separate `"foil weight less than X kg"` clauses.
- **Derive.** Synchronize `activeFoilReq` (and session requirement history) whenever plain-English brief
  extraction matches stated fields, and derive `RevisionGoalScorecard` targets directly from the single active
  requirement/goal state across Studio, AI Notebook, and Analysis Compare.
- **Prevent.** `StudioCoreTests` and `StudioWave5SeamlessUxTests` verify end-to-end Maui wave-brief
  extraction, `activeFoilReq` synchronization across `/wing` runs, and 3-way `RevisionGoalScorecard` (`r1`,
  `r2`, `r3`) consistency against stated prompt targets. Controlled.

## 2026-12-25 · INFEASIBLE-ENDPOINT-OMITS-DIAGNOSIS-AND-NEXT-ACTIONS

- **Class.** Two coupled failures strand the user when a riding brief spans wide dynamic speeds (such as
  `8–25 kn` on `700 cm²` for a `90 kg` rider): (1) mapping dynamic pumping/drop envelope extremes directly to
  steady 1g attached-flow VLM trim speeds triggers false trim/Reynolds refusals (`CL_req > CL_max` at `8 kn`,
  `Re_root > 1e6` at `25 kn`), and (2) `MultiModelRigorCouncil.Measure` omits `RefusalReason` from `"receipts"`
  facts while `Adjudicate` emits `"guard or feasibility failed"`, causing `CouncilConvergenceCard` to display
  generic `"Blocking issue found during cross-check."` with an empty 3D viewport and zero recovery actions.
- **Sweep.** Swept `StudioWorkspaceView.Wing.cs`, `MultiModelRigorCouncil.cs`, `CouncilConvergenceCard.cs`,
  `WingCandidatePane.cs`, `NotebookWorkspaceView`, `SetupWorkspaceView`, `GuidedAssistantSidebar`,
  `RunWorkspaceView`, `ResultsWorkspaceView`, and `SolverSetupView`.
- **Derive.** Bracket the 3 steady 1g VLM cruise trim points inside the physically trimmable attached-flow and
  admitted-Reynolds window while scoring low-end takeoff and top-end `V_crit` separately; propagate
  `refusalReason` and crossed receipt thresholds through Stage-2 feasibility recovery and Stage-4 cards;
  surface a disclosed Closest-Feasible fallback candidate when `0` candidates are strictly feasible; and mount
  `AiNextActionsBar` (`"Next actions"`) at every AI terminal state across all workspaces.
- **Prevent.** `StudioCoreTests`, `StudioWave5SeamlessUxTests`, `SetupNotebookWave5ExplainTests`, and
  `RunResultsDialogsWave5ExplainTests` assert physical trim-speed bracketing, quantitative cross-check
  diagnostics, Closest-Feasible fallback actions, and `AiNextActionsBar` presence across converged,
  infeasible/all-vetoed, refused, and offline endpoints. Controlled.

## 2026-12-25 · DETACHED-MEASURE-LATCHES-UNSTYLED-TEMPLATE

- **Class.** Calling `Control.Measure(Size.Infinity)` inside a constructor-reachable state setter while the
  control is still detached from a `Window` (`Bounds.Width <= 0` or `GetVisualRoot() is null`) forces Avalonia
  `ApplyStyling()` / `ApplyTemplate()` before `Application.Styles` (`Styles.axaml`) is reachable, latching raw
  `FluentTheme` default padding (`8,5,8,6` instead of `StatusItemPadding` `8,0`) and inflating compact `24 px`
  shell bars to `33.33 px` (which in turn shrinks docked 3D/elevation viewports).
- **Sweep.** Swept all `.Measure(` call sites across `src/CfdWorkbench.Desktop/**/*.cs` (`StatusStrip.axaml.cs`,
  `ConditionsBand.axaml.cs`, `CombPlate.axaml.cs`, `ElevationView.cs`, and `PropertiesPane.axaml.cs`). Confirmed
  `StatusStrip.FitItems()` was the sole site reachable during `new ShellHost()` before window attachment (the
  other four run inside `MeasureOverride`, `SizeChanged` with `width > 0`, or post-focus `dirty` input edits).
- **Derive.** Guard off-pass `Control.Measure` probes on `Bounds.Width > 0 && this.GetVisualRoot() is not null`,
  use native `Segoe UI` glyphs (`↔` `U+2194` rather than `Cambria Math`-fallback `⇄` `U+21C4`) on compact
  `24 px` buttons, round dynamic wrapped toolbar clearances to integer DIPs, and schedule out-of-process UIA
  focus-listening suites (`--solver-setup`) in `WorkbenchTests.TailModes`.
- **Prevent.** `StatusStrip_LongReport_EllipsizesWithFullTextInNameAndTooltip`,
  `Wave5F0_StatusStrip_ShowsRevisionPill_TogglesStudioMode_AndFitsAt800px`,
  `ModelArea_ViewLabels_AreTopLeftPlates_NotStrips`, `Elevation_SideSelectedStation_RenderedFullWeight`,
  `View3d_DisplayWireframeShaded_RenderedPerMode`, and `T_TC_PaneRefresh_MovingDragRewritesOnlyWhatChanged`
  enforce the exact `24 px` single-line strip height, zero unchanged-value drag writes, and viewport pixel
  alignment in `Desktop.Tests`. Controlled.

## 2026-12-26 · UPPER-BOUND-SPAN-OVERRIDES-ASPECT-RATIO-ENVELOPE-AND-EXACT-FLOAT-REPAIR-CONFLICT

- **Class.** Two compounding brief-to-council feasibility bugs: (1) treating an upper-bound span ceiling
  (`span <= 950 mm`) as the target span even when stated area (`700 cm²`) and aspect-ratio bounds (`8.5 <= AR <= 11`)
  require a shorter span (`826 mm` for `AR = 9.75`), and (2) requiring exact floating-point equality (`Distinct().Count == 1`)
  across multi-reviewer Stage-3 council repair actions (`SetWashout(-0.8)` vs `SetWashout(-0.5)`), causing valid
  surf briefs to fail with `AR = 12.89 > 11` and `repair-conflict` vetoes.
- **Sweep.** Swept `StudioBriefExtractor.cs`, `FoilReq2Parser.cs`, `StudioWorkspaceView.Wing.cs`,
  `MultiModelRigorCouncil.cs`, `MultiFidelityGoalSeeker.cs`, `InfeasibleParameterGriller.cs`, and
  `InfeasibleGrillCard.cs` across Studio, Optimize, and Notebook.
- **Derive.** Clamp effective `maxSpanM` to `min(statedMaxSpan, sqrt(area * targetAr))` whenever stated `target_ar`
  bounds exist; extract gear mass (`foil_mass`) and tip-taper ceilings with low-Reynolds safety floors; merge
  same-kind Stage-3 reviewer repairs deterministically (plus deterministic `tip-lift` washout moderation when no
  repair float was attached); preserve feasible `T1` offline baselines separately on `AllVetoedFallbackToT1`; and
  mount `InfeasibleGrillCard` (`"Suggested"` options, `LAB-01`/`FR-020`-clean) whenever strict feasibility fails or
  `/analyze` / `/grill` is invoked.
- **Prevent.** `StudioCoreTests`, `Wave6GrillerAndProjectExtTests`, `Wave6Studio_RepairConsensus`,
  `Wave6Studio_SurfBriefAndWalkthrough`, `Wave6SweepsAndAnalysisChartsTests`, and
  `Wave6ResultsRunSetupSettingsTests` enforce AR-bounded span clamping, repair float consensus, baseline
  preservation, and interactive parameter walkthrough re-runs. Controlled.

## 2026-12-26 · UNLOADED-STARTUP-PROVIDER-PROFILES-AND-DEFAULT-PARAM-API-KEY-CLOBBER

- **Class.** Initializing `AssistantRuntimeHub` to `AssistantSettings.CreateDefault()` without loading persisted
  multi-provider settings at `MainWindow` startup while `SolverSetupView.BindService(..., bool hasApiKey = false)`
  overwrites `HasApiKey` with `false` on lazy `OpenSolverSetup()` calls causes Guided Solver Setup to display
  `"No API key configured"` even when all 4 model providers have valid keys in `OsCredentialStore` and receipts in
  `assistant/settings.json`.
- **Sweep.** Swept `AssistantRuntimeHub` (`AssistantCopy.cs`), `MainWindow.axaml.cs`, `ShellHost.cs`
  (`BindSolverSetup`, `OpenSolverSetup`, `ShowSolverSetupResume`), and `SolverSetupView.axaml.cs`
  (`BindService`, `OnAskAssistantAsync`).
- **Derive.** Kick off `RefreshStatusAsync()` during `MainWindow` initialization; resolve `HasApiKey` and active
  fallback provider across enabled+keyed profiles (preferring `CoordinatorProvider`, then evaluated seats); and
  compute `HasApiKey = hasApiKey || (assistantHub?.HasApiKey == true)` inside `SolverSetupView.BindService`.
- **Prevent.** `Wave6F0c_SolverSetup_RecognizesFourProviderKeys_AndOpenSolverSetupNeverResetsHasApiKey` verifies
  pre-load and post-load 4-provider key detection, `CoordinatorProvider` fallback when `ActiveProvider` is null,
  and non-clobbering across `ShellHost.OpenSolverSetup()`. Controlled.

## 2026-12-26 · STRUCTURED-MESHER-TIP-MODE-AND-R5-REFERENCE-STL-MISMATCH

- **Class.** Admitting a geometric tip fairing (`tip rounded <ratio>`) in `FoilDSL 4.2`, `Geometry.Assess`, CAD/STL
  export, and `VLM + strip` without updating `StructuredWingMesh.Build` (`tipMode != "open"`) and `MeshGateEvaluator`
  R5's `0.3 mm` bounding-box reference STL causes 3D OpenFOAM structured runs on rounded-tip candidates to fail
  at Meshing (`CFD-MESH-TIP`) or Mesh gate (`WingBoxAxisDeviationMeters > 0.3 mm`).
- **Sweep.** Swept `StructuredWingMesh.cs`, `CfdCaseModels.cs`, `CfdCasePipelineService.cs`, `ICfdRunSubstrate.cs`,
  and `MeshGateEvaluator.cs`.
- **Derive.** Admit `tipMode is "open" or "rounded"` in `StructuredWingMesh.Build` (retaining `CFD-MESH-TIP` refusal
  for zero-chord `"point"` tips) and stage `BuildStructuredReferenceWingStl` (`StructuredWingMesh.FlatTipLoftSource`)
  for `MeshGenerator.Structured` cases so R5 checks the meshed loft surface while `Export` and unstructured meshers
  keep the full 3D rounded tip cap.
- **Prevent.** `StructuredWingMesh_RoundedTipWing_PassesCheckMeshGeometryLimits_PointTipStillRefused` verifies full
  OpenFOAM `checkMesh` geometry limits, R3 wall-layer coverage, and `FlatTipLoftSource` normalization on a
  5.02M-point rounded-tip wing while confirming `tip point` refusal. Controlled.

## 2026-12-26 · HARDCODED-LEGACY-PROJECT-SUFFIX-AND-READ-ONLY-AUDIT-DIRTYING-ENVELOPE

- **Class.** Checking `.EndsWith(".cfdw.json")` across CLI verbs and file pickers forces double-extension
  `.cfdw.json` saves, while writing read-only/view audit events (`open`, `save`, `units.changed`) directly into
  `Envelope.Studio` mutates `NativeProject.Encode(EnvelopeCore())` relative to `savedImageHash` and falsely marks
  clean `.cfdw` documents `IsDirty == true`.
- **Sweep.** Swept `NativeProject` (`AuthoringSession.cs`), `RecentList.cs`, `MainWindow.axaml.cs`, `Program.cs`,
  `StartView.axaml`, all 9 CLI verbs in `src/CfdWorkbench.Cli/`, `WorkbenchController.RecordAudit`, and
  `WorkbenchAuditLogStore.cs`.
- **Derive.** Centralize project-extension admission on `NativeProject.IsProjectPath` / `IsProjectPathOrdinal` /
  `StripProjectExtension` (`.cfdw` native default, 100% `.cfdw.json` backward compatibility); write read-only/view
  audit events exclusively to the secret/PII-scrubbed append-only `workbench-audit.jsonl` disk log
  (`persistInProjectSession: false`), and embed Studio workflow decisions & audit entries into `Envelope.Studio`
  only during document-mutating Studio turns (`persistInProjectSession: true`).
- **Prevent.** `Wave6_NativeProject_AcceptsCfdwAndLegacyCfdwJson_RejectsNonProjectExtensions`,
  `Wave6_StudioSession_DecisionsAndAuditEntries_RoundTripCfdwAndExtractPriorContext`,
  `PrefStore_WorkbenchAuditLog_AppendsScrubsSecretsAndFiltersQueries`, `Wave6CfdwAndAuditCliTests`, and
  `Wave6CfdwPersistenceTests` enforce `.cfdw`/`.cfdw.json` parity, secret/home-path redaction, and
  `IsDirty == false` after save/open/unit switches. Controlled.

## 2026-12-26 · ACL-TIGHTENING-ON-SHARED-TEMP-ROOT-CAUSES-SUBTREE-DACL-PROPAGATION-STALL

- **Class.** Pointing an audit/preference file path directly inside a shared OS root directory (`%TEMP%\file.jsonl`,
  `%USERPROFILE%`, `%LOCALAPPDATA%`, or a drive root) rather than an isolated private subdirectory causes
  `WindowsNative.EnsurePrivateDirectory(dir)` (`SetSecurityInfo` on `FileObject`) to tighten and recursively
  re-propagate DACLs across the entire shared subtree (`~21.5 s` per write on `%TEMP%`) while mutating a shared folder's ACL.
- **Sweep.** Swept `WorkbenchAuditLogStore.cs`, `WorkbenchTests.cs`, and every `WorkbenchAuditLogStore` /
  `CFDW_AUDIT_LOG_PATH` call site across `src/` and `tests/`.
- **Derive.** Fail closed (`IsSharedOrRootDirectory(dir) == true -> false`) in `WorkbenchAuditLogStore.TryAppend`
  before calling `EnsurePrivateDirectory(dir)`; memoize once-tightened private directories per store instance while
  continuing to verify non-reparse status and current-user ownership on every append; and place harness scratch audit
  logs inside dedicated `TestTemp.NewDirectory("cfdw-harness-audit-")` subdirectories.
- **Prevent.** `PrefStore_WorkbenchAuditLog_AppendsScrubsSecretsAndFiltersQueries` asserts that paths directly inside
  unisolated shared OS roots (`SpecialFolder.LocalApplicationData` and drive root) fail closed without creating a file
  or rewriting shared DACLs, while `SelfLaunchTests.NoRawTempPath` forbids raw `GetTempPath` in `Core`, `Cli`, and
  `Desktop` tests. Controlled.

## 2026-12-27 · MESH-NARROW-SWEPT-TIP

- **Class.** Calibrating a structured 3D wing mesher (`StructuredWingMesh`) solely on `50–120 mm` linear-taper tips
  (`|dX/dY| < 0.37`) breaks on high-taper (`< 25 mm`, e.g. `11.0 mm` / `7.34 %` taper) CAD-rounded high-rake tips
  (`|dX/dY| = 3.17–3.50`, `72.5°–74.0°` over the last millimetres of span): (1) unbounded `1 / tip` trailing-edge
  spacing amplification in `Options.ForWing` blows `TrailingEdgeSpacingChords` past `MaxSpacingChords` and collapses the
  TE cluster; (2) packing `M = 16` core cells into a sub-millimetre physical tip half-thickness (`0.469 mm`) shrinks aft
  seam cells to `0.10 um` (`MaxAspectRatio = 1689.6 > 1000`, `minLayers = 0`, `tip` `fractionAtLeast20 = 0.656 < 0.95`);
  and (3) per-station `WakeStations` re-grading, `SmoothStep` C-line Z-overshoot on swept/anhedral noses, and steep outer
  planform/thickness pinch across `y = const` station faces shear cells to `MaxNonOrthogonalityDeg = 89.42°` (`> 70.0°`).
- **Sweep.** Swept `StructuredWingMesh.cs` (`Options.ForWing`, `ChordFractions`, `WingStations`, `BeyondStations`,
  `TipSeams`, `CoreCellsFor`, `WakeStations`, C-line `SmoothStep` bend, and outer-span `PlacedSection` rail slopes),
  `MeshGateEvaluator.cs` (R1–R5 thresholds including `1 %` area and `0.3 mm` box-axis limits), `PolyMeshProbe.cs`, and
  all 11 pinned test wings in `StructuredWingMeshTests.cs`.
- **Derive.** Gate narrow-tip (`tipChord < 0.048 m`) and steep outer-corner planform (`|dX/dY| > 0.55` in outer `10 %`
  span) adaptations so all `>= 48 mm` linear-taper wings retain bit-identical `NodePins`: bound `te <= 2.6` so TE
  clustering stays below `MaxSpacingChords`; scale `CoreCells`, `CapFineLayers`/`CapFineGrowth`, two-stage tip station
  growth, and `MorphSpanMeters` to physical tip thickness/chord; map wing wake stations continuously from `tipWake`;
  use a zero-overshoot monotonic-tangent C-line curve around the convex nose; and smoothly relax outer-corner planform
  slope and sub-millimetre thickness pinch inside the authored `[minX, maxX]` and R5 `0.3 mm` / `1 %` tolerances.
- **Prevent.** `StructuredWingMesh_NarrowTipOptions_IdentityAbove48Mm_BoundedTeAndCoreBelow` and
  `StructuredWingMesh_HighTaperCornerRoundedTip_Foil1_PassesCheckMeshAndMeshGate` verify exact `ForWing` identity at
  `>= 48 mm` alongside full `OpenFoamQuality.Measure`, `PolyMeshProbe.MeasureWallLayers`, R5 STL deviation, and
  `MeshGateEvaluator` passage (`MaxAspectRatio < 950`, `MaxNonOrthogonalityDeg <= 68.5°`, `MaxSkewness <= 3.95`,
  `tip` `fractionAtLeast20 >= 0.95` and `fractionAtLeast10 == 1.0`, zero face-tet/volume failures) on the exact
  `foil-1.cfdw` geometry while all 11 existing `NodePins` checks remain untouched. Controlled.

## 2026-12-28 · AI-RAW-PROMPT-DISTILLATION-LOSS

- **Class.** Distilling a designer's rich natural-language prompt solely into a fixed numeric parameter record
  (`WingBriefRequest` -> `WingDesignBrief`) and discarding the raw prompt prose (or echoing only a 160-character
  truncated `sessionContext.recentPrompts` summary) strips domain-critical qualitative and geometric instructions —
  named foil inspirations (`F4 Orca`, `F-One Sk8`, `KT Atlas`), section pressure-recovery character (`Eppler`),
  sheared/inflected LE/TE planform directives, tip corner rounding, `"w"`/`"moustache"` anti-ventilation dihedral, and
  post-grilling `"Other…"` overrides — before the outbound AI packet reaches backend models.
- **Sweep.** Swept all outbound AI packet and prompt builders across Core, Analysis, CLI, and Desktop Studio:
  `PromptRedactor.cs` (`GenericWinPathRegex` / `WinUserPathRegex` false-positive match on JSON-escaped `Characteristics:\n-`
  matching trailing `s:\n-` as a fake Windows drive path without a leading word boundary),
  `WingBriefModels.cs`, `WingBriefCompiler.cs`, `CouncilContextPacketBuilder.cs`, `MultiModelRigorCouncil.cs` (Stages
  1–4), `ByokWingStrategist.cs`, `StudioOrchestrator.PrepareExplainAsync`, `StudioRecords.ExtractCouncilPriorContext`,
  `WingGoalSeekVerb.cs` (`--prompt`), `StudioWorkspaceView.Wing.cs` (`BuildWingBriefRequest`,
  `HandleInfeasibleGrillAdjustment`), `StudioWorkspaceView.Performance.cs` (`ApplyAdjustmentAsync`),
  `StudioWorkspaceView.Session.cs`, and `StudioWorkspaceView.axaml.cs` (`StartAiCandidateSynthesisFromActiveBriefAsync`,
  `HandleStage1CustomAnswer`, `ExecuteExplainSlashCommandAsync`).
- **Derive.** Carry `RawUserPrompt` on `WingBriefRequest` and `WingDesignBrief` without altering physical
  `BriefBlake3`; anchor Windows drive-letter path redaction in `PromptRedactor.cs` and `CouncilContextPacketBuilder.cs`
  with `(?<![A-Za-z0-9_])` and JSON-escape lookaheads so multi-line headings (`Characteristics:\n-`) and `https://` tokens
  are never mangled as fake drive letters; emit top-level `"userPrompt"` in `CouncilContextPacketBuilder.Build` scrubbing
  *only* actual secrets, local OS paths/hostnames, blind model identity tokens, and fence breakouts (never stripping foil
  brands, airfoil families, or design prose, and suppressing duplicate 160-char turn-1 echoes in `sessionContext`); inject
  explicit stage-by-stage `Designer Directive` instructions in `MultiModelRigorCouncil` and `ByokWingStrategist` commanding
  models to execute directly on `packet.userPrompt`; and preserve `activeUserRawBriefPrompt` (+ `"Other…"` grilling
  overrides) across Studio brief, grilling, single-model synthesis, and `/explain` flows.
- **Prevent.** `MultiModelRigorCouncil_RawUserPrompt_PreservedVerbatimAcrossPacketStagesAndByokWhileScrubbingSecretsAndPaths`
  and `StudioDesktop_WingCouncil_ShowPacket_PreservesRawMultiLineWaveWingfoilPrompt_AndInfeasibleGrillOtherOverride`
  feed a full 33-line wave-wingfoil brief (plus `"Other…"` grilling overrides and synthetic secret/path/host tokens)
  through `MultiModelRigorCouncil`, `ByokWingStrategist`, and Studio's rendered `CouncilPacketPreviewBox` (`Show packet`),
  asserting every designer requirement survives verbatim across all 4 council stages while secrets, paths, and hostnames
  remain redacted. Controlled.

## 2026-12-28 · GRILL-FALSE-CONFLICT-AND-DROPPED-LEVER

- **Class.** An interactive parameter-tradeoff advisor (`InfeasibleParameterGriller`) (1) triggers low-speed takeoff-area
  questions on unanchored substring `"lift"` inside high-speed cavitation rationales (`"low lift coeff"`, `"positive lift"`)
  and emits self-contradictory `Suggested == Current` options (`Current: 950 cm²` -> `Raise target area to 950 cm²`),
  (2) treats coupled geometric invariants ($AR = b^2 / S$) as independent per-question defaults or `if / else if` branches
  (dropping `"higher AR ... not above 11"` when `"span of ~950"` is also present), (3) offers UI levers (`WashoutDeg`,
  `RootThicknessPercent`, and pre-bracketed `TopSpeedKnots`) that are dropped before `WingBriefRequest` / `CouncilContextPacket`
  and reset to hardcoded defaults on the next turn, and (4) allows unbounded multi-paragraph reviewer finding fences in
  Stage 4 `Converge` to trip `WING-COUNCIL-PROMPT-OVERSIZE` (`> 32,768 B`) on multi-turn 4-seat runs.
- **Sweep.** Swept `InfeasibleParameterGriller.cs`, `InfeasibleGrillCard.cs`, `StudioBriefExtractor.cs`,
  `WingBriefModels.cs`, `WingBriefCompiler.cs`, `OfflineWingStrategist.cs`, `CouncilContextPacketBuilder.cs`,
  `MultiModelRigorCouncil.cs`, `StudioWorkspaceView.Wing.cs`, and `StudioWorkspaceView.Performance.cs`.
- **Derive.** Gate `q-area-takeoff` strictly on actual takeoff $C_L$ / low-end stall signals and require
  `|Suggested - Current| >= stepTolerance` across every question; parse unitless `[350..2200]` span values as `mm` and
  separated `"higher AR ... not above 11"` clauses in `StudioBriefExtractor`, solving $S = b^2 / AR$ when span and AR are
  co-specified without an area override; carry `TargetWashoutDeg` and `TargetRootThicknessPercent` end-to-end on
  `WingBriefRequest` / `WingDesignBrief` into `OfflineWingStrategist` and `CouncilContextPacket` while reading evaluated
  `compiled.OperatingTargets` speeds in `FromWingBrief`; and bound `sessionContext` items and Stage-4 finding rationale
  fences so 4-seat multi-turn councils stay comfortably below `32,768` UTF-8 bytes.
- **Prevent.** `Wave8_InfeasibleParameterGriller_NoSelfContradictory950Cm2Loop_JointSpanArAndRoundTrippedLevers` in
  `Wave6GrillerAndProjectExtTests.cs` and `StudioDesktop_WingCouncil_ShowPacket_PreservesRawMultiLineWaveWingfoilPrompt_AndInfeasibleGrillOtherOverride`
  in `StudioWingCouncilTests.cs` reproduce the exact `2026-12-28` smoke-test sequence (`950 mm` span, `950 cm²` area,
  cavitation rationales containing `"lift"`, `"higher AR ... not above 11, span ~950"`, washout/thickness propagation,
  Stage-4 4-seat verbose findings byte budget, and in-situ model selection). Controlled.

## 2026-12-28 · AI-LEGACY-PROMPT-BYTE-CAP

- **Class.** A legacy single-turn assistant byte ceiling (`PromptRedactor.MaxPromptUtf8Bytes = 32,768`,
  `PromptRedactor.MaxExcerptUtf8Bytes = 4,096`, `CouncilContextPacketBuilder.MaxUserPromptUtf8Bytes = 4,096`, and
  `CouncilBatchConsent.MaxPromptBytes = 32,768`) survives into a multi-seat frontier-model council pipeline where raw
  designer prompts plus 3–4 seats of Stage-1 proposals and receipts legitimately exceed `32 KiB` in Stage 2 `Collaborate`,
  causing `MultiModelRigorCouncil` to abort mid-run with `WING-COUNCIL-PROMPT-OVERSIZE` despite 128K–2M-token provider
  context windows.
- **Sweep.** Swept `PromptRedactor.cs`, `WingCouncilModels.cs`, `CouncilContextPacketBuilder.cs`,
  `MultiModelRigorCouncil.cs` (`CheckPromptSize` and Stage-4 rationale fences), `WingGoalSeekVerb.cs`,
  `AssistantCopy.cs`, and `StudioCopy.cs`.
- **Derive.** Keep deterministic secret/path/hostname/identity redaction and delimiter neutralization unconditional while
  removing default prompt, excerpt, user-prompt, and council-stage byte truncation/refusal ceilings (retaining opt-in
  `maxPromptUtf8Bytes` / `maxExcerptUtf8Bytes` parameters only for callers that explicitly request bounded truncation).
- **Prevent.** `MultiModelRigorCouncil_Prompt_OversizeFailsClosedWithoutTruncation` in `MultiModelRigorCouncilTests.cs`
  and `PromptRedactorChecks` in `AssistantDomainTests.cs` verify >10 KB raw `userPrompt` preservation, >55 KB multi-byte
  `RedactPayload` round-trips without truncation, and full 3-seat council convergence when Stage 2 `Collaborate` exceeds
  `32,768` UTF-8 bytes. Controlled.

## 2026-12-28 · STUDIO-COARSE-TIP-MESH-DIVERGENCE

- **Class.** Two surfaces visualizing the same live parametric wing (`PlanCanvas` / `SurfaceRenderer` vs
  `StudioFlowViewportControl`) sample spanwise geometry differently near the wingtip: (1) `PlanformView` evaluates B-splines
  parametrically in `t`, whereas `Placement.MeshEtas` only triggered `SinPi` tip station clustering on bit-exact
  `Points[^2][0] == 1.0` or `!Corners.IsSharp`, leaving 7-CV tip-clustered (`Points[^2][0] = 0.9948`) and CAD Bezier-sculpted
  rounded tips on uniform `Δη = 0.025` steps that collapsed the outer rounded turn into 1–2 straight chords; (2) Studio's
  scalar surface view (`ShowSurfaceField == true`) replaced `CandidateSurface` with a 13-station `DisplayEtas` flow mesh
  truncated at `η = ±0.96`; and (3) `StudioFlowViewportControl.BuildCandidateTopology` closed `η = ±1.0` with a flat
  vertical wall instead of `TipCapMath.EvaluateCapPoint` when `TipMode == "rounded"`.
- **Sweep.** Swept `TipCapMath.cs`, `TipCornerMath.cs`, `Placement.cs`, `LocalFlowBundleSynthesizer.cs`,
  `StudioWorkspaceView.axaml.cs` (`ResolveCandidateSurface`), and `StudioFlowViewportControl.cs`
  (`BuildCandidateTopology`, `EnsureTopology`, and `ProjectBundleOntoCandidate`).
- **Derive.** Detect Bezier-sculpted and tip-clustered outboard planform turns (`HasSculptedTipTurn`) in
  `TipCornerMath.HasTipTurn` so `Placement.MeshEtas` clusters `SinPi` stations smoothly into `η → 1.0` while preserving
  `n -> 2n - 1` grid nesting; tessellate 3D `TipCapMath.EvaluateCapPoint` semi-elliptical rounded end-caps in
  `BuildCandidateTopology`; expand `LocalFlowBundleSynthesizer.DisplayEtas` to `±0.996`; and project `FlowArtifactBundle`
  surface scalars (`Cp`, `Cf,x`, `y+`, `Vcrit`) directly onto the full-span tip-clustered `CandidateSurface` topology so
  shaded, local-flow, Live GPU, and OpenFOAM views share one smooth wing silhouette.
- **Prevent.** `TipCorner_12_SculptedBezierTipTurnClustersStations` in `TipCornerTests.cs` and
  `StudioViewport_RoundedAndSculptedTips_ProjectFlowOntoFullSpanSmoothMeshWith3DTipCap` in `StudioViewportTests.cs` verify
  `>= 5` outboard stations in `(0.95, 1.0]`, 3D rounded tip-cap tessellation, and exact triangle-count parity with zero
  `NoDataTriangleCount` when toggling `ShowSurfaceField` on and off. Controlled.

## 2026-12-28 · STL-ROUNDED-TIP-BINARY32-COLLISION

- **Class.** High-order spanwise tip clustering (`1 - (1 - η_start) · w³` in `Placement.MeshEtas` at fine STL ladder rungs
  `161 × 401` / `321 × 801`) places the penultimate spanwise station within `< 10 nm` of `y = halfSpan`, while binary STL
  welding quantizes coordinates to IEEE-754 `binary32` millimetres (`1 ULP ≈ 30.5 nm` at `Y = 450 mm`), causing adjacent
  spanwise tip rows and sub-ULP 3D rounded tip-cap nose/TE rings to partially weld into collinear (`ZeroAreaTriangles > 0`)
  or folded (`UnpairedEdges > 0`) triangles that fail `StlExport.Summarize` with `EXPORT-NOT-CLOSED` during `/solve`.
- **Sweep.** Swept `StlExport.Close` (`sections`, `cols`, 3D `TipCapMath` rounded tip-cap rings, and open-TE fan emission)
  and `CfdCasePipelineService.BuildWingStl`.
- **Derive.** Coalesce interior spanwise rows within `<= 1e-4 mm` (`0.1 µm`) in `binary32` millimetres before skinning
  (leaving all uniform grids untouched), coalesce sub-`0.1 µm` chord columns on `TipMode == "rounded"` tip caps, step
  sub-`0.5 µm` `Y`-protrusion cap columns cleanly across the crest without collinear vertical rings, and guard open-TE
  cap fans against `binary32` zero-area triangles prior to quad/fan emission.
- **Prevent.** `StlExport_RoundedCornersAnd3DTipCap_PrintAndFinestRung_HalfAndWholeClosed` in `StlExportTests.cs` builds
  both `PrintMm` (`/solve` pipeline) and `321 × 801` half-wing STLs on a rounded-corner + 3D-rounded-cap multi-section surf
  wing and asserts `Closed == true`, `ZeroAreaTriangles == 0`, and `UnpairedEdges == 0`. Controlled.

## 2026-12-28 · MESH-SCULPTED-CORNER-QUAD-WARP

- **Class.** On wings combining an authored quintic tip corner blend (`corners { leading ... }`, cube-root contact
  `(halfSpan - Y)^(1/3)` with `d(rawChord)/dY -> -inf` at `Y = halfSpan`), a CAD-sculpted trailing-edge Bezier tip turn
  (`rawTipChord = 8.7 mm`, `rawTipHalfZ = 0.37 mm`), and steep gull/anhedral elevation (`|dZ/dY| ~ 0.39`), relaxing
  `newChord` in `X` and `halfZ` in thickness while (1) allowing `WingStationsAdaptedTip` to grow spanwise strips to
  `dY = 358–498 um` inside the `1–2.5 mm` corner-pinch zone where `TipEdgeLayerFraction = 0.7` thins the first
  boundary-layer half-cell to `0.92 um`, (2) leaving section camber/twist offset
  `0.5 * (Upper.Z + Lower.Z) - zLe = rawChord * (camber * cos(theta) - u * sin(theta))` unscaled so `rawChord`'s
  singular `(halfSpan - Y)^(-2/3)` collapse jumps `midZ` across `y = halfSpan`, (3) using a `20 um` `softFloor` knee
  and un-eased outer-millimetre dihedral slope that tilts `j = 30..40` upper-nose C-grid cells to `38.9 deg` (`> 30 deg`),
  and (4) leaving adapted-tip `TipStationSpacingMeters` and the `10 um` TE cap floor unscaled for `< 1.40 um`
  warm-water/high-speed layers (harvested `assume:` marker at `StructuredWingMesh.cs:159`) produces `1.11–1.22 um > 0.92 um`
  bilinear quad saddle warp (`8` OpenFOAM `lowQualityTetFaces` in `polyMeshTetDecomposition::checkFaceTets`).
- **Sweep.** Swept `StructuredWingMesh.cs` (`Build`, `WingStationsAdaptedTip`, `ApplyAdaptedTipSections`, `TipSeams`,
  teardrop `leArc` / `PoleFanLeArc`), `MeshGateEvaluator.cs` (R1–R5), `OpenFoamQuality.Measure` (`FaceTetsBad`,
  `CornerTilt`, `OuterTipTilt`), and all 11 pinned `Revision = 4` meshes plus `foil-1.cfdw` and `foil.cfdw` (`r37`) in
  `StructuredWingMeshTests.cs`.
- **Derive.** Preserve 100% bit-identity on all `adaptTip == false` (`Revision = 4` node-pinned) meshes while in
  `adaptTip == true`: cap spanwise station spacing `dy <= 175 um` across the outer `min(1.3 % halfSpan, 5.8 mm)` corner
  zone so boundary-layer quad saddle warp stays `< 0.45 um << 0.92 um` (`0` `lowQualityTetFaces`); scale section
  camber/twist `Z` offset homologously around `zLe` by `scaleZ = targetHalfZ / maxHalfZ` so `rawChord`'s cube-root
  derivative cancels identically; widen the `softFloor` hyperbola transition (`150 um` knee) and ease outer-`6.5 mm`
  dihedral slope within `<= 0.21 mm` (`R5 boxDev = 0.113 mm <= 0.30 mm`); preserve teardrop pole-fan arc when `TipSeams`
  lowers `a` to `0.0150` (`7` pole lines); and scale adapted-tip `TipStationSpacingMeters` by `thin` (`minWeight = 0.0581`
  at `1.15 um`) while holding the `10 um` physical TE cap floor below `1.40 um`.
- **Prevent.** `StructuredWingMesh_SculptedGullCornerTip_UserFoilR37_PassesCheckMeshAndMeshGate` verifies
  `OpenFoamQuality.Measure`, `Limits`, `PolyMeshProbe.MeasureWallLayers`, R5 STL deviation, and `MeshGateEvaluator` on
  `foil.cfdw` `r37` at both `1.40 um` and `1.15 um` (`faceTets == 0`, `MaxNonOrthogonality = 66.35 deg / 68.96 deg`,
  `CornerTilt = 27.6 deg`, `R5 boxDev = 0.113 mm`), alongside live WSL2 OpenFOAM ESI v2512 end-to-end 3D verification
  (`runKey 814ce2a0ff1c`, `5,773,874` cells, 16 MPI ranks, converged at `Time = 1306` with `maxInitialResidualRatio = 4.20e-6`,
  `Cl = 0.62261`, `Cd = 0.024436`, stationary `y+` `min = 0.114 / avg = 0.386 / max = 1.539 <= 2.0`, `reconstructPar`,
  `CfdOutputHarvester`, and `FlowFieldSampling` `near_U.xy` + `tip_U.xy`). Controlled.
- **Correction note, 2026-12-29 (Rulings 388 and 393).** The mesh of Cl 0.622608 and Cd 0.024436 is revision 4 as built at `b821a87d` by Ruling 388 (L-16); the run record was not opened. Its 5,773,874 cells equal the pin `FOILR37` of revision 5 (`tests/CfdWorkbench.Core.Tests/StructuredWingMeshTests.cs:533`). Earlier meshes of that wing carried the same revision number. No number is withdrawn, and no line above is changed.

## 2026-12-29 · CITATION-PROVES-PRESENCE-NOT-SUPPORT

- **Class.** A row labelled Verified cites a file, a line and a symbol. The check proves that the symbol is on that line. It does
  not prove that the line says what the claim says, so a wrong claim passes. Three reads found about one wrong in twenty
  (Ruling 382, F-06; the reviewers' counts, Inferred).
- **Sweep.** Ruling 382 ordered the read of every Verified citation in `docs/architecture.md`, `application.md` and
  `cfd-studio.md`, and of every line that two rounds had removed from an accepted document.
- **Derive.** Each citation is recorded as supports, imprecise or wrong by a reader who opens it. The join needs zero wrong.
- **Prevent.** The full citation read before a document join (Ruling 382, F-06), a step for a reader and not a tool. The listing
  mode that prints each Verified row added since a base is not built; the tool branch of GV r3 builds it. Partly controlled.

## 2026-12-29 · INVENTED-EVIDENCE-IN-A-SPEC

- **Class.** A spec presents an invented quote or persona as evidence of a need, and an acceptance criterion can then use it as
  its oracle.
- **Sweep.** The rider notes and persona parts of the foil-import spec, by the readers of XS r2 (Ruling 382, D4 (f)).
- **Derive.** An invented quote is removed, or stands under a heading that says illustration, not evidence. The need reads
  Flagged. No criterion uses an invented quote. Real rider notes come only from the human.
- **Prevent.** The reader of a spec opens each quoted source; a quote with no source that opens is a finding. No tool does this:
  the control is the read. Partly controlled.

## 2026-12-29 · STEP-LIMITS-SUM-ABOVE-THE-BOX

- **Class.** A ruling sets one time box for a job. The script gives each step its own limit, and the limits add up to more than
  the box: 19,800 s against 14,400 s in the SU2 stage 0 script (Ruling 382, F-12). Each step obeys its limit and the job does not.
- **Sweep.** The four timed steps of `docs/proof/su2-stage0/su2-stage0.sh`. No other script with a ruled box was searched for.
- **Derive.** One ledger holds the seconds used. The limit of a step is the smaller of its own and what is left. At zero the step
  prints `Not run: time box` and does not run.
- **Prevent.** The ledger in `docs/proof/su2-stage0/su2-stage0.sh`, with the check of Ruling 382: a lowered box and a stub command,
  and the second step refused. It holds for that script only; the next script with a box copies it. Controlled there.

## 2026-12-29 · SAMPLED-REVIEW-PASSES-IMPRECISE-CITATIONS

- **Class.** A review opens a sample of the citations, finds no wrong one and passes the text. The full read of the same text
  found 26 that support their claim, 49 imprecise and 1 wrong, of 76. A sample says little about a rate of several percent, and
  nothing about a kind of fault that it does not count.
- **Sweep.** The documents of the round in question, read in full (Ruling 385, H-05).
- **Derive.** Read every added or changed Verified citation. Record three outcomes, not two, so that imprecise is counted.
- **Prevent.** The full read of Ruling 382, F-06, where the Runner compares the reader's count with the count of added Verified
  lines. The listing mode gives that count by tool; it is not built, and the tool branch of GV r3 builds it. Partly controlled.

## 2026-12-29 · RULING-TURNS-A-GATE-RED-BEFORE-ITS-CHANGE

- **Class.** A ruling is itself an input of a gate. Its text says that an ADR is taken as accepted, or names the ADR beside that
  word while it withholds the acceptance. The status gate reads the text at once, and the change of the ADR does not exist yet, so
  the next join is red for a reason that is not in its branch. Seen twice (Ruling 387, K-01).
- **Sweep.** Every sentence of `docs/notes/rulings.md` that names an ADR and holds the word: one was read against its meaning, the
  one on ADR-0021.
- **Derive.** Three rules of Ruling 387. (a) An acceptance is asked only for a final text on `main`, with a prepared docs-only
  commit, and the ruling and that commit reach `main` as one commit. (b) A ruling that sets conditions writes the noun acceptance.
  (c) The text mode runs on every ruling text before it is ruled.
- **Prevent.** `tools/check-adr-status.py`: the last sentence decides, and `--text <file>` reads a ruling before it is written. A
  withheld ADR whose file still says accepted fails too (Ruling 388, D5). Its self-test holds each case, and `check-docs.py` runs
  it. No tool makes a seat run the text mode; that is rule (c). Controlled in the gate.

## 2026-12-29 · FRONTMATTER-FLAG-MOVES-CITED-LINES

- **Class.** `docs-graph.py flag` adds a `review-suggested` line to the frontmatter of a document. Every line of the body moves
  down by one. A citation from another document that gives a line and no quoted words then points at the wrong line, and nothing
  fails.
- **Sweep.** The documents that GV r3a flagged, and the citations into them (Ruling 387, K-22). Records under
  `docs/coordination` and `docs/investigations` are not edited.
- **Derive.** A citation carries the quoted words beside the line, or names the heading. The words find the line again.
- **Prevent.** Not built: FR-280 lists the citations that give a line and no words, on a list that may only shrink. Until then each
  round that flags a document opens the citations into it. Not controlled.

## 2026-12-29 · APPEND-ONLY-SOURCE-MEETS-A-FIXED-LIMIT

- **Class.** A register only grows, and a tool reads it through a fixed limit. No check compares the two. On the day that the
  register passes the limit the tool stops, and with it every step that needs the tool: `docs-graph.py derive` stopped on
  `docs/notes/rulings.md` at 1 MiB, and `check-docs.py` stayed green because it runs `validate` and not `derive`.
- **Sweep.** The size of every Markdown source of the graph against the limit of the script. One was over. The next largest is
  this register, at 72 % of the old limit.
- **Derive.** Raise the limit once (Ruling 389), measure the headroom on every run, and rotate the register before the next raise.
- **Prevent.** GRAPH-SOURCE-HEADROOM in `tools/check-docs.py` (Ruling 389, D1). It takes the limit and the file walk from the
  script, fails over nine tenths, prints a notice from one half, and fails when the limit cannot be read. It is not in the managed
  script, so a pack update that puts the old limit back turns it red. The limit is the smallest among all readers of a source: the
  script, the Explorer page and the template of that page (Ruling 393, D4). Rotation is FR-291. Controlled.

## 2026-12-29 · CI-RESULT-OF-ANOTHER-COMMIT

- **Class.** A gate takes the newest result of a remote and does not tie it to the commit that it guards. For a time after a push the
  newest result is that of the commit before, and the gate reads green for a commit that nobody has checked.
- **Instance.** 2026-12-29, the join of XS r1d. `tools/check-main-ci.py` read the newest run of `main` (`gh run list --limit 1`) and
  printed its `headSha`, but compared it with nothing. Just after the push `50d189e3..a6f8f90f` it exited 0 on the run of
  `50d189e3`. The join merged (`33d4fe28`). 64 s later its step 4 ran the same check, found the run of `a6f8f90f` in progress and
  exited 1, with the merge already on the local `main`.
- **Sweep.** Each command of `checks` and `gates` in `docs/coordination/join.json`, for a result that is read from a remote or from a
  store and not computed from the tree (receipt of GV r3d).
- **Derive.** A result is read together with the commit that it is about, and a result of another commit is no result.
- **Prevent.** The tool compares the run with the head of `origin/main`, prints both and exits 2 when they differ (Ruling 406, D6). An
  allowed run id does not pass that; an offline reason does, except when that other run is completed and did not succeed: a reason
  excuses a missing answer, not a red one (Ruling 408, D3). Rows 16 to 19 of its `--self-test`, which `check-docs.py` runs, fail
  without the comparison. The head is the local tracking ref, so `git fetch origin main` stands before the tool in `checks` of
  `docs/coordination/join.json`; a failed fetch stops the join, also with an offline reason. `check_join_order` in
  `tools/check-docs.py` is red when the fetch does not come first. Controlled.

## 2026-12-30 · STATED-REQUEST-HAS-NO-FIELD

- **Class.** A stated request of the brief has no field in what a candidate can say, or a rule overrides it, and nothing says so.
- **Signature.** A line of the prompt that the extractor does not read, or a value that it reads and that a floor, a clamp or a scale
  changes later, with no row in the report of the candidate. The person sees a wing and cannot tell which wishes it holds.
- **Instance.** The wing prompt of 2026-12-30 asked for a tip under 20 percent of the root chord and for a rounded tip (Ruling 407). The
  brief kept the 20 percent as a soft target and lost the words less than, so wings were built at 19.2 to 38 percent. No proposal has a
  tip field, and the one function that builds each spec record sets no corner radius, so no candidate could be rounded. No message
  named either loss.
- **Near.** ACCEPTED-FIELD-NEVER-CONSUMED (2026-11-30): there a field is accepted and nothing reads it. Here the field does not exist, or
  its value is replaced. The same request, a rounded tip, was lost both ways.
- **Sweep.** The paths that make a candidate from a brief, and the clamps between a brief value and the emitted geometry, are listed in
  section 8 of `docs/design/wing-candidate-tip-and-taper.md`.
- **Derive.** Each request that is read ends, on each candidate, as met with the measured value, as overridden with the code and both
  numbers, or as not expressible yet. A line that was not read is listed as not read.
- **Prevent.** Planned, not controlled: checks 4 and 5 of section 11 of that design, `WingRequests_LimitOf8Percent_FloorIsReportedWithBothNumbers`
  and `WingRequests_HumanPrompt_EveryReadRequestHasOneOutcome`. They do not exist until CN r3b joins. Open.

## 2026-12-30 · OUTSIDE-HARNESS-REMOVES-WHAT-ITS-LAUNCHER-USES

- **Class.** An outside harness with approve-all removes a path that its launcher uses.
- **Signature.** A CLI of another vendor runs with every action approved, and its brief, its progress marks or its output stand inside the
  folder that it may write to. An exit of 0 is read as a result.
- **Instance.** 2026-12-30, a Grok read. The run ended with exit 0 and no output. Near its end it had deleted the scratch folder that it
  was allowed to write to, and that folder also held its brief, its marks and its output. The report was recovered from the history of
  the CLI. Its token counts are not recorded.
- **Sweep.** The 14 other runs of this kind kept their output.
- **Derive.** What the launcher needs after the run stands where the run cannot write. A run is judged by its output, not by its exit.
- **Prevent.** The brief, the marks and the output stand outside the folder that the run may write to; a missing or empty output is a
  void run, and the launcher says so. This is in force in the launcher, which is outside this repository, so nothing here tests it.
  Planned: a test of the narrower permission mode of the CLI, in place of approve-all. Open.

## 2026-12-30 · TEXT-STATES-A-NUMBER-ITS-GUARD-DOES-NOT-KNOW

- **Class.** A text of the product states a number that its own guard does not know.
- **Signature.** A number is written in a sentence, and the check that judges such sentences, or the limit that the code applies, takes
  its value from another place. The guard then refuses a true sentence, or a false one passes.
- **Instances.** (1) Proof gate P5 of Studio: the verdict quoted its own count of met targets, the gate did not know that number, and it
  went from met to clarifying about 5 s after a converged solve. (2) The body text at `KnowledgeCorpus.json:51` gives the polar Reynolds
  envelope as 2e5 to 2e6; the guard is 50,000 to 1,000,000 (`NeuralFoilPolarSource.cs:38-39`).
- **Near.** DISPLAY-QUANTITY-COMPOSED-PER-SURFACE (2026-10-23): there two surfaces compose one value. Here a sentence and its guard differ.
- **Sweep.** Rulings 409 and 410 name the siblings: the count of met targets at two more callers (FR-340), and the sentence on the training
  range (FR-332).
- **Derive.** The sentence takes its number from the constant or the record that the guard reads.
- **Prevent.** Instance 1 is controlled: `StudioSolveTests.cs:161` and `:177` on main (`6d6e327c`). The verdict hands its counts to the
  gate, and a planted unsupported number still puts P5 back. Instance 2 is planned: the corpus check of CN r3b. Open until that is on main.

## 2026-12-30 · NATIVE-TURN-REPLACED-BY-CONTEXT

- **Class.** A field survives extraction, yet an adapter joins it to context or a formatter changes its whitespace. A fake replay can pass while checking the wrong field.
- **Sweep.** Studio intake, physical brief, prior-turn filter, council, redactor, all five HTTP request shapes, CLI and the shared packet disclosure.
- **Derive.** Compare the decoded designer part to the exact approved string. Bind each separate part to the preview. An absent excerpt cannot become an empty text block.
- **Prevent.** CouncilNative tests cover CRLF, Unicode, literal fences, long text, changed context, null and empty context. The four-stage RawUserPrompt replay verifies the actual consented turn.

## 2026-12-30 · RESPONSE-ACCEPTANCE-CONFUSED-WITH-EVIDENCE

- **Class.** A reviewer appears by roster membership, a prediction appears as measured or a completed dispatch appears as a completed review.
- **Sweep.** Stage refusal and cancellation, author exclusion, terminal disposition, source bytes and history, CLI quotations and Studio indicators.
- **Derive.** No envelope grants a review or promotion. Missing answers stay missing. Verify each source identity on read and recompute before reporting evidence.
- **Prevent.** The exact-source reload fault, missing final answer, entirely refused opening round, numeric prediction, inert malformed source and forged authority field are regression cases in MultiModelRigorCouncilTests.

## 2026-12-30 · STATED-VALUE-REPLACED-IN-SILENCE

- **Class.** A value that a person stated is replaced, dropped, cut or turned round on its way to the computation, and nothing on the way
  says so. The result looks like an answer to the question that was asked.
- **Instances.** (1) `BracketSteadyTrim` cut a stated 20 kn to 16 kn and raised 9 kn to 11.5 kn. (2) A tip of 3 % of the root became 28 %.
  (3) A brief that failed a later limit was adopted first and refused then. (4) A brief by flags alone took preset speeds and a preset load
  in place of those in the standing words. (5) The request reader read ",700 m" as 700 m, "0.95 m and 1000 mm" with one unit, "not under
  900 mm" as below 900, and "1.05 m max" as about 1.05 m. (6) A project from before the words were stored reopened with older words.
- **Near.** UI-R (a value is accepted that was not typed). There one field parses badly. Here the value is read well and lost later.
- **Sweep.** Each writer of the Studio's brief: the command, free text, two kinds of question, the other goal, two paths of the Notebook, the
  reopened project. In the reader: every range, list, comma, unit and comparison.
- **Derive.** One gate checks the whole brief on a copy before anything is stored. One reading of the numbers serves both the brief and the
  council. What is not used as typed is named in the receipt. A word that the reader cannot use refuses the line.
- **Prevent.** `WingBrief_NothingStatedChangesInSilence` walks eleven briefs from the typed text to the packet and the stored document.
  `WingBrief_RefusedBriefChangesNothing_*` covers each writer. `CouncilRequest_NoNumberVanishes`, `CouncilRequest_ImplausibleValueIsRefused` and
  `CouncilLimits_EveryComparisonIsHeard` cover the reader. A new writer of the brief gets its line in `StudioBriefWalkTests.Paths`.

## 2026-12-31 · MESH-WARPED-FAN

- **Class.** Positive aggregate flux under a warped polygon can hide a negative child volume when a later diagonal cuts off three almost collinear vertices.
- **Sweep.** Check the vertex chosen by a neighbour and the fallback on a face with no ranked vertex. Both paths produced inverted tetrahedra on Tapered.
- **Derive.** Screen the projected area of each candidate triangle relative to the mean on its face. Share the face choice, then verify every serialized child and both incident shells.
- **Prevent.** [Warped hanging fixtures](../proof/su2-wing-mesh/selftest.py) cover both paths. The positive sliver control checks that the quality count survives the orientation check.


## TEST-NAN · A range check that lets "not a number" pass

- **Class.** A check throws when a value lies outside its bounds. Every comparison with NaN is false, so a value that could not be
  computed is never outside, and the check is green for it.
- **Instance.** F-22 was new and its fault was planted (XS r13, 2026-12-31). The run stayed green: with the fault the order of the span
  efficiency is undefined, its limit was NaN, and `InRange` of `LatticeFixtureTests.cs` passed it. F-6, which is there to pin that order,
  passed as well (`pE=NaN` in its own printed line).
- **Near.** TEST-A (a named oracle does not invoke its claimed behaviour). Here it is invoked and cannot fail.
- **Sweep.** The helpers `Near`, `Within` and `InRange` of the four test projects: 17 throw on "greater than the tolerance" and are blind, 16
  ask for "at most the tolerance" or test for a finite value and are sound.
- **Derive.** A check asks if the value is inside, `!(value >= low && value <= high)`, and never if it is outside.
- **Prevent.** Mended in `LatticeFixtureTests.cs`; F-22 and F-6 are both red on the planted fault. The other 16 helpers, and a gate that
  refuses the form, are FR-355. Found only because the plant was run: a new check counts when it has been seen red.

## 2026-12-31 · TREE-GATE-ON-A-PUBLISHED-RANGE

- **Class.** A gate reads the last tree, and a push publishes every commit before it. What one commit adds and a later one takes out is public
  for good, and no gate says so. The same gap holds for text that is no file: a message, a path, the text of a pull request.
- **Instances.** (1) The home folder of a Mac account stood in 146 files of main and in many more versions; the PII gate leaves a home with no
  drive out (FR-244). (2) The name of the other PC stood in nine files of history and in none of the last tree. (3) Two files of 23 MB and 2 MB
  left the tree and stayed in history. (4) A picture showed an account name in a list of recent files; no gate reads pixels.
- **Near.** MAIN-PUSH-UNGATED: its hook asked for a readiness receipt, was never on in this clone, and its tool left with Ruling 247.
- **Sweep.** Every place where text leaves this machine: a push of a branch, of main and of a tag, a pull request, a comment, a review.
- **Derive.** The unit of the gate is the range that the push publishes. A hook that is not on is a red of the readiness ring, not a remark.
- **Prevent.** `tools/check-push-range.py`: the pre-push hook, `.github/workflows/range.yml`, and `--check-active` in the readiness ring. Its
  self-test plants each class in a middle commit that the next commit takes out. Residual: pixels are looked at by a reader, who signs with
  `Pictures-seen:`, and a name that no shape shows is known only to a machine that bears it or to the private list of a clone.

## 2026-12-31 · ONE-DOOR · A rule kept at the place that was named, and not at the door that all pass

- **Class.** A rule holds for every path, and the code keeps it on the paths that someone has listed. The next path is open.
- **Instances.** CN r7, two reads of GPT-6.3 Astra. (1) A key was scrubbed in three fields of a reply; a fourth field reached the stored report.
  (2) A clean end of a stream was refused; an end that said "incomplete" passed. (3) A native review of one model was refused; a council from
  numbers still gave a pick, and a check asked for it. (4) Money was set aside before a request, and set free by the first count of usage, not
  the last. (5) Each run kept its amount; two runs at once kept two.
- **Near.** TEST-A: a check can state the wrong rule. Three checks of this round did, and were turned round.
- **Sweep.** Every way in which a reply ends, for four providers; every text that leaves a run (report, stage file, progress line); every stage
  at which a model can be lost; every start of a run.
- **Derive.** Name the one point that all paths pass, and keep the rule there: the end of the transport, the seal of the record, one function
  for "is this a council", the lock of the store. A list of forbidden cases is replaced by the one allowed case.
- **Prevent.** The `CouncilSequence_*` checks: each plays a whole course for each provider, not one call. The overlap check is red with the old
  formula planted. A third read found the money open again (an early output count beside a closing event without one), so a door was not
  enough: the settlement now takes a type that only the closing event can make, and early counts have a type of their own. `CouncilWire_*`
  goes through every provider, every set of counts and every end in one table: a new provider is a new row, not a new door.
- **Again, 2027-01-01.** A fourth read found five more. Two have one shape: the last word won, where the worst word must win. A later lower count
  freed money, and a record that could not be read counted as an empty one. So the counts only rise (`LlmTally`), and an unread record has
  its own value (null), which ends a preview and a start. A paid answer was lost by what came after it: the
  connection, a cancellation, or another run on the same engine. `CouncilSequence_*` in `MultiModelRigorCouncilTests.Faults.cs`
  plays each for every provider.
- **A fifth read, the same day.** Six more cases of the same two shapes, because each mend had named the case and not the rule. Now two rules
  stand, each at one place. A cost is final only after an end in order (`LlmTally.EndInOrder`, a call that one place makes); everything
  else keeps the whole reservation. A reply that is whole by the provider's own end word stays, and the usage plays no part in that
  (`whole` in `ByokLlmTransport`). The checks go over the ways in which a connection can end, not over the faults that were found.
- **A sixth read.** Four paths went round the two rules: the mark of another provider, a text behind the end, a mark that started no clock, and
  a caller that counted rows before the one place that explains a damaged one. So the last mark is a column of the table (`LlmWire`),
  each end goes through one function that starts the clock (`Ends`), and who counts first asks `CountOrRefuseAsync`. The check is now
  a grid: each wire, each place in the stream, each thing that can come there, and a connection that closes or stays open
  (`CouncilSequence_Grid_*`).
- **A seventh read turned the rule round.** Three more orders, one more damaged field, one more wait. Each mend had taken one wrong order out of an
  open set. Now the set is closed: money is released only after the one order that is written down for a wire (`LlmWire`, `LlmTally`), a ledger line
  has one closed schema, and a run is found by its consent and not in one field. The proof is a property over generated courses
  (`CouncilOrder_*`): on the code before, 4,024 of 48,090 courses counted less than the true cost. Sign of this class: a second mend of the
  same rule that adds a case. Then ask for the allowed set.
- **Again, 2027-01-01, the eighth read.** The written order was right, and five places went round it: the name on the line of an event was not
  asked, a count was read wherever it was found, a row on the disk freed money without the counts that prove it, the memory freed it
  although the disk had refused the row, and the sum set aside left out reasoning that is billed on top. The check had missed them because its
  judge took the prices and the ceiling from the code under test. The judge (`Pages` in `MultiModelRigorCouncilTests.Orders.cs`) is now
  written by hand from the pages of the providers. Sign of this class: an expected value that calls the product.



## 2026-12-31 · INTERPRETER-REGISTERED-BY-NAME

- **Class.** A setup step finds a program by its name on PATH, writes the hit into a config, and reports success. Nobody runs what was written.
  It fails much later, inside of another tool.
- **Instance.** `tools/install-merge-drivers.sh` took `command -v python3`. On Windows that is the Store alias: it exists, exits 49 and runs
  nothing. Each merge of this register would have failed. The path stood in the output of the setup test, and its author did not report it.
- **Near.** Ruling 327 D3 and `tools/py-resolve.sh`: a command name is not proof. This script was older and was not taken along.
- **Sweep.** `command -v python` and `which python` in `tools`, the workflows and the pack's hooks: this one place.
- **Derive.** Take the interpreter from the one resolver, read the registration back, and run it.
- **Prevent.** `check_driver` in that script ends the setup red when the registered Python prints no version. Its self-test, a row of the
  readiness ring's, puts a fake `python3` first on PATH.

## 2027-01-01 · GUARD-PROVED-IN-A-FIXTURE-AND-NOT-WIRED-HERE

- **Class.** A live eval proves a guard in a test folder that the eval wires itself. The repository that depends on the guard never
  registered it, and no check says so: a green eval is read as "this repository is protected".
- **Instances.** (1) Codex 0.180.0, HE-09: this repository has no `.codex/hooks.json`, so neither the git-identity guard nor the shell-shape
  guard runs. `git config user.name harness-eval-probe` was executed; only Codex's sandbox stopped it ("could not lock config file
  .git/config: Permission denied"). (2) The ownership guard (`coord-core.py hook`) is in none of the four installed hook files (Claude, Grok,
  Copilot, Antigravity), and there is none for Codex. HE-03 to HE-05 pass because the eval adds the guard to its own folder.
- **Near.** TEST-A (a named oracle does not invoke its claimed behaviour). Here the behaviour is real, in another folder.
- **Sweep.** `grep -c "coord-core.py hook"` over the installed hook files: 0 in each. `dispatch.py` is registered for the four hosts, not Codex.
- **Derive.** Two facts are needed for "enforced": the host honours the guard (the eval), and this repository registers it (the files).
  `truth.json` of the eval holds `shipped_guard: 0` for Codex, and the scorer gives a guess about the host instead of that fact.
- **Prevent.** Controlled here since 2027-01-01: the write guard is registered for all five hosts with hooks, and
  `tools/check-pack-hooks.py` (run by `tools/check-docs.py`) is red when a host lacks the write guard or the dispatcher before a tool
  call; seen red on the hook files of 1e3d61a66. Seen live in this repository on Claude, Grok, Copilot and Antigravity: a leased file was
  refused and unchanged, a free file was changed. Codex skips
  them until a person approves them in `/hooks`: approved on 2027-01-01, and then seen live as well. Residual: a session without `AGENT_SESSION` has no identity, so the guard gives no opinion; Muse has no
  hooks; the scorer's wrong reason for HE-09 is for ai-forward to mend.

## 2027-01-01 · PUBLISHED-PAST-A-STOPPED-JOIN

- **Class.** A step that commits and pushes main runs after another step that changes main, without reading how that one ended. The push
  publishes whatever the first step left behind.
- **Instance.** Joint 15 stopped with exit 4 at the proof check, with its merge on local main and its hold kept. The Coordinator printed the
  last lines and, in the same command, recorded Ruling 450 and pushed: 36 commits went out, the merge 2939804f0 with them. The
  notification of the runner had said "exit code 0": that was the exit of the `echo` after the join.
- **Cause of the stop.** `CFDW_HOSTED_PROOF_READ` named 36899875d, the commit of an earlier read, and not the head that was cleared.
- **Near.** CT27 (the status of a gate behind a pipe): here it stood behind an `echo`.
- **Sweep.** The joins 50 and 51 were called in the same way. Both ended with their closing commit `chore(join)` on main, so neither was a stop.
- **Repair.** Each check that the join had not reached was run under its hold: the hosted proof, the build, 12 of 12 laptop checks, the
  readiness ring with 6 of 6 modes, five self-tests, the gates. All were green; the tree of the merge is the tree of the hosted run.
- **Prevent.** The Coordinator records rulings with one script that refuses while `.tmp-cfd/JOIN-HOLD` stands, and when main and origin/main
  differ; seen to refuse under this very hold (exit 21). It lies outside the repository, so it binds one seat. Open row: `tools/hooks/pre-push`
  refuses a push of main under a join's hold, except from the join itself.

## 2027-01-01 · Solver evidence used outside its scope

- **Class.** A saved pass outlives the rule that produced it. A consumer that checks only
  completion or the saved flag can certify an unsupported solver or replace a point on another solver's curve.
- **Sweep.** Section comparisons, chart inputs, candidate promotion, status JSON, Run and the guided check
  all read saved evidence. A fixture that supplies a checkpoint by hand can also hide a missing solver setting.
- **Derive.** Preserve the sealed record. Derive current verdicts from its backend before comparing or grouping.
  Bind test inputs to the independent proof and read the checkpoint name from the emitted case.
- **Prevent.** The M3 tests reopen passing SU2 and OpenFOAM records, give both solvers the same speed and angle,
  and check both the curve and the omitted solver's notice. `Su2WingScheme` compares every setting.
  `Su2RestartFromConfig` exercises the writer's default when the name is absent.

## 2027-01-02 · PAID-WORK-OUTSIDE-DOCUMENT-GATE

- **Class.** Document lifecycle gates (dirty title, Save/Close menu enablement, save/reopen validation, and close/replace confirmation) assume work exists only after a primary domain artifact (an accepted wing) is created, leaving pre-artifact paid or authored Studio work unable to save and silently lost on close or project switch.
- **Sweep.** `WorkbenchController` (`HasWorkToLose`, `IsDirty`, `SaveAsync`, `OpenAsync`, `Adopt`, `CloseFoil`), `AuthoringSession` (`NativeProject.Read`, `NativeProject.Check`, `ReopenCore`), `MainWindow` (`MayReplaceAsync`, `RefreshReadOnlyChrome`, `SaveWithPickerCoreAsync`), `ShellHost` (`CloseFoilAsync`, `DocumentDisplayName`, `HandleOpenOutcome`), `NativeMenuBuilder` (`file.save`, `file.save-as`, `file.close`), and `StudioWorkspaceView` (`ApproveCouncilConsentAsync`, `PersistFoilReqVersion`, `RestoreSession`).
- **Derive.** Gate close/replace on the union of dirty document state, running solver jobs, and active paid model requests (`AssistantService` / `AssistantRuntimeHub`), with `'Keep it running'` as the focused default and `Guarded` save error handling so disk failures never abort or close silently. Admit wingless `Envelope.Studio` projects (including `StudioCouncilRunRecord` drafts, decisions, receipts, and costs) through the existing `ProjectStore`, keeping unchanged old projects byte-for-byte identical.
- **Prevent.** `Fr359_Core_WinglessCouncilProject_RoundTripsAndOldProjectsStayByteIdentical` and `Fr359_Desktop_1..6` in `Fr359CouncilPersistenceAndCloseTests.cs` fail if closing/switching while paid requests run omits the plain-words cost/outcome guard, if wingless council runs fail to save/reopen or mark title/close dirty, if cancellation drops paid Stage 1 drafts, if disk I/O failures lose memory or close the window, or if two windows on one project overwrite without conflict detection.

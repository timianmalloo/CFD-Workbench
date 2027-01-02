#!/usr/bin/env python3
"""Run the AI-Forward checks against a consuming repository, including a fresh install."""

import importlib.util
import json
import math
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parent))
from store_subset import partition_names  # noqa: E402

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass


ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = ROOT / "docs" / "ai-forward-pack" / "scripts"
JOIN_CONTRACT = ROOT / "docs" / "coordination" / "join.json"
EXPLORER_PAGES = (ROOT / "docs" / "index.html", ROOT / "docs" / "ai-forward-pack" / "templates" / "docs-explorer.template.html")


def run(script, *arguments, capture=False):
    return subprocess.run(
        [sys.executable, str(script), *arguments],
        cwd=ROOT,
        check=True,
        capture_output=capture,
        text=True,
        encoding="utf-8",
        timeout=120,
    )


def run_lesson_controls():
    """The controls that remain after Ruling 247: each self-test is red on its planted shape. DERIVED-UNBOUND,
    BRIEF-FIXTURE-AGAINST-SPEC, WINDOWS-TEXT-MODE-HASH, PROOF-PII (and the GitHub posters),
    READER-SHARE, the register merge and dispatch gates, and CASE-SCHEMA-UNGATED (cases/tools/validate-cases.py,
    which needs uv or fails by name when it is missing)."""
    for script, arguments in (
        ("check-artifact-bindings.py", ("--self-test",)),
        ("check-artifact-bindings.py", ()),
        ("check-nan-helpers.py", ("--self-test",)),  # FR-355: a comparison helper of the tests that lets NaN pass
        ("check-nan-helpers.py", ()),
        ("check-foildsl-spec-sync.py", ("--self-test",)),
        ("check-foildsl-spec-sync.py", ()),
        ("check-guided-spec-ids.py", ("--self-test",)),  # GUIDED-SPEC-IDS (W4 item 7)
        ("check-guided-spec-ids.py", ()),
        ("trace-brief.py", ("--self-test",)),
        ("check-main-ci.py", ("--self-test",)),  # Ruling 364: a live query would block CI on itself.
        ("ci_whole_run.py", ("--self-test",)),
        ("ci_desktop.py", ("--self-test",)),
        ("check-hosted-run.py", ("--self-test",)),
        ("ci_whole_run.py", ("workflow",)),  # The job that proves the whole run is itself not in the harness matrix.
        ("check-windows-only.py", ("--self-test",)),
        ("verify-xmsg-register.py", ("--self-test",)),
        ("verify-xmsg-register.py", ()),  # Includes xmsg.check on the local register.
        ("check-text-mode-hash.py", ("--self-test",)),
        ("check-text-mode-hash.py", ()),
        ("check-proof-pii.py", ("--self-test",)),
        ("check-proof-pii.py", ()),
        ("check-push-range.py", ("--self-test", "--light")),  # PUSH-RANGE: each class once; the whole self-test is a row of the readiness ring's
        ("check-proof-size.py", ("--self-test",)),
        ("check-proof-size.py", ()),
        ("check-architecture-docs.py", ("--self-test",)),  # FR-229: live check stays out of joins (line numbers move).
        ("post-github-comment.py", ("--self-test",)),  # PII-OUTSIDE-THE-TREE; fast ring, ~0.2 s measured
        ("scan-github-text.py", ("--self-test",)),  # PII-OUTSIDE-THE-TREE; fast ring, ~0.2 s measured; live scan is on demand
        ("check-reader-sharing.py", ("--self-test",)),
        ("check-reader-sharing.py", ()),  # also proof/tools PowerShell, hash-pinned grandfathering of 7 frozen B1/B2 PowerShell hits (Ruling 229); ~0.3 s
        ("merge-defect-register.py", ("--self-test",)),  # JOIN-LOG-CONFLICT; fast ring, ~0.05 s
        ("dispatch-gate.py", ("--self-test",)),
        ("check-copy-ids.py", ("--self-test",)),  # FR-020 (W4 track E): internal ids and jargon in user copy, duplicate COPY ids
        ("check-copy-ids.py", ()),
        ("check-live-regions.py", ("--self-test",)),  # LIVE-SETTING-UNHEARD (Ruling 318, W4 track E5)
        ("check-live-regions.py", ()),
        ("../cases/tools/validate-cases.py", ("--self-test",)),
        ("../cases/tools/validate-cases.py", ()),
    ):
        result = subprocess.run(
            [sys.executable, str(ROOT / "tools" / script), *arguments],
            cwd=ROOT, capture_output=True, text=True, encoding="utf-8", timeout=120,
        )
        print(result.stdout, end="", flush=True)
        if result.returncode != 0:
            print(result.stderr, end="", file=sys.stderr, flush=True)
            raise SystemExit(script + " " + " ".join(arguments) + " failed.")


def join_fetch():
    """The one definition of the join's fetch, with its bound, and of the check of git before it: tools/check-main-ci.py."""
    spec = importlib.util.spec_from_file_location("check_main_ci", ROOT / "tools" / "check-main-ci.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module.GIT_CHECK, module.FETCH


GIT_CHECK, FETCH = join_fetch()
REGEN = ["python3", "docs/ai-forward-pack/scripts/coord-core.py", "regen"]
DERIVE = ["python3", "docs/ai-forward-pack/scripts/docs-graph.py", "derive"]
PROVE_REFRESH = ["python3", "docs/ai-forward-pack/scripts/prove.py", "check", "--stale", "--record"]
# (reader, what it reads, the command that makes it): in `checks` of join.json the command stands before its reader.
JOIN_READS = (
    ("fetch", "options that an old git ignores", GIT_CHECK),
    ("tools/check-main-ci.py", "the head of origin/main", FETCH),
    ("tools/check-docs.py", "the derived views of the merged tree", REGEN),
    ("tools/check-docs.py", "docs/docs-index.js", DERIVE),
    ("tools/check-docs.py", "fresh claim receipts", PROVE_REFRESH),
    ("docs/ai-forward-pack/scripts/run-verify-gates.py", "every tracked file, the derived ones too", REGEN),
    ("docs/ai-forward-pack/scripts/run-verify-gates.py", "every tracked file, the derived ones too", DERIVE),
)


def join_order_problems(checks):
    """One line for each reader of JOIN_READS that stands in `checks` with no earlier command that makes what it reads."""
    problems = []
    for reader, what, maker in JOIN_READS:
        first = next((index for index, command in enumerate(checks) if reader in command and command != GIT_CHECK), None)
        if first is not None and maker not in checks[:first]:
            problems.append(f"{reader} reads {what}, and `{' '.join(maker)}` does not come before it")
    return problems


def check_join_order():
    """JOIN-CHECK-BEFORE-REGEN (Ruling 408 D3 and D6): the join makes what its checks read before they read it."""
    ci, docs = ["python3", "tools/check-main-ci.py"], ["python3", "tools/check-docs.py"]
    gates = ["python3", "docs/ai-forward-pack/scripts/run-verify-gates.py"]
    for case, checks, red in (
        ("the right order", [GIT_CHECK, FETCH, ci, REGEN, DERIVE, PROVE_REFRESH, docs, gates], []),
        ("the fetch removed", [GIT_CHECK, ci, REGEN, DERIVE, PROVE_REFRESH, docs, gates], [(ci, FETCH)]),
        ("the fetch with no bound", [GIT_CHECK, ["git", "fetch", "origin", "main"], ci, REGEN, DERIVE, PROVE_REFRESH, docs, gates], [(ci, FETCH)]),
        ("the fetch after the check", [GIT_CHECK, ci, FETCH, REGEN, DERIVE, PROVE_REFRESH, docs, gates], [(ci, FETCH)]),
        ("the git version after the fetch", [FETCH, GIT_CHECK, ci, REGEN, DERIVE, PROVE_REFRESH, docs, gates], [(("git", "fetch"), GIT_CHECK)]),
        ("the derive after check-docs", [GIT_CHECK, FETCH, ci, REGEN, PROVE_REFRESH, docs, DERIVE, gates], [(docs, DERIVE)]),
        ("the derive removed", [GIT_CHECK, FETCH, ci, REGEN, PROVE_REFRESH, docs, gates], [(docs, DERIVE), (gates, DERIVE)]),
        ("the prove refresh removed", [GIT_CHECK, FETCH, ci, REGEN, DERIVE, docs, gates], [(docs, PROVE_REFRESH)]),
        ("the regen removed", [GIT_CHECK, FETCH, ci, DERIVE, PROVE_REFRESH, docs, gates], [(docs, REGEN), (gates, REGEN)]),
        ("the regen between the two readers", [GIT_CHECK, FETCH, ci, DERIVE, PROVE_REFRESH, docs, REGEN, gates], [(docs, REGEN)]),
    ):
        found = join_order_problems(checks)
        red = [f"{reader[1]} reads .* and `{re.escape(' '.join(maker))}` does not come before it" for reader, maker in red]
        if len(found) != len(red) or not all(map(re.fullmatch, red, found)):
            raise SystemExit(f"JOIN-ORDER self-test failed: {case}: expected {red}, got {found}")
    problems = join_order_problems(json.loads(JOIN_CONTRACT.read_text(encoding="utf-8"))["checks"])
    if problems:
        raise SystemExit(f"JOIN-ORDER: {JOIN_CONTRACT.relative_to(ROOT).as_posix()}: " + "; ".join(problems))
    print("join order ok: each check of the join stands after the command that makes what it reads", flush=True)


def check_store_subset():
    """STORE-SUBSET: the umask partition rule caught statically instead of waiting for readiness."""
    partition_names()
    print("store subset ok: umask partition holds statically", flush=True)


def check_backlog_kinds():
    """FR-219: fail when a forensic-review backlog row puts status text in the Kind column."""
    allowed = frozenset({"issue", "risk", "todo", "defect", "gap", "feature", "verification"})
    row_re = re.compile(r"^\| \**(FR-\d+)")

    def find_bad(rel_path: str, text: str) -> list[tuple[str, int, str, str]]:
        bad: list[tuple[str, int, str, str]] = []
        for lineno, line in enumerate(text.splitlines(), 1):
            m = row_re.match(line)
            if not m:
                continue
            parts = line.split("|", 3)
            raw_kind = parts[2].replace("*", "").strip() if len(parts) >= 3 else ""
            first = raw_kind.split()[0] if raw_kind.split() else ""
            word = re.sub(r"[^A-Za-z0-9]", "", first).lower()
            if word not in allowed:
                bad.append((rel_path, lineno, m.group(1), raw_kind))
        return bad

    planted_red = "| FR-999 | done 2026-12-19 (abc) | P1 | body | status |\n"
    planted_green = (
        "| FR-991 | todo (P1) | x | a \\| b |\n"
        "| **FR-992** | **defect** | x | y |\n"
        "| FR-993 | risk; FR-110's follow-up | x | y |\n"
    )
    if not find_bad("<planted-red>", planted_red):
        raise SystemExit("FR-219 self-test failed: planted red backlog row was not caught.")
    if find_bad("<planted-green>", planted_green):
        raise SystemExit("FR-219 self-test failed: planted green backlog row was flagged.")

    hits: list[tuple[str, int, str, str]] = []
    for path in sorted((ROOT / "docs" / "backlog").glob("forensic-review-*.md")):
        rel = path.relative_to(ROOT).as_posix()
        hits.extend(find_bad(rel, path.read_text(encoding="utf-8")))
    if hits:
        for rel, lineno, fr_id, raw_kind in hits:
            print(f"BACKLOG-KIND-STATUS FAIL: {rel}:{lineno}: {fr_id}: kind={raw_kind!r}", flush=True)
        raise SystemExit(f"FR-219: {len(hits)} backlog row(s) have kind/status disagreement.")
    print("backlog kind/status ok: 0 disagreements", flush=True)


def graph_source_headroom(docs, script, pages):
    """(limit, failures, notices) for the Markdown sources of the graph under `docs`. The walk is the graph script's own, so
    the check reads the files that `derive` reads. The limit is the smallest among the readers of a source: the script and
    each Explorer page (Ruling 393 D4). Exits when a reader gives no usable limit."""
    reader = Path(script)
    try:
        spec = importlib.util.spec_from_file_location("docs_graph_for_headroom", script)
        graph = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(graph)
        limit = graph.CONTEXT_LIMITS["fileBytes"]
        if type(limit) is not int or limit <= 0:
            raise ValueError(f"fileBytes is {limit!r}")
        candidates, problems = graph._markdown_candidates(str(docs))
    except (Exception, SystemExit) as exc:  # fail closed on every way a changed script can miss: no file, name, key or number, or an exit
        raise SystemExit(f"GRAPH-SOURCE-HEADROOM: the limit cannot be read from {Path(script).name}: {type(exc).__name__}: {exc}")
    for page in pages:
        found = re.findall(r"^\s*const SOURCE_MAX_BYTES = (.*?);", page.read_text(encoding="utf-8"), re.M) if page.is_file() else []
        if len(found) != 1 or not re.fullmatch(r"[1-9]\d*( \* [1-9]\d*)*", found[0]):
            raise SystemExit(f"GRAPH-SOURCE-HEADROOM: the limit cannot be read from {page.name}: SOURCE_MAX_BYTES is {found}")
        page_limit = math.prod(int(factor) for factor in found[0].split(" * "))
        if page_limit < limit:
            limit, reader = page_limit, page
    failures = [f"{p['file']}: not measured: {p['problem']}" for p in problems]
    notices = []
    for path, rel in candidates:
        size = Path(path).stat().st_size
        if size * 10 > limit * 9:
            failures.append(f"{rel}: {size} bytes, over nine tenths of the limit of {limit} in {reader.name}")
        elif size * 2 >= limit:
            notices.append(f"{rel}: {size} bytes, {size * 100 // limit} % of the limit of {limit} in {reader.name}")
    return limit, failures, notices


def check_graph_source_headroom():
    """GRAPH-SOURCE-HEADROOM (Ruling 389 D1): `derive` stops on a source over the per-file limit, and no other check runs it.
    This one goes red before that, and also when a pack update puts the pack's own limit back."""
    script = SCRIPTS / "docs-graph.py"

    def self_test_fails(case):
        raise SystemExit(f"GRAPH-SOURCE-HEADROOM self-test failed: {case}")

    with tempfile.TemporaryDirectory(prefix="cfd-workbench-headroom-") as directory:
        docs = Path(directory) / "docs"
        (docs / "ai-forward-pack").mkdir(parents=True)
        limit = graph_source_headroom(docs, script, ())[0]
        nine, half = limit * 9 // 10, (limit + 1) // 2
        for name, size in (("over.md", nine + 1), ("at-nine.md", nine), ("at-half.md", half), ("under.md", half - 1),
                           ("over.html", limit + 1), ("ai-forward-pack/over.md", limit + 1)):
            with open(docs / name, "wb") as planted:
                planted.truncate(size)
        _, failures, notices = graph_source_headroom(docs, script, ())
        if [f.split(":")[0] for f in failures] != ["docs/over.md"] or str(nine + 1) not in failures[0]:
            self_test_fails(f"one planted source is over nine tenths, got {failures}")
        if [n.split(":")[0] for n in notices] != ["docs/at-half.md", "docs/at-nine.md"]:
            self_test_fails(f"two planted sources are between one half and nine tenths, got {notices}")
        for case, text in (("no limit", "CONTEXT_LIMITS = {}\n"), ("no number", 'CONTEXT_LIMITS = {"fileBytes": None}\n'),
                           ("an exit at import", "raise SystemExit(0)\n"), ("no script", None)):
            changed = Path(directory) / f"{case.replace(' ', '-')}.py"
            if text is not None:
                changed.write_text(text + "def _markdown_candidates(root):\n    return [], []\n", encoding="utf-8", newline="\n")
            try:
                graph_source_headroom(docs, changed, ())
            except SystemExit as closed:
                if changed.name in str(closed):  # a message, and so exit 1; the exit of the script itself may be 0
                    continue
            self_test_fails(f"{case}: it did not fail closed")

        small = Path(directory) / "small"
        small.mkdir()
        (small / "source.md").write_text("x" * 1000, encoding="utf-8", newline="\n")
        page, template = Path(directory) / "page.html", Path(directory) / "page.template.html"
        wide, narrow, missed = "const SOURCE_MAX_BYTES = 64 * 1024;", "const SOURCE_MAX_BYTES = 1024;", []
        for case, page_text, template_text, binds in (
            ("equal limits", wide, wide, None),
            ("a page with a smaller limit than the script", narrow, narrow, page.name),
            ("a template that differs from the page", wide, narrow, template.name),
            ("a page with no limit", "", wide, "closed"),
            ("a page with a limit that is no product of integers", "const SOURCE_MAX_BYTES = Infinity;", wide, "closed"),
            ("a page with two limits", wide + "\n" + narrow, wide, "closed"),
        ):
            page.write_text(page_text + "\n", encoding="utf-8", newline="\n")
            template.write_text(template_text + "\n", encoding="utf-8", newline="\n")
            try:
                failures = graph_source_headroom(small, script, (page, template))[1]
                right = not failures if binds is None else len(failures) == 1 and failures[0].endswith(f"in {binds}")
            except SystemExit as closed:
                right = binds == "closed" and page.name in str(closed)
            if not right:
                missed.append(case)
        if missed:
            self_test_fails("; ".join(missed))

    limit, failures, notices = graph_source_headroom(ROOT / "docs", script, EXPLORER_PAGES)
    for notice in notices:
        print(f"GRAPH-SOURCE-HEADROOM notice: {notice}", flush=True)
    if failures:
        for failure in failures:
            print(f"GRAPH-SOURCE-HEADROOM FAIL: {failure}", flush=True)
        raise SystemExit(f"GRAPH-SOURCE-HEADROOM: {len(failures)} graph source(s) without headroom.")
    print(f"graph source headroom ok: limit {limit} bytes, {len(notices)} notice(s)", flush=True)


def check_heaviest_root():
    """GRAPH-CHUNK-LIMIT (Ruling 397 D3): a session grounds at 2 hops from any document. The heaviest root stands for all of
    them: 1399 of 2048 chunks when every root was counted on 2026-12-29."""
    root = "spec-amendments-1-7"
    try:
        run(SCRIPTS / "docs-graph.py", "context", "--id", root, "--hops", "2", capture=True)
    except subprocess.CalledProcessError as error:
        raise SystemExit(f"GRAPH-CHUNK-LIMIT: a context of 2 hops from {root} exits {error.returncode}: {error.stderr.strip()}")
    print(f"graph chunk limit ok: a context of 2 hops from {root} exits 0", flush=True)


def check_python_pin():
    """PYTHON-PIN (Ruling 327 D3, FR-061): the gates run the interpreter CI runs. CI's setup-python reads .python-version;
    a local gate under another version would pass a stdlib API the pin lacks (the read_text(newline=) red on main)."""
    pinned = (ROOT / ".python-version").read_text(encoding="utf-8").strip()
    running = "%d.%d.%d" % sys.version_info[:3]
    if running != pinned:
        raise SystemExit(
            f"PYTHON-PIN: check-docs runs under Python {running}, but .python-version pins {pinned}.\n"
            "  remedy: bash tools/ensure-python.sh (installs the pin if it is missing), then run the command it prints.")
    print(f"python pin ok: {running}", flush=True)


def main():
    check_python_pin()
    check_join_order()
    check_store_subset()
    check_backlog_kinds()
    check_graph_source_headroom()
    run(ROOT / "tools" / "check-merge-bindings.py", "--self-test")
    run(ROOT / "tools" / "check-merge-bindings.py")
    run(ROOT / "tools" / "check-pack-hooks.py")
    run(SCRIPTS / "context-budget.py", "prefix", "--gate")
    run(SCRIPTS / "prove.py", "gate")
    run(SCRIPTS / "prove.py", "ratchet")
    run(ROOT / "tools" / "check-rollup-links.py")
    # RULINGS-VOLUMES, RULINGS-SEAL (FR-291): one planted tree for each refusal of the register.
    run(SCRIPTS / "coord_rulings.py", "--self-test")
    # FR-028: an ADR's status matches the ruling that accepted it (superseded passes when a successor names it).
    run(ROOT / "tools" / "check-adr-status.py", "--self-test")
    run(ROOT / "tools" / "check-adr-status.py")
    run(ROOT / "tools" / "coordination" / "check-process-match.py")
    run(ROOT / "tools" / "coordination" / "check-test-paths.py")
    # CI-ONLY-GUARD: the Windows-only scan (Ruling 310 D1) runs on every commit gate, not only in CI.
    run(ROOT / "tools" / "check-windows-only.py")
    run_lesson_controls()
    graph =SCRIPTS / "docs-graph.py"
    if (ROOT / "docs" / "docs-index.js").exists():
        run(graph, "validate")
        run(graph, "freshness", "--gate", "warn")
        check_heaviest_root()
    else:
        # INSTALL forbids seeding an index. The audit tool creates its own landing
        # document during installation; allow only that exact bootstrap state.
        # The first content workflow must create and commit the derived index.
        inventory = json.loads(run(graph, "inventory", capture=True).stdout)
        print(json.dumps(inventory, indent=2), flush=True)
        bootstrap = (
            inventory["artifacts"] == 0 and not inventory["orphans"]
        ) or (
            inventory["artifacts"] == 1 and inventory["orphans"] == ["audit-log"]
        )
        if (
            not bootstrap
            or inventory["problems"]
            or inventory["index_drift"] != ["docs-index.js missing"]
        ):
            raise SystemExit("Documentation exists or is invalid: run docs-graph.py derive and validate.")
        print("Fresh install: only bootstrap metadata; index creation deferred to the first content workflow.", flush=True)

    # The reference checker expects scripts/ and knowledge/ beneath the same root.
    # Stage that layout temporarily using the actual installed foundation files.
    with tempfile.TemporaryDirectory(prefix="cfd-workbench-foundation-") as directory:
        staging = Path(directory)
        (staging / "scripts").mkdir()
        checker = staging / "scripts" / "foundation-check.py"
        shutil.copy2(SCRIPTS / "foundation-check.py", checker)
        shutil.copytree(ROOT / ".claude" / "knowledge", staging / "knowledge")
        run(checker)

    run(SCRIPTS / "audit-log.py", "verify")
    print("Documentation checks passed.", flush=True)


if __name__ == "__main__":
    main()

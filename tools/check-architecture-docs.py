#!/usr/bin/env python3
"""FR-229: validate architecture docs, citation resolution, and load-bearing review-by dates.

Architecture documents:
  - docs/architecture.md (entry document)
  - docs/architecture/application.md (accepted)
  - docs/architecture/cfd-studio.md (accepted)

Load-bearing documents: markdown files under docs/ (excluding docs/ai-forward-pack/) whose
frontmatter has type in {architecture, adr, spec} and status == accepted.

Exit 1 when:
  A. docs/architecture.md is missing, or lacks any required heading:
     ## OpenFOAM, ## WSL, ## Studio, ## Council, ## Live GPU tier.
  B. One of those five sections has no Verified row with a citation.
  C. A table row in docs/architecture.md, or in ## As built of application.md / cfd-studio.md,
     lacks exactly one of Verified, Inferred, Flagged in a Confidence column; or either
     ## As built section is missing.
  D. A Verified row there has no citation, or a citation `path:line` (`symbol`) does not resolve
     to a tracked file whose exact 1-based line contains symbol.
  E. A load-bearing document has a review-by date before today ('none while accepted' passes).

check-docs.py runs only --self-test so other tracks moving code lines do not break joins.
"""
from __future__ import annotations

import datetime as dt
from pathlib import Path
import re
import subprocess
import sys
import tempfile

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]
REQUIRED_HEADINGS = ("OpenFOAM", "WSL", "Studio", "Council", "Live GPU tier")
ACCEPTED_ARCH_DOCS = ("docs/architecture/application.md", "docs/architecture/cfd-studio.md")
LOAD_BEARING_TYPES = frozenset({"architecture", "adr", "spec"})
CONFIDENCE_RE = re.compile(r"\b(Verified|Inferred|Flagged)\b")
CITATION_RE = re.compile(r"`([^`]+):(\d+)`\s*\(`([^`]+)`\)")
HEADING_RE = re.compile(r"^(##)\s+(.*?)\s*$")
SEP_CELL_RE = re.compile(r"^:?-{1,}:?$")
DATE_RE = re.compile(r"^\d{4}-\d{2}-\d{2}$")
SPLIT_PIPE_RE = re.compile(r"(?<!\\)\|")
COMMENT_LINE_RE = re.compile(r"^\s*(?:///|//|/\*|\*(?:\s|$)|#|<!--)")
DECL_LINE_RE = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*"
    r"(?:(?:public|internal|protected|private|static|sealed|abstract|partial|readonly|ref|file|unsafe|new|extern)\s+)*"
    r"(?:class|record(?:\s+(?:class|struct))?|interface|struct|enum|delegate|namespace)\s+[A-Za-z_][A-Za-z0-9_.:<>]*"
)


def strip_line_comments(src_lines: list[str], cpath: str) -> list[str]:
    """Return the non-comment text of each line, tracking multi-line /* ... */ and <!-- ... --> blocks."""
    if cpath.lower().endswith(".md"):
        return list(src_lines)
    out: list[str] = []
    in_block: str | None = None
    for line in src_lines:
        code: list[str] = []
        i, n = 0, len(line)
        in_str: str | None = None
        while i < n:
            if in_block == "/*":
                end = line.find("*/", i)
                if end < 0:
                    i = n
                else:
                    in_block = None
                    i = end + 2
                continue
            if in_block == "<!--":
                end = line.find("-->", i)
                if end < 0:
                    i = n
                else:
                    in_block = None
                    i = end + 3
                continue
            ch = line[i]
            if in_str:
                code.append(ch)
                if ch == "\\" and i + 1 < n:
                    code.append(line[i + 1])
                    i += 2
                    continue
                if ch == in_str:
                    in_str = None
                i += 1
                continue
            if line.startswith("/*", i):
                in_block = "/*"
                i += 2
                continue
            if line.startswith("<!--", i):
                in_block = "<!--"
                i += 4
                continue
            if line.startswith("//", i):
                break
            if ch == "#" and not "".join(code).strip():
                break
            if ch in ('"', "'"):
                in_str = ch
            code.append(ch)
            i += 1
        out.append("".join(code))
    return out


def is_declaration_only_line(code_line: str) -> bool:
    """True when code_line is a type/namespace declaration header with no inline implementation body."""
    if not DECL_LINE_RE.match(code_line):
        return False
    brace = code_line.find("{")
    if brace < 0:
        return True
    body = code_line[brace + 1 :].strip()
    if body.endswith("}"):
        body = body[:-1].strip()
    body = body.strip(";").strip()
    return not body


def frontmatter(text: str) -> str:
    if not text.startswith("---"):
        return ""
    lines = text.splitlines()
    if not lines or lines[0].strip() != "---":
        return ""
    for idx in range(1, len(lines)):
        if lines[idx].strip() == "---":
            return "\n".join(lines[1:idx])
    return ""


def fm_field(block: str, name: str) -> str | None:
    match = re.search(rf"^{re.escape(name)}:\s*(.+?)\s*$", block, re.MULTILINE)
    if not match:
        return None
    return match.group(1).strip().strip("\"'")


def tracked_files(root: Path) -> set[str]:
    ls = subprocess.run(["git", "ls-files", "-z"], cwd=root, capture_output=True, check=True)
    return {raw.decode("utf-8", errors="surrogateescape") for raw in ls.stdout.split(b"\x00") if raw}


def strip_code_fences(text: str) -> list[tuple[int, str]]:
    """Return (1-based lineno, line) pairs outside fenced code blocks."""
    out: list[tuple[int, str]] = []
    in_fence = False
    for lineno, line in enumerate(text.splitlines(), 1):
        stripped = line.lstrip()
        if stripped.startswith("```") or stripped.startswith("~~~"):
            in_fence = not in_fence
            continue
        if not in_fence:
            out.append((lineno, line))
    return out


def split_row(line: str) -> list[str]:
    s = line.strip()
    if s.startswith("|"):
        s = s[1:]
    if s.endswith("|") and not s.endswith(r"\|"):
        s = s[:-1]
    return [cell.replace(r"\|", "|").strip() for cell in SPLIT_PIPE_RE.split(s)]


def is_separator_row(cells: list[str]) -> bool:
    return bool(cells) and all(SEP_CELL_RE.match(c) for c in cells)


def extract_h2_sections(text: str) -> dict[str, list[tuple[int, str]]]:
    sections: dict[str, list[tuple[int, str]]] = {}
    current: str | None = None
    for lineno, line in strip_code_fences(text):
        m = HEADING_RE.match(line)
        if m:
            current = m.group(2).strip()
            sections.setdefault(current, [])
            continue
        if line.startswith("# "):
            current = None
            continue
        if current is not None:
            sections[current].append((lineno, line))
    return sections


def parse_tables(lines: list[tuple[int, str]]) -> list[tuple[int, list[str], list[tuple[int, list[str]]]]]:
    """Return list of (header_lineno, headers, [(row_lineno, cells), ...])."""
    tables: list[tuple[int, list[str], list[tuple[int, list[str]]]]] = []
    i = 0
    while i < len(lines):
        lineno, raw = lines[i]
        if "|" in raw and i + 1 < len(lines):
            headers = split_row(raw)
            sep_cells = split_row(lines[i + 1][1])
            if len(headers) >= 2 and len(sep_cells) == len(headers) and is_separator_row(sep_cells):
                rows: list[tuple[int, list[str]]] = []
                j = i + 2
                while j < len(lines) and "|" in lines[j][1] and lines[j][1].strip():
                    rows.append((lines[j][0], split_row(lines[j][1])))
                    j += 1
                tables.append((lineno, headers, rows))
                i = j
                continue
        i += 1
    return tables


def check_table_lines(
    root: Path,
    rel: str,
    lines: list[tuple[int, str]],
    tracked: set[str],
    line_cache: dict[str, list[str]],
    errors: list[str],
    code_cache: dict[str, list[str]] | None = None,
) -> tuple[int, list[tuple[int, str]]]:
    """Check C and D for every table in lines. Returns (verified_with_citations_count, counts)."""
    if code_cache is None:
        code_cache = {}
    verified_cited = 0
    found: list[tuple[int, str]] = []
    for hline, headers, rows in parse_tables(lines):
        conf_idx = next((idx for idx, h in enumerate(headers) if h.strip().lower() == "confidence"), None)
        if conf_idx is None:
            errors.append(f"ARCH-C {rel}:{hline}: table lacks a Confidence column")
            continue
        for rline, cells in rows:
            if conf_idx >= len(cells):
                errors.append(f"ARCH-C {rel}:{rline}: row missing Confidence cell")
                continue
            labels = CONFIDENCE_RE.findall(cells[conf_idx])
            if len(labels) != 1:
                errors.append(
                    f"ARCH-C {rel}:{rline}: Confidence cell {cells[conf_idx]!r} must hold exactly one of Verified, Inferred, Flagged"
                )
                continue
            label = labels[0]
            found.append((rline, label))
            if label != "Verified":
                continue
            row_text = " | ".join(cells)
            citations = list(CITATION_RE.finditer(row_text))
            if not citations:
                errors.append(f"ARCH-D {rel}:{rline}: Verified row has no `path:line` (`symbol`) citation")
                continue
            all_ok = True
            for cit in citations:
                cpath, cline_s, symbol = cit.group(1), cit.group(2), cit.group(3)
                cline = int(cline_s)
                if cpath not in tracked:
                    errors.append(f"ARCH-D {rel}:{rline}: cited file is not tracked: {cpath}:{cline}")
                    all_ok = False
                    continue
                if cpath not in line_cache:
                    full = root / cpath
                    if not full.is_file():
                        errors.append(f"ARCH-D {rel}:{rline}: cited file missing on disk: {cpath}:{cline}")
                        all_ok = False
                        continue
                    line_cache[cpath] = full.read_text(encoding="utf-8", errors="replace").splitlines()
                src_lines = line_cache[cpath]
                if cpath not in code_cache:
                    code_cache[cpath] = strip_line_comments(src_lines, cpath)
                if cline < 1 or cline > len(src_lines):
                    errors.append(
                        f"ARCH-D {rel}:{rline}: cited line out of range: {cpath}:{cline} (1..{len(src_lines)})"
                    )
                    all_ok = False
                    continue
                target_line = src_lines[cline - 1]
                code_line = code_cache[cpath][cline - 1]
                if symbol not in target_line:
                    errors.append(
                        f"ARCH-D {rel}:{rline}: symbol {symbol!r} not found at {cpath}:{cline}"
                    )
                    all_ok = False
                elif not cpath.lower().endswith(".md") and (
                    COMMENT_LINE_RE.match(target_line) or not code_line.strip()
                ):
                    errors.append(
                        f"ARCH-D {rel}:{rline}: comment-only line cannot support Verified claim: {cpath}:{cline}"
                    )
                    all_ok = False
                elif is_declaration_only_line(code_line):
                    errors.append(
                        f"ARCH-D {rel}:{rline}: declaration-only line cannot support Verified claim: {cpath}:{cline}"
                    )
                    all_ok = False
            if all_ok:
                verified_cited += 1
    return verified_cited, found


def check_repo(root: Path, today: dt.date | None = None) -> tuple[int, list[str]]:
    if today is None:
        today = dt.date.today()
    errors: list[str] = []
    tracked = tracked_files(root)
    line_cache: dict[str, list[str]] = {}

    entry_rel = "docs/architecture.md"
    entry_path = root / entry_rel
    if not entry_path.is_file():
        errors.append(f"ARCH-A {entry_rel}: missing entry architecture document")
    else:
        text = entry_path.read_text(encoding="utf-8", errors="replace")
        sections = extract_h2_sections(text)
        # Check C and D on every table in docs/architecture.md (outside code fences).
        check_table_lines(root, entry_rel, strip_code_fences(text), tracked, line_cache, errors)
        # Check A and B for the five required sections.
        for heading in REQUIRED_HEADINGS:
            if heading not in sections:
                errors.append(f"ARCH-A {entry_rel}: missing heading '## {heading}'")
                continue
            sec_errors: list[str] = []
            verified_cited, _ = check_table_lines(root, entry_rel, sections[heading], tracked, line_cache, sec_errors)
            if verified_cited < 1:
                errors.append(f"ARCH-B {entry_rel}: section '## {heading}' has no Verified row with a resolving citation")

    for rel in ACCEPTED_ARCH_DOCS:
        path = root / rel
        if not path.is_file():
            errors.append(f"ARCH-C {rel}: missing accepted architecture document")
            continue
        sections = extract_h2_sections(path.read_text(encoding="utf-8", errors="replace"))
        if "As built" not in sections:
            errors.append(f"ARCH-C {rel}: missing '## As built' section")
            continue
        check_table_lines(root, rel, sections["As built"], tracked, line_cache, errors)

    # Check E across all load-bearing docs under docs/ (excluding pack templates).
    docs_dir = root / "docs"
    if docs_dir.is_dir():
        for path in sorted(docs_dir.rglob("*.md")):
            rel = path.relative_to(root).as_posix()
            if rel.startswith("docs/ai-forward-pack/") or rel.startswith("docs/proof/"):
                continue
            block = frontmatter(path.read_text(encoding="utf-8", errors="replace"))
            if not block:
                continue
            doc_type = (fm_field(block, "type") or "").lower()
            doc_status = (fm_field(block, "status") or "").lower()
            if doc_type not in LOAD_BEARING_TYPES or doc_status != "accepted":
                continue
            review_by = fm_field(block, "review-by")
            if review_by is None:
                errors.append(f"ARCH-E {rel}: load-bearing document lacks review-by")
                continue
            if review_by.lower() == "none while accepted":
                continue
            if not DATE_RE.match(review_by):
                errors.append(f"ARCH-E {rel}: invalid review-by value {review_by!r}")
                continue
            due = dt.date.fromisoformat(review_by)
            if due < today:
                errors.append(f"ARCH-E {rel}: review-by {review_by} is before {today.isoformat()} ({doc_type}, accepted)")

    if errors:
        return 1, errors
    return 0, [f"architecture docs ok: {entry_rel}, {len(ACCEPTED_ARCH_DOCS)} accepted docs, load-bearing dates current"]


def _git(cwd: Path, *args: str) -> None:
    subprocess.run(["git", *args], cwd=cwd, check=True, capture_output=True)


def _base_entry_doc(overrides: dict[str, str] | None = None) -> str:
    sections = {
        "OpenFOAM": "| Claim | Citation | Confidence |\n|---|---|---|\n| Ok | `src/a.cs:3` (`ComputeAlpha`) | Verified |",
        "WSL": "| Claim | Citation | Confidence |\n|---|---|---|\n| Ok | `src/a.cs:3` (`ComputeAlpha`) | Verified |",
        "Studio": "| Claim | Citation | Confidence |\n|---|---|---|\n| Ok | `src/a.cs:3` (`ComputeAlpha`) | Verified |",
        "Council": "| Claim | Citation | Confidence |\n|---|---|---|\n| Ok | `src/a.cs:3` (`ComputeAlpha`) | Verified |",
        "Live GPU tier": "| Claim | Citation | Confidence |\n|---|---|---|\n| Ok | `src/a.cs:3` (`ComputeAlpha`) | Verified |",
    }
    if overrides:
        sections.update(overrides)
    parts = [
        "---\nid: arch\ntype: architecture\nstatus: in-review\nreview-by: 2027-06-29\n---\n\n# Architecture\n",
    ]
    for h in REQUIRED_HEADINGS:
        if h in sections:
            parts.append(f"## {h}\n\n{sections[h]}\n")
    return "\n".join(parts)


def _accepted_doc(doc_id: str, review_by: str = "none while accepted", with_as_built: bool = True, as_built_body: str = "") -> str:
    body = as_built_body or "| Claim | Citation | Confidence |\n|---|---|---|\n| Ok | `src/a.cs:3` (`ComputeAlpha`) | Verified |"
    sec = f"\n## As built\n\n{body}\n" if with_as_built else "\n## Overview\n\nNo section.\n"
    return f"---\nid: {doc_id}\ntype: architecture\nstatus: accepted\nreview-by: {review_by}\n---\n\n# {doc_id}\n{sec}"


def self_test() -> int:
    today = dt.date(2026, 12, 29)
    with tempfile.TemporaryDirectory(prefix="arch-docs-selftest-") as tmp:
        repo = Path(tmp)
        (repo / "src").mkdir(parents=True)
        (repo / "docs" / "architecture").mkdir(parents=True)
        (repo / "docs" / "adr").mkdir(parents=True)
        _git(repo, "init", "-q")
        _git(repo, "config", "core.autocrlf", "false")
        _git(repo, "config", "user.email", "test@example.invalid")
        _git(repo, "config", "user.name", "Test")
        (repo / "src" / "a.cs").write_text(
            "/// <summary>Alpha doc comment</summary>\n"
            "public sealed class Alpha {\n"
            "    public int Run() => ComputeAlpha(42);\n"
            "}\n"
            "public interface IAlpha {}\n"
            "public sealed record AlphaRec(int X);\n"
            "/*\n"
            "    BlockInterior mentions ComputeAlpha without a leading star\n"
            "*/\n"
            "public sealed class InlineAlpha { public int Run() => ComputeAlpha(7); }\n",
            encoding="utf-8", newline="\n",
        )
        (repo / "docs" / "architecture.md").write_text(_base_entry_doc(), encoding="utf-8", newline="\n")
        (repo / "docs" / "architecture" / "application.md").write_text(_accepted_doc("app"), encoding="utf-8", newline="\n")
        (repo / "docs" / "architecture" / "cfd-studio.md").write_text(_accepted_doc("studio"), encoding="utf-8", newline="\n")
        (repo / "docs" / "adr" / "0001-ok.md").write_text(
            "---\nid: adr-1\ntype: adr\nstatus: accepted\nreview-by: none while accepted\n---\n",
            encoding="utf-8", newline="\n",
        )
        (repo / "docs" / "adr" / "0002-draft.md").write_text(
            "---\nid: adr-2\ntype: adr\nstatus: in-review\nreview-by: 2020-01-01\n---\n",
            encoding="utf-8", newline="\n",
        )
        _git(repo, "add", ".")
        _git(repo, "commit", "-q", "-m", "init")

        # Clean baseline
        rc, msgs = check_repo(repo, today=today)
        assert rc == 0, msgs

        # A: missing docs/architecture.md
        (repo / "docs" / "architecture.md").unlink()
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any(m.startswith("ARCH-A ") for m in msgs), msgs

        # A: missing heading
        txt = _base_entry_doc().replace("## WSL", "## Removed")
        (repo / "docs" / "architecture.md").write_text(txt, encoding="utf-8", newline="\n")
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-A" in m and "## WSL" in m for m in msgs), msgs

        # B: section with no Verified row
        (repo / "docs" / "architecture.md").write_text(
            _base_entry_doc({"Council": "| Claim | Confidence |\n|---|---|\n| Maybe | Inferred |"}),
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-B" in m and "## Council" in m for m in msgs), msgs

        # C: missing Confidence column in docs/architecture.md
        (repo / "docs" / "architecture.md").write_text(
            _base_entry_doc() + "\n## Drift\n\n| A | B |\n|---|---|\n| x | y |\n",
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-C" in m and "Confidence column" in m for m in msgs), msgs

        # C: two confidence labels in one cell
        (repo / "docs" / "architecture.md").write_text(
            _base_entry_doc({"Studio": "| Claim | Citation | Confidence |\n|---|---|---|\n| Bad | `src/a.cs:3` (`ComputeAlpha`) | Verified Inferred |"}),
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-C" in m and "exactly one" in m for m in msgs), msgs

        # C: missing ## As built section
        (repo / "docs" / "architecture.md").write_text(_base_entry_doc(), encoding="utf-8", newline="\n")
        (repo / "docs" / "architecture" / "cfd-studio.md").write_text(_accepted_doc("studio", with_as_built=False), encoding="utf-8", newline="\n")
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-C" in m and "As built" in m for m in msgs), msgs
        (repo / "docs" / "architecture" / "cfd-studio.md").write_text(_accepted_doc("studio"), encoding="utf-8", newline="\n")

        # D: Verified row missing citation
        (repo / "docs" / "architecture.md").write_text(
            _base_entry_doc({"OpenFOAM": "| Claim | Citation | Confidence |\n|---|---|---|\n| NoCit | none | Verified |"}),
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-D" in m and "no `path:line`" in m for m in msgs), msgs

        # D: wrong symbol at line
        (repo / "docs" / "architecture.md").write_text(
            _base_entry_doc({"OpenFOAM": "| Claim | Citation | Confidence |\n|---|---|---|\n| Bad | `src/a.cs:3` (`Beta`) | Verified |"}),
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-D" in m and "Beta" in m for m in msgs), msgs

        # D: declaration-only & comment-only citations rejected (GV r2 / A7 anti-gaming)
        for bad_line, bad_sym, why in (
            (1, "Alpha", "comment-only"),
            (2, "Alpha", "declaration-only"),
            (5, "IAlpha", "declaration-only"),
            (6, "AlphaRec", "declaration-only"),
            (8, "ComputeAlpha", "comment-only"),
        ):
            (repo / "docs" / "architecture.md").write_text(
                _base_entry_doc({"OpenFOAM": f"| Claim | Citation | Confidence |\n|---|---|---|\n| Bad | `src/a.cs:{bad_line}` (`{bad_sym}`) | Verified |"}),
                encoding="utf-8", newline="\n",
            )
            rc, msgs = check_repo(repo, today=today)
            assert rc == 1 and any("ARCH-D" in m and why in m for m in msgs), (bad_line, bad_sym, rc, msgs)

        # D: inline implementation on a declaration line is accepted
        (repo / "docs" / "architecture.md").write_text(
            _base_entry_doc({"OpenFOAM": "| Claim | Citation | Confidence |\n|---|---|---|\n| Inline | `src/a.cs:10` (`ComputeAlpha`) | Verified |"}),
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 0, msgs

        # D: untracked file
        (repo / "src" / "untracked.cs").write_text("public class Gamma {}\n", encoding="utf-8", newline="\n")
        (repo / "docs" / "architecture.md").write_text(
            _base_entry_doc({"OpenFOAM": "| Claim | Citation | Confidence |\n|---|---|---|\n| Bad | `src/untracked.cs:1` (`Gamma`) | Verified |"}),
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-D" in m and "not tracked" in m for m in msgs), msgs

        # E: expired load-bearing doc
        (repo / "docs" / "architecture.md").write_text(_base_entry_doc(), encoding="utf-8", newline="\n")
        (repo / "docs" / "adr" / "0003-expired.md").write_text(
            "---\nid: adr-3\ntype: adr\nstatus: accepted\nreview-by: 2026-12-28\n---\n",
            encoding="utf-8", newline="\n",
        )
        rc, msgs = check_repo(repo, today=today)
        assert rc == 1 and any("ARCH-E" in m and "0003-expired.md" in m for m in msgs), msgs

    print("check-architecture-docs self-test ok: clean and A/B/C/D/E failures passed", flush=True)
    return 0


def main(argv: list[str] | None = None) -> int:
    args = sys.argv[1:] if argv is None else argv
    if args == ["--self-test"]:
        return self_test()
    if args:
        print(f"usage: {Path(__file__).name} [--self-test]", file=sys.stderr)
        return 2
    rc, msgs = check_repo(ROOT)
    for msg in msgs:
        print(msg, flush=True)
    return rc


if __name__ == "__main__":
    sys.exit(main())

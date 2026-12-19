#!/usr/bin/env python3
"""BUILD-ON-PROPOSED: refuse active coordination plans or proof receipts claiming implementation of a proposed ADR.

Scans active (`status: accepted` or `status: active`) coordination plans (`docs/coordination/*.md`)
and active/complete proof receipts (`docs/proof/**/receipt*.md`) for frontmatter links or body
citations claiming implementation of any ADR under `docs/adr/*.md` whose frontmatter `status` is
`proposed`. Exit 1 with offending file and ADR id on violation; exit 0 when clean.
"""
from __future__ import annotations

import re
import sys
import tempfile
from pathlib import Path

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]
PLAN_ACTIVE_STATUSES = {"accepted", "active"}
RECEIPT_ACTIVE_STATUSES = {"accepted", "active", "complete", "done"}
BINDING_RELS = {"implements", "depends-on", "refines"}

LINK_RE = re.compile(r"\{\s*to:\s*([^,\s}]+)\s*,\s*rel:\s*([^,\s}]+)\s*\}")
MD_LINK_RE = re.compile(r"\[[^\]]*\]\(([^)]+)\)")
IMPL_VERB_RE = re.compile(
    r"\b(?:implement(?:s|ed|ing|ation)?|built|builds|building|delivers|delivered|landed|lands|ships|shipping)\b",
    re.IGNORECASE,
)
NEGATED_OR_PROPOSED_RE = re.compile(
    r"\b(?:proposed|not implemented|not admitted|cannot|must not|refuses?|blocks?|blocking|until ruled|pending)\b",
    re.IGNORECASE,
)


def split_frontmatter(text: str) -> tuple[str, str]:
    if not text.startswith("---"):
        return "", text
    end = text.find("\n---", 3)
    if end < 0:
        return "", text
    return text[3:end], text[end + 4:]


def fm_field(block: str, name: str) -> str | None:
    match = re.search(rf"^{re.escape(name)}:\s*(.+?)\s*$", block, re.MULTILINE)
    return match.group(1).strip().strip("\"'") if match else None


def load_proposed_adrs(root: Path) -> list[dict[str, object]]:
    adr_dir = root / "docs" / "adr"
    if not adr_dir.is_dir():
        return []
    proposed: list[dict[str, object]] = []
    for path in sorted(adr_dir.glob("*.md")):
        fm, _ = split_frontmatter(path.read_text(encoding="utf-8"))
        status = (fm_field(fm, "status") or "").lower()
        if status != "proposed":
            continue
        adr_id = fm_field(fm, "id") or path.stem
        num_match = re.match(r"^(\d{4})-", path.name)
        patterns = [
            re.compile(rf"(?<![\w-]){re.escape(adr_id)}(?![\w-])"),
            re.compile(rf"(?<![\w-]){re.escape(path.name)}(?![\w-])"),
        ]
        if num_match:
            patterns.append(re.compile(rf"\bADR-{num_match.group(1)}\b", re.IGNORECASE))
        proposed.append({
            "id": adr_id,
            "name": path.name,
            "stem": path.stem,
            "targets": {adr_id, path.stem, path.name},
            "patterns": patterns,
        })
    return proposed


def candidate_documents(root: Path) -> list[tuple[Path, str, str]]:
    docs: list[tuple[Path, str, str]] = []
    coord_dir = root / "docs" / "coordination"
    if coord_dir.is_dir():
        for path in sorted(coord_dir.glob("*.md")):
            text = path.read_text(encoding="utf-8")
            fm, body = split_frontmatter(text)
            status = (fm_field(fm, "status") or "").lower()
            if status in PLAN_ACTIVE_STATUSES:
                docs.append((path, fm, body))
    proof_dir = root / "docs" / "proof"
    if proof_dir.is_dir():
        for path in sorted(proof_dir.rglob("receipt*.md")):
            text = path.read_text(encoding="utf-8")
            fm, body = split_frontmatter(text)
            status = (fm_field(fm, "status") or "").lower()
            if status in RECEIPT_ACTIVE_STATUSES:
                docs.append((path, fm, body))
    return docs


def scan_document(path: Path, fm: str, body: str, proposed: list[dict[str, object]], root: Path) -> list[str]:
    rel_path = path.relative_to(root).as_posix()
    findings: list[str] = []
    seen_pairs: set[tuple[str, str]] = set()

    for target, rel in LINK_RE.findall(fm):
        if rel.lower() not in BINDING_RELS:
            continue
        for adr in proposed:
            if target in adr["targets"]:
                key = (rel_path, str(adr["id"]))
                if key not in seen_pairs:
                    seen_pairs.add(key)
                    findings.append(
                        f"BUILD-ON-PROPOSED {rel_path}: frontmatter link rel:{rel} targets proposed ADR {adr['id']}"
                    )

    for lineno, line in enumerate(body.splitlines(), start=1):
        if NEGATED_OR_PROPOSED_RE.search(line):
            continue
        for link_target in MD_LINK_RE.findall(line):
            clean = link_target.split("#", 1)[0].strip()
            for adr in proposed:
                if clean.endswith("/" + str(adr["name"])) or clean == str(adr["name"]):
                    key = (rel_path, str(adr["id"]))
                    if key not in seen_pairs:
                        seen_pairs.add(key)
                        findings.append(
                            f"BUILD-ON-PROPOSED {rel_path}:{lineno}: links proposed ADR {adr['id']} ({adr['name']})"
                        )
        if IMPL_VERB_RE.search(line):
            for adr in proposed:
                if any(pat.search(line) for pat in adr["patterns"]):
                    key = (rel_path, str(adr["id"]))
                    if key not in seen_pairs:
                        seen_pairs.add(key)
                        findings.append(
                            f"BUILD-ON-PROPOSED {rel_path}:{lineno}: claims implementation of proposed ADR {adr['id']}"
                        )

    return findings


def check_repo(root: Path = ROOT) -> int:
    proposed = load_proposed_adrs(root)
    docs = candidate_documents(root)
    failures: list[str] = []
    for path, fm, body in docs:
        failures.extend(scan_document(path, fm, body, proposed, root))
    for item in failures:
        print(item, file=sys.stderr)
    print(
        f"BUILD-ON-PROPOSED: scanned {len(docs)} active plan/receipt doc(s) against {len(proposed)} proposed ADR(s), {len(failures)} violation(s)",
        flush=True,
    )
    return 1 if failures else 0


def self_test() -> int:
    """Prove RED on a planted status: proposed ADR fixture and GREEN when accepted or plan is proposed."""
    def run_case(*, adr_status: str, plan_status: str, with_receipt: bool = False) -> int:
        with tempfile.TemporaryDirectory(prefix="build-on-proposed-") as tmp:
            root = Path(tmp)
            (root / "docs" / "adr").mkdir(parents=True)
            (root / "docs" / "coordination").mkdir(parents=True)
            (root / "docs" / "proof" / "demo").mkdir(parents=True)
            (root / "docs" / "adr" / "9999-demo.md").write_text(
                f"---\nid: adr-9999-demo\nstatus: {adr_status}\n---\n# Demo ADR\n",
                encoding="utf-8",
                newline="\n",
            )
            (root / "docs" / "coordination" / "demo-plan.md").write_text(
                "---\n"
                "id: coordination-demo-plan\n"
                f"status: {plan_status}\n"
                "links:\n"
                "  - { to: adr-9999-demo, rel: implements }\n"
                "---\n"
                "Implements ADR-9999 in Track 1.\n",
                encoding="utf-8",
                newline="\n",
            )
            if with_receipt:
                (root / "docs" / "proof" / "demo" / "receipt.md").write_text(
                    "---\n"
                    "id: proof-demo-receipt\n"
                    "status: active\n"
                    "---\n"
                    "Implements [ADR-9999](../../adr/9999-demo.md).\n",
                    encoding="utf-8",
                    newline="\n",
                )
            return check_repo(root)

    cases = [
        ("proposed_adr_active_plan_red", dict(adr_status="proposed", plan_status="accepted"), 1),
        ("proposed_adr_active_receipt_red", dict(adr_status="proposed", plan_status="proposed", with_receipt=True), 1),
        ("accepted_adr_active_plan_green", dict(adr_status="accepted", plan_status="accepted"), 0),
        ("proposed_adr_proposed_plan_green", dict(adr_status="proposed", plan_status="proposed"), 0),
    ]
    bad = []
    for name, kwargs, expected in cases:
        actual = run_case(**kwargs)
        if actual != expected:
            bad.append(f"{name}: expected {expected}, got {actual}")
    if bad:
        print("verify-no-proposed-adr-impl --self-test: FAILED - " + "; ".join(bad), file=sys.stderr)
        return 1
    print(f"verify-no-proposed-adr-impl --self-test: OK ({len(cases)}/{len(cases)} cases)", flush=True)
    return 0


if __name__ == "__main__":
    if sys.argv[1:] == ["--self-test"]:
        sys.exit(self_test())
    target = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT
    sys.exit(check_repo(target))

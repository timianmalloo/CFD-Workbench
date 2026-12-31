#!/usr/bin/env python
"""FR-056 process-honesty cadence gate (Ruling 368).

Reads the cadence record in docs/design/process-honesty-ci-cadence.md, the proof
file it names, and the ruling heading it cites. Compares newline-normalized
SHA-256 pins of the watched substrate files. Launches nothing: no WSL, no dotnet,
no process listing.

  python tools/check-process-honesty-cadence.py
  python tools/check-process-honesty-cadence.py --root <tree>
  python tools/check-process-honesty-cadence.py --self-test
"""

from __future__ import annotations

import hashlib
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

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "docs" / "ai-forward-pack" / "scripts"))
import coord_rulings  # noqa: E402  (the one definition of the register)

BEGIN = "process-honesty-cadence:begin"
END = "process-honesty-cadence:end"
DESIGN_REL = "docs/design/process-honesty-ci-cadence.md"
RULINGS_REL = "docs/notes/rulings.md"
HEX64 = re.compile(r"^[0-9a-f]{64}$")
COMMIT = re.compile(r"^[0-9a-f]{7,40}$")
RULING_NO = re.compile(r"^[0-9]{1,4}$")

CHECKS = (
    "CfdSubstrate_Live_OrphanScanAndTreeKillEscalation",
    "CfdSubstrate_Live_CancelDuringSimpleFoam_IndependentObserver",
)


def repo_root() -> Path:
    return Path(__file__).resolve().parents[1]


def content_sha256(path: Path) -> str:
    data = path.read_bytes()
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    text = data.decode("utf-8").replace("\r\n", "\n").replace("\r", "\n")
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def _inside(root: Path, rel: str) -> Path | None:
    if not rel or rel.startswith(("/", "\\")) or ".." in Path(rel).parts:
        return None
    if len(rel) >= 2 and rel[1] == ":":
        return None
    root_resolved = root.resolve()
    try:
        path = (root_resolved / rel).resolve()
        path.relative_to(root_resolved)
    except (OSError, ValueError):
        return None
    return path


def parse_record(text: str) -> dict | None:
    start = text.find(BEGIN)
    end = text.find(END)
    if start < 0 or end < 0 or end < start:
        return None
    record: dict = {"checks": [], "substrates": [], "authorizes": []}
    for raw in text[start + len(BEGIN):end].splitlines():
        line = raw.strip().strip("`")
        if not line or line.startswith("#"):
            continue
        if line.startswith("proof_commit:"):
            record["proof_commit"] = line.split(":", 1)[1].strip()
        elif line.startswith("proof:"):
            record["proof"] = line.split(":", 1)[1].strip()
        elif line.startswith("ruling:"):
            record["ruling"] = line.split(":", 1)[1].strip()
        elif line.startswith("check:"):
            record["checks"].append(line.split(":", 1)[1].strip())
        elif line.startswith("substrate:"):
            path, digest = _split_sha(line.split(":", 1)[1].strip())
            record["substrates"].append((path, digest))
        elif line.startswith("authorize:"):
            rest = line.split(":", 1)[1].strip()
            if " ruling:" not in rest:
                record["authorizes"].append(("", "", ""))
                continue
            body, ruling = rest.rsplit(" ruling:", 1)
            path, digest = _split_sha(body.strip())
            record["authorizes"].append((path, digest, ruling.strip()))
    return record


def _split_sha(rest: str) -> tuple[str, str]:
    if " sha256:" not in rest:
        return rest, ""
    path, digest = rest.split(" sha256:", 1)
    return path.strip(), digest.strip()


def _pass_line(proof: str, check: str) -> bool:
    for line in proof.splitlines():
        if check in line and "PASS" in line:
            return True
    return False


def evaluate(root: Path) -> list[str]:
    errors: list[str] = []
    design_path = _inside(root, DESIGN_REL)
    if design_path is None or not design_path.is_file():
        return ["CADENCE-RECORD-MISSING: " + DESIGN_REL]
    design = design_path.read_text(encoding="utf-8")
    record = parse_record(design)
    if record is None:
        return ["CADENCE-RECORD-MISSING: cadence block"]
    proof_rel = record.get("proof", "")
    commit = record.get("proof_commit", "")
    ruling = record.get("ruling", "")
    if not proof_rel.startswith("docs/proof/"):
        errors.append("CADENCE-PROOF-METADATA: proof path must stay under docs/proof/")
    if not COMMIT.fullmatch(commit):
        errors.append("CADENCE-PROOF-METADATA: proof_commit is not a hex commit id")
    if not RULING_NO.fullmatch(ruling):
        errors.append("CADENCE-RULING-MISSING: ruling number")
    if record["checks"] != list(CHECKS):
        errors.append("CADENCE-PROOF-METADATA: check list is not the two live honesty checks")
    proof_path = _inside(root, proof_rel) if proof_rel.startswith("docs/proof/") else None
    if proof_path is None or not proof_path.is_file():
        errors.append("CADENCE-PROOF-MISSING: " + proof_rel)
        proof_text = ""
    else:
        proof_text = proof_path.read_text(encoding="utf-8")
        if commit and commit not in proof_text:
            errors.append("CADENCE-PROOF-METADATA: proof file does not record " + commit)
        for check in record["checks"]:
            if not _pass_line(proof_text, check):
                errors.append("CADENCE-PROOF-METADATA: no PASS line for " + check)
    defined: set[str] = set()
    try:
        if not coord_rulings.volumes(root):
            errors.append("CADENCE-RULING-MISSING: " + RULINGS_REL)
        else:
            defined = {str(entry.number) for entry in coord_rulings.rulings(root)}
            if RULING_NO.fullmatch(ruling) and ruling not in defined:
                errors.append("CADENCE-RULING-MISSING: Ruling " + ruling + " has no heading")
    except coord_rulings.RegisterError as exc:
        errors.append("CADENCE-RULING-MISSING: " + str(exc))
    if ruling and ("Ruling " + ruling) not in design:
        errors.append("CADENCE-RULING-MISSING: design does not cite Ruling " + ruling)
    if not record["substrates"]:
        errors.append("CADENCE-PROOF-METADATA: no substrate pin")
    for rel, digest in record["substrates"]:
        if not HEX64.fullmatch(digest):
            errors.append("CADENCE-PROOF-METADATA: pin is not sha256 for " + rel)
            continue
        path = _inside(root, rel)
        if path is None or not path.is_file():
            errors.append("CADENCE-SUBSTRATE-CHANGED: missing " + rel)
            continue
        actual = content_sha256(path)
        if actual == digest:
            continue
        authorized = any(
            item_path == rel and item_digest == actual and item_ruling == ruling
            and RULING_NO.fullmatch(item_ruling or "")
            and item_ruling in defined
            for item_path, item_digest, item_ruling in record["authorizes"]
        )
        if not authorized:
            errors.append(
                "CADENCE-SUBSTRATE-CHANGED: " + rel
                + " sha256 " + actual
                + " is not the pin and has no ruling authorize line"
            )
    return errors


def _write(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8", newline="\n")


def build_fixture(root: Path, mode: str) -> None:
    """Plant a cadence tree. mode is clean, stale, ruling, or missing-proof."""
    proof_rel = "docs/proof/fixture/RECEIPT.md"
    substrate_rel = "src/Watched.cs"
    original = "class Watched { /* v1 */ }\n"
    proof = (
        "PASS " + CHECKS[0] + "\n"
        "PASS " + CHECKS[1] + "\n"
        "recorded at 8faa09b4\n"
    )
    _write(root / proof_rel, proof)
    _write(root / substrate_rel, original)
    _write(root / RULINGS_REL, "### Ruling 368 — fixture cadence\nThe fixture ruling.\n")
    digest = content_sha256(root / substrate_rel)
    authorize = ""
    if mode in ("stale", "ruling"):
        _write(root / substrate_rel, "class Watched { /* v2 */ }\n")
    if mode == "ruling":
        changed = content_sha256(root / substrate_rel)
        authorize = (
            "authorize: " + substrate_rel + " sha256:" + changed + " ruling:368\n"
        )
    if mode == "missing-proof":
        (root / proof_rel).unlink()
    block = (
        "```text\n"
        + BEGIN + "\n"
        + "proof: " + proof_rel + "\n"
        + "proof_commit: 8faa09b4\n"
        + "ruling: 368\n"
        + "check: " + CHECKS[0] + "\n"
        + "check: " + CHECKS[1] + "\n"
        + "substrate: " + substrate_rel + " sha256:" + digest + "\n"
        + authorize
        + END + "\n"
        + "```\n"
        + "This fixture cites Ruling 368.\n"
    )
    _write(root / DESIGN_REL, block)


def self_test() -> int:
    expected = {
        "clean": [],
        "stale": ["CADENCE-SUBSTRATE-CHANGED"],
        "ruling": [],
        "missing-proof": ["CADENCE-PROOF-MISSING"],
    }
    failed = False
    for mode, prefixes in expected.items():
        with tempfile.TemporaryDirectory(prefix="fr056-cadence-") as tmp:
            root = Path(tmp)
            build_fixture(root, mode)
            errors = evaluate(root)
        if prefixes:
            ok = bool(errors) and all(any(item.startswith(prefix) for item in errors) for prefix in prefixes)
        else:
            ok = errors == []
        if not ok:
            failed = True
            print("SELF-TEST-FAIL " + mode + ": " + " | ".join(errors))
        else:
            print("SELF-TEST-PASS " + mode)
    if failed:
        return 1
    print("process-honesty-cadence self-test ok")
    return 0


def main(argv: list[str] | None = None) -> int:
    args = list(sys.argv[1:] if argv is None else argv)
    if args == ["--self-test"]:
        return self_test()
    root = repo_root()
    if len(args) == 2 and args[0] == "--root":
        root = Path(args[1]).resolve()
    elif args:
        print(
            "usage: check-process-honesty-cadence.py [--self-test | --root PATH]",
            file=sys.stderr,
        )
        return 2
    errors = evaluate(root)
    if errors:
        for error in errors:
            print(error)
        return 1
    print("process-honesty-cadence: ok")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

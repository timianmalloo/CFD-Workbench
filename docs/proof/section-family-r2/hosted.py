"""FS r2: the free search repeated at the size that the plant fixed, in parts that a hosted runner can do (Ruling 447).
One part is one start of one run. From the repository root, after the probe is built:

    py -3.15 docs/proof/section-family-r2/hosted.py matrix <starts>                    # the parts, as JSON
    py -3.15 docs/proof/section-family-r2/hosted.py part <zone> <aim> <start> <shapes>
    py -3.15 docs/proof/section-family-r2/hosted.py collect <folder> <starts> <shapes>

A part works from its own folder and from the files of inputs/: the loads of this wing and the 153 seed shapes with their
numbers. It writes part-*.jsonl only when all its shapes are done; collect gives no result unless every part is there and whole.
Nothing here ranks or compares a shape.
"""
import json
import math
import shutil
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import search  # noqa: E402
import shapes as s  # noqa: E402

WORK = s.ROOT / ".tmp-cfd" / "fs-r2-hosted"
INPUTS = s.HERE / "inputs"
# The runs of searches.sh.
RUNS = [(0, "drag"), (1, "drag"), (0, "lift"), (1, "lift"), (2, "lift"), (0, "thick"), (1, "thick"), (2, "thick"), (0, "calm")]


def name(zone, aim, start):
    return f"part-z{zone}-{aim}-{start}.jsonl"


def part(zone, aim, start, total):
    work = WORK / f"z{zone}-{aim}-{start}"
    work.mkdir(parents=True, exist_ok=True)
    shutil.copy(INPUTS / "wing.json", work)
    s.OUT = work
    s.loads()
    search.TRIED = work / "tried.jsonl"
    if not search.TRIED.exists():
        shutil.copy(INPUTS / "seeds.jsonl", search.TRIED)
    # Start 0 has the label of the first search, so it draws the same random numbers.
    label = aim if start == 0 else f"{aim}-start{start}"
    origin = search.ranked(zone, aim)[start]["name"]
    while not search.run(zone, aim, total, label=label, origin=origin):
        pass
    rows = [t for t in search.TRIED.read_text().splitlines() if json.loads(t)["aim"] == label]
    (WORK / name(zone, aim, start)).write_text("".join(t + "\n" for t in rows), newline="\n")
    print("DONE", name(zone, aim, start), len(rows), "shapes, from", origin)


def collect(folder, starts, total):
    whole = math.ceil(total / search.LAMBDA) * search.LAMBDA
    lines, bad = [], []
    for zone, aim in RUNS:
        for start in range(starts):
            path = folder / name(zone, aim, start)
            rows = path.read_text().splitlines() if path.exists() else []
            if len(rows) != whole:
                bad.append(f"{path.name}: {len(rows)} of {whole} shapes")
            lines += rows
    if bad:
        print("NO RESULT:", len(bad), "parts are missing or cut:", "; ".join(bad))
        return 1
    (folder / "tried-free.jsonl").write_text("".join(t + "\n" for t in lines), newline="\n")
    print("whole:", len(RUNS) * starts, "parts,", len(lines), "shapes")
    return 0


if __name__ == "__main__":
    do, args = sys.argv[1], sys.argv[2:]
    if do == "matrix":
        print(json.dumps([dict(zone=z, aim=a, start=k) for z, a in RUNS for k in range(int(args[0]))]))
    elif do == "part":
        part(int(args[0]), args[1], int(args[2]), int(args[3]))
    elif do == "collect":
        raise SystemExit(collect(Path(args[0]), int(args[1]), int(args[2])))
    else:
        raise SystemExit("matrix, part or collect")

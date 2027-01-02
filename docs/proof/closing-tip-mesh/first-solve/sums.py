#!/usr/bin/env python3
"""The coordinate reference of the solved mesh, for processors on which its last digits differ: made from the solved file, not from the mesher.

Usage: sums.py <case folder>/constant/polyMesh/points > tests/CfdWorkbench.Core.Tests/Fixtures/closing-tip-solved-sums.tsv
It refuses a file whose SHA-256 is not the one in sha256.txt. One line holds the sums of x, y and z (m) over 16,384 nodes in their order, and then the
same sums with a weight for each node: two nodes that move against each other leave the plain sum as it was, and not the weighted one.
"""
import hashlib
import sys
from pathlib import Path

BLOCK = 16_384
GOLDEN = 0.6180339887498949    # the weight of node k of a block is the fraction of (k + 1) times this: between 0 and 1, and far apart for neighbours


def main(points):
    data = Path(points).read_bytes()
    held = next(line.split()[0] for line in (Path(__file__).parent / "sha256.txt").read_text(encoding="utf-8").splitlines()
                if line.endswith("constant/polyMesh/points"))
    if hashlib.sha256(data).hexdigest() != held:
        raise SystemExit("these are not the points of the solved mesh")
    rows = [line[1:-1].split() for line in data.decode("ascii").splitlines() if line.startswith("(") and len(line) > 1]
    out = ["# The solved closing-tip mesh: sums of x, y and z (m) over each 16,384 nodes, plain and then weighted. Made by docs/proof/closing-tip-mesh/first-solve/sums.py."]
    for start in range(0, len(rows), BLOCK):
        sums = [0.0] * 6
        for k, row in enumerate(rows[start:start + BLOCK], 1):
            weight = k * GOLDEN % 1.0
            for axis in range(3):
                sums[axis] += float(row[axis])
                sums[axis + 3] += weight * float(row[axis])
        out.append("\t".join(repr(s) for s in sums))
    sys.stdout.reconfigure(newline="\n")
    print("\n".join(out))
    print(f"{len(rows)} nodes", file=sys.stderr)


if __name__ == "__main__":
    main(sys.argv[1])

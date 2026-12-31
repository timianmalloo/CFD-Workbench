"""The two typings of the ordinates of NACA TN 1945, number by number (stdlib only). From the repo root:

    py -3.15 docs/proof/xs-r9-lift-slopes/compare.py        exit 0 when they are equal
"""

from csv import DictReader
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent


def rows(name):
    out, count = {}, {}
    with open(HERE / name, newline="", encoding="utf-8-sig") as stream:
        for r in DictReader(stream):
            number = lambda text: f"{float(text):.4f}" if text.strip() else ""  # noqa: E731
            key = r["table"].strip(), r["section"].strip(), r["side"].strip()
            count[key] = count.get(key, 0) + 1
            out[(*key, count[key])] = number(r["station"]), number(r["ordinate"])
    return out


one, two = rows("ordinates-first.csv"), rows("ordinates-second.csv")
different = [(k, one.get(k), two.get(k)) for k in sorted(set(one) | set(two)) if one.get(k) != two.get(k)]
print(f"{len(one)} rows and {len(two)} rows; {len(different)} different")
for item in different:
    print("  ", *item)
sys.exit(1 if different else 0)

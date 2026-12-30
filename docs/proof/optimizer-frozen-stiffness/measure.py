"""Reproduces the tables of README.md: py -3.15 docs/proof/optimizer-frozen-stiffness/measure.py [--reprint] [case ...]

Takes Core and Analysis of the commit BEFORE the widened gate (git archive) to .tmp-cfd/optimizer-frozen-stiffness twice:
"plain" is that product as it is; "gated" has its FR-204 gate triggered by a free leading or trailing edge too, with the gate's
own slack (floating-point rounding only). Builds Measure.cs against each, runs every case and prints one table per case.
No file of the repository is changed.

--reprint prints the tables again from the .jsonl files of the last runs, with no build.
If MEASURE_HOLD_FILE names a file, no build and no run starts while that file exists.
"""
import io
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tarfile
import time

ROOT = pathlib.Path(__file__).resolve().parents[3]
WORK = ROOT / ".tmp-cfd" / "optimizer-frozen-stiffness"
SOURCE_COMMIT = "e41bab46"
GATE = 'v.Channel == "thickness"))'
WIDENED = 'v.Channel is "thickness" or "trailing" or "leading"))'
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><ProjectReference Include="../src/CfdWorkbench.Analysis/CfdWorkbench.Analysis.csproj" /></ItemGroup>
</Project>
"""
SOFTER = 1.0 + 1e-9
FIXTURES = ["example.foil", "new-default", "foil-basic.foil", "naca-0012-seeded", "fr077-tapered.foil"]
TIERS = ["estimator", "vlm-strip"]
# case: (title, evaluation budget by tier, wall budget in seconds, leading edge)
CASES = {
    "default": ("12 evaluations, wall budget 3600 s", {"estimator": 12, "vlm-strip": 12}, 3600, "default"),
    "wall60": ("the defaults as shipped: 12 evaluations, wall budget 60 s", {"estimator": 12, "vlm-strip": 12}, 60, "default"),
    "over12": ("more evaluations: 48 Estimator, 24 VLM + strip, wall budget 3600 s", {"estimator": 48, "vlm-strip": 24}, 3600, "default"),
    "leading": ("leading edge free too, 12 evaluations, wall budget 3600 s", {"estimator": 12, "vlm-strip": 12}, 3600, "free"),
}


def hold() -> None:
    path = os.environ.get("MEASURE_HOLD_FILE")
    while path and os.path.exists(path):
        time.sleep(60)


def build(variant: str) -> None:
    base = WORK / variant
    shutil.rmtree(base, ignore_errors=True)
    archive = subprocess.run(["git", "-C", str(ROOT), "archive", SOURCE_COMMIT, "src/CfdWorkbench.Core", "src/CfdWorkbench.Analysis"],
                             check=True, capture_output=True).stdout
    with tarfile.open(fileobj=io.BytesIO(archive)) as tar:
        tar.extractall(base, filter="data")
    if variant == "gated":
        engine = base / "src" / "CfdWorkbench.Analysis" / "Optimization" / "OptimizationEngine.cs"
        text = engine.read_text(encoding="utf-8")
        if text.count(GATE) != 1:
            sys.exit(f"the gate line was not found once in {engine.name}: the plant would measure nothing")
        engine.write_text(text.replace(GATE, WIDENED), encoding="utf-8")
    program = base / "measure"
    program.mkdir()
    (program / "Measure.csproj").write_text(PROJECT, encoding="utf-8")
    shutil.copy(pathlib.Path(__file__).with_name("Measure.cs"), program / "Measure.cs")
    hold()
    subprocess.run(["dotnet", "build", str(program / "Measure.csproj"), "-c", "Release", "-v", "q", "-nologo"], check=True)


def measure(case: str, variant: str) -> None:
    _, budgets, wall, leading = CASES[case]
    out = WORK / f"{case}-{variant}.jsonl"
    out.write_text("", encoding="utf-8")
    program = WORK / variant / "measure" / "bin" / "Release" / "net10.0" / "Measure.dll"
    for fixture in FIXTURES:
        for tier in TIERS:
            hold()
            line = subprocess.run(["dotnet", str(program), str(ROOT), fixture, tier, str(budgets[tier]), str(wall), leading],
                                  check=True, capture_output=True, text=True, encoding="utf-8").stdout
            with out.open("a", encoding="utf-8") as file:
                file.write(line)
            print(f"measured {case} {variant} {fixture} {tier}", file=sys.stderr, flush=True)


def rows(case: str, variant: str) -> list[dict]:
    text = (WORK / f"{case}-{variant}.jsonl").read_text(encoding="utf-8")
    return [json.loads(line) for line in text.splitlines() if line.startswith("{")]


def change(value: float, start: float) -> float:
    return 100.0 * (value / start - 1.0)


def span(values: list[float]) -> str:
    return "none" if not values else f"+{min(values):.3g} to +{max(values):.3g} %"


def table(case: str) -> None:
    plain, gated = rows(case, "plain"), rows(case, "gated")
    print(f"\n### {CASES[case][0]}\n")
    print("| Fixture | Tier | Budget | Starting wing sizing | Candidates softer / returned | Softer by | Evaluations softer / sized |"
          " of which feasible | Those feasible ones softer by | Gated: candidates (softer) | Gated: refused as softer / run |"
          " Gated: starting wing alone | Best J, as is / gated | Evaluations, as is / gated | Ended, as is |")
    print("|" + "---|" * 15)
    totals = dict(candidates=0, soft=0, sized=0, evaluations_soft=0, feasible=0, feasible_soft=0, runs=0, alone=0, refused=0, ran=0, largest=0.0)
    for before, after in zip(plain, gated, strict=True):
        head = f"| {before['fixture']} | {before['tier']} | {before['budget']} |"
        start = before.get("startDeflection")
        sizing = before.get("startSizing") or ("sized" if start is not None else "Not recorded")
        if "refused" in before or start is None or not before["candidates"]:
            why = before.get("refused") or before.get("startSizing") or before.get("startCode")
            print(f"{head} {sizing} | Not recorded ({why}) |" + " Not recorded |" * 10)
            continue
        candidates = [change(c["deflection"], start) for c in before["candidates"]]
        soft = [change(c["deflection"], start) for c in before["candidates"] if c["deflection"] > start * SOFTER]
        sized = [e for e in before["evaluations"] if e["deflection"] is not None and e["index"] > 0]
        softer = [e for e in sized if e["deflection"] > start * SOFTER]
        feasible = [e for e in sized if e["feasible"]]
        feasible_soft = [e for e in softer if e["feasible"]]
        kept = after["candidates"]
        kept_soft = sum(c["deflection"] > start * SOFTER for c in kept)
        refused = sum(e["code"] == "OPT-STIFFNESS-DEFLECTION" for e in after["evaluations"])
        alone = len(kept) == 1 and kept[0]["index"] == 0
        best = lambda found: min(c["objective"] for c in found)
        print(f"{head} {sizing} | {len(soft)} / {len(candidates)} | {span(soft)} | {len(softer)} / {len(sized)} |"
              f" {len(feasible_soft)} / {len(feasible)} | {span([change(e['deflection'], start) for e in feasible_soft])} |"
              f" {len(kept)} ({kept_soft}) | {refused} / {len(after['evaluations'])} | {'yes' if alone else 'no'} |"
              f" {best(before['candidates']):.4f} / {best(kept):.4f} | {len(before['evaluations'])} / {len(after['evaluations'])} |"
              f" {before['termination']} |")
        totals["runs"] += 1
        totals["alone"] += alone
        totals["candidates"] += len(candidates)
        totals["soft"] += len(soft)
        totals["sized"] += len(sized)
        totals["evaluations_soft"] += len(softer)
        totals["feasible"] += len(feasible)
        totals["feasible_soft"] += len(feasible_soft)
        totals["refused"] += refused
        totals["ran"] += len(after["evaluations"])
        totals["largest"] = max([totals["largest"], *soft])
    print(f"\nTotals over {totals['runs']} runs with a figure: {totals['soft']} of {totals['candidates']} candidates softer, the largest"
          f" +{totals['largest']:.3g} %; {totals['evaluations_soft']} of {totals['sized']} sized evaluations of the ungated path are softer"
          f" ({totals['feasible_soft']} of {totals['feasible']} feasible ones); the gated runs refuse {totals['refused']} of {totals['ran']}"
          f" evaluations as softer; {totals['alone']} gated runs end with the starting wing alone.")


def main() -> None:
    cases = [a for a in sys.argv[1:] if a != "--reprint"] or list(CASES)
    if "--reprint" not in sys.argv:
        build("plain")
        build("gated")
        for case in cases:
            measure(case, "plain")
            measure(case, "gated")
    for case in cases:
        table(case)


if __name__ == "__main__":
    main()

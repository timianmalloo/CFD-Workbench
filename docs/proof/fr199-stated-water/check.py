"""Run the FR-199 subsets of already built Release harnesses. No provider or solver."""

import argparse
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[3]
SUITES = {
    "Core": "WingDesign_BriefCompiler_UsesTheBriefsOwnWater,Wave6_InfeasibleParameterGriller,Wave8_InfeasibleParameterGriller",
    "Analysis": "Water_OutsideTable,Provenance_WaterTableHash,WingGoalSeeker_Water,Studio_SolvePlan_WarmFreshWater,Studio_SolvePlan_IsTheWingRunsCase,Studio_SolvePlan_SpeedOverViscosity,MultiModelRigorCouncil_RealCompute",
    "Desktop": "StudioWing_Water_HumanPrompt_,StudioWing_Water_Fresh_,StudioWing_Water_OneValueStated_,StudioWing_Water_NothingStated_,StudioWing_Water_SetupFresh,StudioWing_Water_SetupWarm",
    "Cli": "WingCouncilCli_Water_",
}

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--notes-only", action="store_true", help="Check just the two handoff notes without launching a harness.")
options = parser.parse_args()
failed = []
console = (ROOT / "src/CfdWorkbench.Cli/StudioSolveConsole.cs").read_text(encoding="utf-8")
fallback = console.partition("var project = OperatingPoints.ProjectWater")[2].partition("depthUnknownWhenUnstated: true")[0]
readme = Path(__file__).with_name("README.md").read_text(encoding="utf-8")
handoff = readme.partition("## Protected handoffs")[2].partition("**Studio owner**")[0]
for name, present in {
    "Console default assumption": "assume:" in fallback and "15 C" in fallback and "depth unknown" in fallback,
    "Verdict temperature clamp": "clamp" in handoff and "263" in handoff and "265" in handoff,
}.items():
    print("PASS" if present else "FAIL", name, flush=True)
    if not present:
        failed.append(name)

for suite, selectors in (() if options.notes_only else SUITES.items()):
    name = f"CfdWorkbench.{suite}.Tests"
    exe = ROOT / "tests" / name / "bin" / "Release" / "net10.0" / f"{name}.exe"
    if not exe.is_file():
        print(f"NOT RUN {name} needs a Release build")
        failed.append(suite)
        continue
    args = [exe, "--harness"]
    if suite == "Desktop":
        args.append("--studio-desktop")
    print(f"{suite} CFD_TEST_ONLY={selectors}", flush=True)
    result = subprocess.run(args, cwd=ROOT, env={**os.environ, "CFD_TEST_ONLY": selectors}, stdout=subprocess.PIPE)
    print(result.stdout.decode("utf-8", errors="replace"), end="", flush=True)
    if suite == "Cli":
        for check in ("Tip", "SizingDensity", "Vapour", "Fahrenheit", "Kelvin", "Brackish", "Contradiction",
                      "MixedUnits", "Legacy", "LegacyPrompt", "StoredWords", "FreshTake", "CaseSources",
                      "OptimizeSources", "Sweep", "Analyse", "Notebook", "NotebookDefault"):
            expected = "PASS WingCouncilCli_Water_" + check
            if expected.encode() not in result.stdout.splitlines():
                failed.append(expected)
    if result.returncode:
        failed.append(suite)

if failed:
    raise SystemExit("Incomplete or failed: " + ", ".join(failed))

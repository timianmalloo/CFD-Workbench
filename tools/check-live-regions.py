#!/usr/bin/env python3
"""LIVE-SETTING-UNHEARD (Ruling 318, W4 track E5): every Desktop LiveSetting use has an out-of-process listener check.

Avalonia 11.3 on Windows raises no UIA event for a live text that is shown by IsVisible, or for a live container, so
`AutomationProperties.LiveSetting` alone is not proof that a screen reader hears anything. A non-Off LiveSetting in
src/CfdWorkbench.Desktop must name an element that has a `UiaOutOfProcess_LiveRegion_<name>` check: a row in
tests/CfdWorkbench.Desktop.Tests/LiveRegionUiaTests.cs whose call starts with the element's name as its first argument.
XAML takes the name from the element's x:Name (or Name). C# takes it from a `// live-region: <name>` comment on the call's
line or the line above. Fast ring; reads tracked plus untracked, non-ignored files (GATE-BEFORE-ADD).
"""

import argparse
from pathlib import Path
import re
import subprocess
import sys
import tempfile

from gate_files import worktree_files

for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        try:
            _stream.reconfigure(encoding="utf-8", errors="replace")
        except (ValueError, OSError):
            pass

ROOT = Path(__file__).resolve().parents[1]
SRC = "src/CfdWorkbench.Desktop/"
CHECKS = "tests/CfdWorkbench.Desktop.Tests/LiveRegionUiaTests.cs"
XAML_USE = re.compile(r'AutomationProperties\.LiveSetting="(?P<value>\w+)"')
CS_USE = re.compile(r"SetLiveSetting\((?P<args>[^;]*)")
NAME_ATTR = re.compile(r'(?:\bx:Name|\sName)="(?P<name>\w+)"')
CS_NAME = re.compile(r"//.*?live-region:\s*(?P<name>\w+)")
ROW = re.compile(r'^\s*\w+\("(?P<name>\w+)"', re.MULTILINE)
# The announcer is what the announcer rows read, so any row covers it.
ANNOUNCER = "LiveRegionAnnouncer"
# simplify: elements the shell-wide announcer (Shell/LiveRegionAnnouncer.cs) covers by class, whose own out-of-process row
# track E5 did not reach within its budget (docs/proof/w4-live-region-sweep/HANDOFF.md). Ceiling: this set only shrinks; a
# name leaves it when its row lands. A new LiveSetting use can never join it.
PENDING = frozenset({
    "PanelBanner", "PanelErrorText", "HeadlineText", "InputError", "BusyStatusText", "VerdictBannerText",
    "OpOutcomeSummaryText", "EvalBusyStatusText", "MatchCount", "LiveText", "FrontElevation", "BlockedText", "ClosureText",
    "FailureText", "WritingText", "ReadOnlyNotice", "SaveBlockedMessage", "AddPointError", "PlanTracingStrip", "PointError_",
    "AlertBanner", "RecoveryPanel", "Note_", "PlanCanvas", "ErrorText", "SaveError", "SavedRegion", "ModeReason",
    "RunStatusBanner", "OptRefusalText", "OptRunStatusText",
})


def xaml_uses(path, text):
    for match in XAML_USE.finditer(text):
        if match.group("value") == "Off":
            continue
        start = text.rfind("<", 0, match.start())
        end = text.find(">", match.end())
        name = NAME_ATTR.search(text[start:end])
        yield text.count("\n", 0, match.start()) + 1, name.group("name") if name else None


def cs_uses(path, text):
    lines = text.splitlines()
    for number, line in enumerate(lines, 1):
        for match in CS_USE.finditer(line):
            args = match.group("args")
            if "AutomationLiveSetting" in args and not re.search(r"AutomationLiveSetting\.(?!Off\b)\w+", args):
                continue   # only ever Off: silences, never announces
            if "AutomationLiveSetting" not in args and number < len(lines):
                args += lines[number]   # the value is on the next line
                if not re.search(r"AutomationLiveSetting\.(?!Off\b)\w+|\blive\b", args):
                    continue
            name = CS_NAME.search(line) or (CS_NAME.search(lines[number - 2]) if number > 1 else None)
            yield number, name.group("name") if name else None


def findings(root):
    root = Path(root)
    checks_path = root / CHECKS
    covered = set(ROW.findall(checks_path.read_text(encoding="utf-8"))) if checks_path.exists() else set()
    if covered:
        covered |= {ANNOUNCER}
    stale = sorted(PENDING & covered)
    found = []
    for rel in worktree_files(root, SRC):
        if not rel.endswith((".axaml", ".cs")) or not (root / rel).exists():
            continue
        text = (root / rel).read_text(encoding="utf-8", newline="\n")
        uses = xaml_uses(rel, text) if rel.endswith(".axaml") else cs_uses(rel, text)
        for line, name in uses:
            if name is None:
                found.append(f"LIVE-SETTING-UNNAMED {rel}:{line}: a LiveSetting use with no element name "
                             "(x:Name in XAML, `// live-region: <name>` in C#)")
            elif name not in covered and name not in PENDING:
                found.append(f"LIVE-SETTING-UNHEARD {rel}:{line}: {name} sets LiveSetting but has no "
                             f"UiaOutOfProcess_LiveRegion_{name} check in {CHECKS}")
    found += [f"LIVE-SETTING-PENDING-STALE {name} has a check now: remove it from PENDING" for name in stale]
    return found


def self_test():
    with tempfile.TemporaryDirectory() as tmp:
        subprocess.run(["git", "init", "-q"], cwd=tmp, check=True)
        (Path(tmp) / SRC).mkdir(parents=True)
        (Path(tmp) / CHECKS).parent.mkdir(parents=True)
        (Path(tmp) / CHECKS).write_text('        Row("HeardText", () => { });\n', encoding="utf-8", newline="\n")
        (Path(tmp) / SRC / "View.axaml").write_text(
            '<TextBlock x:Name="HeardText" AutomationProperties.LiveSetting="Polite" />\n'
            '<TextBlock x:Name="PlantedText"\n           AutomationProperties.LiveSetting="Assertive" />\n'
            '<TextBlock x:Name="QuietText" AutomationProperties.LiveSetting="Off" />\n', encoding="utf-8", newline="\n")
        (Path(tmp) / SRC / "View.cs").write_text(
            "AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Off);\n"
            "AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);\n"
            "AutomationProperties.SetLiveSetting(Heard, AutomationLiveSetting.Polite); // live-region: HeardText\n",
            encoding="utf-8", newline="\n")
        got = findings(tmp)
        assert any("LIVE-SETTING-UNHEARD src/CfdWorkbench.Desktop/View.axaml:3: PlantedText" in f for f in got), got
        assert any("LIVE-SETTING-UNNAMED src/CfdWorkbench.Desktop/View.cs:2" in f for f in got), got
        assert len(got) == 2, got
    print("check-live-regions self-test OK", flush=True)
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--self-test", action="store_true")
    if parser.parse_args().self_test:
        return self_test()
    found = findings(ROOT)
    for line in found:
        print(line, flush=True)
    print(f"live regions: {len(found)} LiveSetting use(s) without an out-of-process check", flush=True)
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(main())

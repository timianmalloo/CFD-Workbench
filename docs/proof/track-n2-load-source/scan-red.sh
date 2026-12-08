#!/usr/bin/env bash
# Track N2 item 4 red: plant one site of each new kind (a MenuItem click, a Command.Execute, a proxy condition wait) in a
# scratch .cs file beside the Desktop tests, run the settle scan check, quote its FAIL, delete the file. The scan reads
# the test sources at run time, so the planted file is never compiled. Run from the repo root after a Release build:
#
#   bash docs/proof/track-n2-load-source/scan-red.sh <out-dir>
set -uo pipefail
out="${1:?usage: scan-red.sh <out-dir>}"; mkdir -p "$out"
exe=tests/CfdWorkbench.Desktop.Tests/bin/Release/net10.0/CfdWorkbench.Desktop.Tests.exe
[ -f "$exe" ] || exe="${exe%.exe}"
plant=tests/CfdWorkbench.Desktop.Tests/ZzScratchPlant.cs
scan() { CFD_TEST_ONLY=SettleWait_SourceScan "$exe" --harness --controller-shell > "$out/$1.log" 2>&1; echo "$1: exit $?"; grep -e '^PASS ' -e '^FAIL ' "$out/$1.log"; }
scan clean
printf '%s\n' \
  '// scratch plant (track N2 scan red); deleted by scan-red.sh' \
  'static class ZzScratchPlant {' \
  '  static void Sites() {' \
  '    DesktopChecks.Check("menu", () => {' \
  '      item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));' \
  '      Require(false, "menu");' \
  '    });' \
  '    DesktopChecks.Check("command", () => {' \
  '      saveItem.Command!.Execute(null);' \
  '      Require(false, "command");' \
  '    });' \
  '    DesktopChecks.Check("proxy", () => {' \
  '      button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));' \
  '      WaitFor(() => dialog.IsVisible);' \
  '      Require(false, "proxy");' \
  '    });' \
  '  }' \
  '}' > "$plant"
scan planted
rm -f "$plant"
scan reverted

---
id: proof-w0-windows-only
title: "W0 track A: Windows x64 and ARM64 only, FR-008 publish, FR-019 wheel rule"
type: proof-pack
summary: "The macOS scan and its allowlist, the win-x64 and win-arm64 publish smoke, and the FR-019 trackpad-versus-wheel rule with its residual risk."
status: active
owner: "@track-a-windows-only"
phase: implementation
tags: [windows, arm64, fr-008, fr-019]
links:
  - { to: rulings, rel: depends-on }
---

# W0 track A: Windows only (Ruling 310 D1, FR-008, FR-019)

Proof note for `chore/w0-windows-only`. The reproducing script is `python tools/check-windows-only.py --all`.

- **Scan:** `tools/check-windows-only.py` over `src tests tools .github/workflows`; allowlist `tools/windows-only-allowlist.txt`, a reason on every line. Tokens: `IsMacOS|OSPlatform.OSX|osx-|macos|darwin|OnPlatform.*macOS` (case-insensitive), `\bMac\b`, `\bCmd\b` (case-sensitive) and the command-key glyph.
- **Publish:** `dotnet publish src/CfdWorkbench.Desktop -c Release -r win-arm64 --self-contained` and `-r win-x64` both succeed. With `CFDW_STARTUP_SMOKE=1` each exe exits 0 after `window-opened`.
- **FR-019 rule (Ruling 312, provisional):** Ctrl held zooms (pinch); a horizontal delta pans; a whole vertical delta zooms (wheel notch); a fractional vertical delta pans (two-finger scroll). Checks: `Trackpad_PlanCanvas_*`, `Trackpad_ElevationView_*`, `Trackpad_SectionCanvas_*`.
- **Residual risk:** a free-spinning high-resolution mouse wheel reports fractional steps, so it pans and needs Ctrl to zoom. No manual precision-touchpad record has been taken yet.
- **Finding for track B / the owner:** `WorkbenchController.cs:4048` shows the command-key glyph ("⌘Z undoes it") to a Windows user where Ctrl+Z is meant.

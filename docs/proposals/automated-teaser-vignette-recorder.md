---
id: proposal-automated-teaser-vignette-recorder
title: "Proposal: Automated Sub-1-Minute Narrated Teaser Video & Vignette Capture Pipeline"
type: doc
status: proposed
owner: "@neon-wave5-ux-vignettes-20261225"
phase: "proposal — /create-proposal (exploratory, not an accepted specification)"
tags: [proposal, video, vignettes, avalonia, skia, narration, studio, cad, hydrofoil, showcase]
links:
  - { to: spec-cli-centric-cfd-studio, rel: relates-to }
  - { to: spec-cfd-workbench-v1, rel: relates-to }
  - { to: design-language, rel: depends-on }
  - { to: ui-review-seamless-workflow-explain, rel: relates-to }
  - { to: mockup-seamless-workflow-explain, rel: relates-to }
review-by: "2027-06-25"
summary: >-
  Exploratory proposal (not an accepted specification) for a deterministic, non-intrusive
  in-process Avalonia RenderTargetBitmap + Skia HUD + beat-synced TTS + Windows Media Foundation
  IMFSinkWriter H.264/AAC MP4 vignette director that automatically drives CFD-Workbench through
  a 5-vignette Maui wave-foil design arc (Prompt -> Multi-Model Council -> Prompt Edits ->
  CAD Section Sculpting -> 3-Way Revision-vs-Goal Comparison) and records sub-1-minute
  1920x1080@30fps narrated teaser videos without touching the user's mouse or window focus.
---

# Proposal: Automated Sub-1-Minute Narrated Teaser Video & Vignette Capture Pipeline

> **Exploratory Proposal — Not an Accepted Specification.**
> This document explores approaches and trade-offs for automated narrated teaser-video generation before formal `/specify` promotion. It separates **Verified** codebase and Windows workstation facts (with `file:line` citations) from **Proposed** vignette choreography and **Inferred** duration/size figures.

## 1. Problem, Opportunity & Audience

### 1.1 The Problem
Demonstrating `CFD-Workbench`'s end-to-end value — going from a rich natural-language hydrofoil riding brief to a Multi-Model Rigor Council seed, refining planform & dihedral conversationally, jumping into 4-view precision CAD & 2D B-spline section sculpting, re-running hydrodynamic & structural physics, and comparing every revision against the original prompt's goals — is tedious and fragile to record manually:
- Manual screen recording suffers from cursor hesitation, window-sizing mismatches, solver wait dead-air, voiceover timing drift, and repeat retakes whenever UI polish lands.
- Naive OS screen capture (`SendInput` + `gdigrab`) hijacks the developer's physical mouse and foreground window focus, preventing background capture while the user works.

### 1.2 The Opportunity
Because **100% of `CFD-Workbench`'s 3D and 2D rendering uses Avalonia `DrawingContext` and SkiaSharp (`ISkiaSharpApiLeaseFeature`)** with zero external OpenGL/Direct3D swapchain, an automated **Vignette Director** can render crisp, deterministic `1920×1080 @ 30fps` frames completely **off-screen in memory**, synchronize every UI transition and synthetic cursor motion to beat-timed narration audio, and mux broadcast-ready sub-60-second `.mp4` clips (+ `.srt` captions) automatically on Windows x64 and Windows ARM64.

### 1.3 Target Audience
1. **Hydrofoil Designers, Shapers & Naval Architects** evaluating whether `CFD-Workbench` bridges AI exploration, NURBS/B-spline CAD control, and grounded hydrodynamics.
2. **Product / Engineering Maintainers** regenerating up-to-date release teaser reels automatically from a benchmark prompt after UI or solver upgrades.

---

## 2. Verified Codebase & Workstation Evidence (Zero Guesses)

| Fact | Status | Codebase / Host Evidence |
|---|---|---|
| Studio 3D viewport (`StudioFlowViewportControl`) renders meshes, Crameri `vik`/`batlow` scalar fields, animated streamlines, tip-vortex ribbons, `2g` beam deflection ghosts, and slice pills via `SKCanvas` | **Verified** | `src/CfdWorkbench.Desktop/Studio/StudioFlowViewportControl.cs:618-655, 2150-2473`; proven headlessly via `RenderTargetBitmap` in `tests/CfdWorkbench.Desktop.Tests/StudioViewportTests.cs:57-66` |
| Manual CAD 3D (`SurfaceRenderer`, `View3d`), `PlanCanvas` (with rail curvature combs & `ScreenPoint`), `ElevationView` (front dihedral & side twist), and `SectionEditorView` (`SectionCanvas` curvature comb & `ModelToScreen`) render via pure `DrawingContext` / Skia | **Verified** | `src/CfdWorkbench.Desktop/SurfaceRenderer.cs:105-201`, `View3d.cs:358`, `PlanCanvas.cs:301,514`, `ElevationView.cs:523`, `SectionCanvas.cs:330,391` |
| Unshown `Window` (`new Size(1536, 864)` @ `120 DPI` -> `1920×1080` px) satisfies `TopLevel.GetTopLevel(this) != null` so `ModelArea` computes 3D `SurfaceView` without stealing OS focus or flashing the taskbar | **Verified** | `src/CfdWorkbench.Desktop/ModelArea.axaml.cs:697`; `tests/CfdWorkbench.Desktop.Tests/StudioDesktopTests.cs:1036-1072` |
| Native Windows 11 Media Foundation `mfreadwrite.dll` (`IMFSinkWriter` H.264 video + AAC audio `.mp4` muxer) is present in `System32` on both Windows x64 and ARM64 | **Verified** | OS probe confirmed `mfreadwrite.dll` present; `ffmpeg.exe` is **not** pre-installed on `PATH` or WSL2 |
| Built-in Windows TTS (`System.Speech.Synthesis` / WinRT `Windows.Media.SpeechSynthesis`) with `en-US` voices (`David`, `Zira`, `Mark`) synthesizes deterministic PCM `.wav` audio offline | **Verified** | OS voice enumeration probe (`exit 0`, zero network required) |

### Explicit Assumptions
- `assume:` `IMFSinkWriter` software/hardware `MFVideoFormat_H264` initializes cleanly inside a console/harness process on Windows 11 ARM64 (`MFStartup` + `MFCreateSinkWriterFromURL`). *Confirmation:* direct prototype smoke execution generating real `.mp4` files and verifying non-zero H.264/AAC stream headers. *Fallback if false:* emit numbered `1920×1080` PNG sequence + `.wav` + self-contained HTML5 synchronized player / optional `ffmpeg` pipe.

---

## 3. Alternative Approaches Compared

### Option A (Recommended): In-Process Off-Screen Avalonia `RenderTargetBitmap` Choreographer + Skia HUD Overlay + Audio-First Beat Clock + Native Media Foundation `IMFSinkWriter` MP4 Muxer
1. **Audio-First Beat Clock:** Each vignette consists of 4–5 declarative **Beats** (`NarrationText`, `UiAction`, `CameraOrCursorMotion`, `Caption`). Before rendering video frames, the synthesizer emits each beat's `48 kHz 16-bit PCM .wav`. Beat `i`'s exact measured audio duration `D_i` defines its exact frame count `F_i = ceil((D_i + 0.35s) * 30)`, plus sample-accurate `.srt` subtitles.
2. **Virtual-Time Frame Loop (`30 fps`, Zero Dead Solver Waits):** Boots `MainWindow` off-screen at `1536×864` DIPs (`1.25×` scale = `1920×1080` crisp vector pixels). When an action triggers VLM/panel/goal-seek compute, virtual frame time pauses while `Dispatcher.UIThread` drains the task, then resumes smooth 30 fps camera orbit, slice-plane sweep, or B-spline control-point drag with cubic-bezier cursor easing.
3. **Skia Broadcast Compositor:** Composites a high-contrast vector cursor, click ripple ring, subtle spotlight callout frame around active cards/scorecards, and clean burned-in lower-third narrative captions (`DESIGN.md` tokens).
4. **Native Zero-Dep MP4 Encoding:** Feeds `BGRA32` frames and PCM audio directly into Windows Media Foundation `IMFSinkWriter` (`H.264` `1920×1080 @ 30fps`, `8–10 Mbps` + `AAC` `192 kbps`), with an optional `--ffmpeg <path>` override when external `ffmpeg` encoding is preferred.

### Option B: Live OS Window Screen Recorder (`Windows.Graphics.Capture` / `ffmpeg gdigrab`) Driven by Out-of-Process UIA + Win32 `SendInput`
- Launches a visible `CfdWorkbench.Desktop.exe` window on the desktop, drives mouse/keyboard via `SendInput`, and records the screen buffer in real wall-clock time.
- **Rejected as primary path:** Hijacks the user's physical mouse and keyboard focus; breaks if the user moves the mouse or another window pops up; inherits monitor DPI/resolution quirks; records wall-clock solver pauses causing voiceover drift; and requires external `ffmpeg.exe` or triggers Windows' yellow capture border.

### Option C: Recorded Event-Trace HTML5 Vector Replay Only (No `.mp4` Video File)
- Exports SVG/JSON snapshots into a browser slideshow player with Web Speech API audio.
- **Rejected as primary path:** Cannot be uploaded directly to YouTube, LinkedIn, X, or slide decks as standard `.mp4` video files, and does not capture the genuine Skia 3D hydrofoil shader/streamline pixels.

| Criterion | Option A (Off-Screen `RenderTargetBitmap` + `IMFSinkWriter`) | Option B (Live `HWND` + `SendInput` + `gdigrab`) | Option C (HTML Replay Only) |
|---|---|---|---|
| Runs silently while user works | **Yes (0 focus/mouse touches)** | No (hijacks mouse & focus) | Yes |
| Exact `1920×1080 @ 30fps` across any laptop/DPI | **Yes (120 DPI vector render)** | No (monitor-dependent) | N/A |
| Pixel-authentic 3D Skia wing & streamlines | **Yes (100% real app visual tree)** | Yes | No |
| Zero external binary dependency on Windows 11 | **Yes (`mfreadwrite.dll` + SAPI/WinRT)** | No (`ffmpeg` missing on host) | Yes |
| Beat-exact audio/action sync under <60s cap | **Yes (virtual frame clock)** | No (wall-clock jitter) | Partial |

---

## 4. The 5 Sub-1-Minute Narrated Vignettes (Maui Wave-Riding Foil Arc)

All 5 clips share one continuous engineering story seeded from the **Maui Wave-Riding Benchmark Prompt** (`90 kg advanced rider · 85 L board · 22 °C Maui sea water · <8 kg kit · 12–25 kn wind · 8–25 kn foiling speed · span < 950 mm · AR 8.5–11 · area 600–800 cm² · aft pressure-recovery section + max carbon stiffness · <25% tip/root taper · sheared elliptical LE rake + straighter inflected TE · rounded LE/TE tips · "W" moustache dihedral against breach ventilation`):

| Clip | Target Duration | Title & Narrative Arc | Key Visual Moments Captured |
|---|---:|---|---|
| **Vignette 1** | **~46 s** *(Inferred)* | **From Wave-Riding Prompt to Multi-Model Council Seed (`r1`)** | Typewriter prompt entry in CFD Studio -> `@stated` brief extraction -> 4-stage Council convergence & compute-barrier receipts -> `r1` 3D wing orbit (`Iso` -> `Top`) -> `/explain section` + `?` popover showing clean-room aft pressure-recovery CST stack and spar thickness. |
| **Vignette 2** | **~45 s** *(Inferred)* | **Prompt-Driven Geometry Refinement & Instant Physics (`r2`)** | `Front` camera reveals `r1` arch -> prompt applies `"W" moustache dihedral, 22% tip taper (<25% root), straighter TE inflection, and 10 mm rounded 3D tip caps` -> live `r1 -> r2` delta card & 3D morph -> instant VLM + `2g` carbon-spar deflection ghost re-solve. |
| **Vignette 3** | **~46 s** *(Inferred)* | **Seamless Jump to 4-View CAD & 2D Section Sculpting (`r3`)** | 1-click `Fine-tune in CAD (Ctrl+\)` (`<50 ms` swap) -> 4-view `Plan | 3D | Side | Front` with rail `Curvature Comb (C)` -> `Edit 2D Section` at `η = 0.35` -> live drag on upper aft pressure-recovery B-spline control point with comb teeth updating at 30 fps -> return to Studio on `r3`. |
| **Vignette 4** | **~45 s** *(Inferred)* | **Multi-Fidelity Physics & Ubiquitous Explain Deep-Dive** | Dragging 3D `⇄ Slice η` plane from root (`0.00`) to outer panel (`0.82`) with live `Cp` loop -> `Surface Cp` (`vik`), `Wall Shear` (`batlow`), 3D streamlines & helical tip-vortex ribbons -> clicking `?` Explain popovers on `-Cp_min vs σ` (`22 °C` Maui seawater) and `(t/c)³` spar stiffness. |
| **Vignette 5** | **~50 s** *(Inferred)* | **Multi-Version Goal Scorecard: `r1` vs `r2` vs `r3` vs Prompt Targets** | Side-by-side **3-Way Revision-vs-Prompt-Goal Scorecard** comparing `r1 (Council Seed)`, `r2 (Prompt Moustache & Taper)`, and `r3 (CAD Section Tuned)` across all stated targets (`Span < 950 mm`, `AR 8.5–11`, `Area 600–800 cm²`, `Taper < 25%`, `Cruise L/D`, `1g Stiffness`, `Cavitation V_crit >= 25 kn`) -> closing 3D hero orbit. |

---

## 5. Open Questions for Future `/specify` Promotion

1. **Voiceover Backend Tiering:** Should packaged product builds support optional cloud neural TTS voices (e.g., BYOK OpenAI/Gemini audio or Microsoft Edge neural voices when online) alongside the zero-dependency offline Windows SAPI/WinRT voice synthesizer? *(Default in prototype: offline Windows speech synthesis with pluggable `--audio-dir` override.)*
2. **Custom User Storyboard Scripts:** Should foil designers be able to export a `.vignette.json` reel of their own revision history (`r1..rN`) directly from Studio's `/export reel` command, or keep `--record-vignettes` developer/showcase-scoped first?
3. **3D OpenFOAM RANS Overlay in Vignette 4:** Should Vignette 4 support binding a pre-solved OpenFOAM v2512 case bundle when available so 3D RANS `y+`, `tau_w`, and Q-criterion vortex cores can be showcased alongside fast Tier-2 VLM/panel screening?

**Handoff:** Run `/specify` when ready to promote user-authorable reel export into product requirements; meanwhile, prototype Option A in `CfdWorkbench.Desktop.Tests` (`--record-vignettes`) so all 5 narrated `.mp4` vignettes can be generated non-intrusively on demand.

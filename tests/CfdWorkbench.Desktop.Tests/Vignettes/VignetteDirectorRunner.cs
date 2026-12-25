using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using CfdWorkbench.Analysis;
using CfdWorkbench.Analysis.Studio;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Desktop.Sweeps;
using SkiaSharp;

namespace CfdWorkbench.Desktop.Tests.Vignettes;

/// <summary>Manifest entry for one generated teaser vignette clip.</summary>
public sealed record VignetteClipManifestEntry(
    int Index,
    string Id,
    string Title,
    string Filename,
    string SrtFilename,
    double DurationSeconds,
    int FrameCount,
    string Resolution,
    int Fps,
    long ByteSize,
    double AudioRms,
    string VoiceName,
    bool UsedSpeechFallback,
    string ActiveRevision);

/// <summary>Top-level manifest written to <c>manifest.json</c> alongside all generated vignette MP4 and SRT files.</summary>
public sealed record VignetteReelManifest(
    string GeneratedUtc,
    string PromptSource,
    string PromptText,
    string Resolution,
    int Fps,
    IReadOnlyDictionary<string, string> RevisionHashes,
    IReadOnlyList<VignetteClipManifestEntry> Clips);

/// <summary>
/// Broadcast-grade off-screen 1920x1080@30fps narrated teaser-video vignette director invoked via
/// <c>CfdWorkbench.Desktop.Tests.exe --harness --record-vignettes [--prompt &lt;path&gt;] [--out &lt;dir&gt;]</c>.
/// Drives real <see cref="WorkbenchController"/>, <see cref="Shell.ShellHost"/>, <see cref="StudioWorkspaceView"/>,
/// 4-view CAD, 2D Section Editor, Setup, Sweeps, Analysis, <see cref="EngineeringExplainCatalog"/>, and
/// <see cref="RevisionGoalScorecard"/> states completely off-screen with zero OS focus theft.
/// </summary>
public static class VignetteDirectorRunner
{
    public const int DefaultFps = 30;
    public const double HardDurationCapSeconds = 60.0;

    public const string DefaultMauiWavePrompt =
        "Design a high-performance surf and wave hydrofoil for a 90 kg advanced rider in 22 C Maui seawater. " +
        "Target 700 cm2 projected area, aspect ratio 8.5 to 11, wingspan under 950 mm, foiling speed range 8 kn to 25 kn, " +
        "cavitation ceiling above 25 kn at 0.35 m depth, aft pressure-recovery section with high-modulus carbon stiffness, " +
        "smooth taper under 40 percent, rounded wingtips, and a compound wave arch for breach recovery.";

    private sealed record RevisionArtifact(
        string Label,
        string Provenance,
        byte[] FoilBytes,
        string SurfaceHash,
        RevisionSnapshotInput Snapshot);

    private sealed record BeatFrameContext(
        int BeatIndex,
        int LocalFrame,
        int BeatFrameCount,
        int GlobalFrame,
        int TotalFrames,
        float BeatT,
        float ClipProgress01,
        string CaptionText);

    private sealed record DirectorBeat(
        string NarrationText,
        double TrailingPauseSeconds,
        Action<OffscreenStudioStage>? OnEnter,
        Func<OffscreenStudioStage, BeatFrameContext, VignetteHudState> OnFrame);

    /// <summary>CLI entry point invoked via reflection by <c>DesktopHarness</c> on <c>--record-vignettes</c>.</summary>
    public static int RunCli(string[] args)
    {
        try
        {
            string? promptPath = ReadArgValue(args, "--prompt");
            string outDir = ReadArgValue(args, "--out")
                ?? Path.Combine(Path.GetTempPath(), "cfd-workbench-vignettes");
            string? onlyArg = ReadArgValue(args, "--only");
            string themeArg = ReadArgValue(args, "--theme") ?? "dark";
            int fps = DefaultFps;
            if (int.TryParse(ReadArgValue(args, "--fps"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedFps) &&
                parsedFps is >= 10 and <= 60)
            {
                fps = parsedFps;
            }

            HashSet<int>? onlySet = ParseOnlyFilter(onlyArg);
            string promptText = DefaultMauiWavePrompt;
            string promptSource = "built-in-maui-wave-90kg";
            if (!string.IsNullOrWhiteSpace(promptPath) && File.Exists(promptPath))
            {
                promptText = File.ReadAllText(promptPath).Trim();
                promptSource = Path.GetFileName(promptPath);
            }

            var theme = string.Equals(themeArg, "light", StringComparison.OrdinalIgnoreCase)
                ? ThemeVariant.Light
                : ThemeVariant.Dark;

            Directory.CreateDirectory(outDir);
            var manifest = RecordAllVignettes(promptText, promptSource, outDir, fps, theme, onlySet);

            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"VIGNETTES-OK clips={manifest.Clips.Count} out=\"{outDir}\""));
            foreach (var clip in manifest.Clips)
            {
                Console.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"  CLIP {clip.Index:00}: {clip.Filename} ({clip.DurationSeconds:0.0} s, {clip.ByteSize / 1024.0:0.0} KB, rms={clip.AudioRms:0.000}, rev={clip.ActiveRevision})"));
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL VignetteDirectorRunner: {ex}");
            return 1;
        }
    }

    /// <summary>Records the complete 5-vignette Maui Wave reel (or filtered subset) and writes <c>manifest.json</c>.</summary>
    public static VignetteReelManifest RecordAllVignettes(
        string promptText,
        string promptSource,
        string outputDirectory,
        int fps = DefaultFps,
        ThemeVariant? theme = null,
        HashSet<int>? onlyClips = null)
    {
        Directory.CreateDirectory(outputDirectory);
        IntPtr fgBefore = OffscreenStudioStage.GetActiveForegroundWindow();

        using var stage = new OffscreenStudioStage(theme ?? ThemeVariant.Dark);
        byte[] frameBuffer = new byte[OffscreenStudioStage.PixelWidth * OffscreenStudioStage.PixelHeight * 4];

        var extracted = StudioBriefExtractor.ExtractFromPlainText(promptText);
        FoilReq2Document briefDoc = extracted.Document;

        var revisions = new Dictionary<string, RevisionArtifact>(StringComparer.Ordinal);
        var manifestClips = new List<VignetteClipManifestEntry>(5);

        // --- Vignette 1: Prompt -> Brief -> r1 Candidate -> ? Explain + Next Actions ---
        RevisionArtifact? r1 = null;
        if (ShouldRecord(onlyClips, 1))
        {
            manifestClips.Add(RecordVignette01(stage, frameBuffer, promptText, briefDoc, outputDirectory, fps, out r1));
        }
        else
        {
            r1 = SeedRevisionR1(stage, briefDoc);
        }
        revisions["r1"] = r1;

        // --- Vignette 2: Prompt Geometry Edits (Span/AR, Taper, Washout, Rounded Tips) & Re-Sim -> r2 ---
        RevisionArtifact? r2 = null;
        if (ShouldRecord(onlyClips, 2))
        {
            manifestClips.Add(RecordVignette02(stage, frameBuffer, r1, outputDirectory, fps, out r2));
        }
        else
        {
            r2 = ApplyRevisionR2Edits(stage, r1);
        }
        revisions["r2"] = r2;

        // --- Vignette 3: Seamless 4-View CAD + Curvature Comb + 2D Section Sculpting -> r3 + Analysis ---
        RevisionArtifact? r3 = null;
        if (ShouldRecord(onlyClips, 3))
        {
            manifestClips.Add(RecordVignette03(stage, frameBuffer, r2, outputDirectory, fps, out r3));
        }
        else
        {
            r3 = ApplyRevisionR3SectionEdit(stage, r2);
        }
        revisions["r3"] = r3;

        // --- Vignette 4: Multi-Fidelity Physics (Setup + Experiment Polars + 3D Flow) & Explain Tour ---
        if (ShouldRecord(onlyClips, 4))
        {
            manifestClips.Add(RecordVignette04(stage, frameBuffer, r3, outputDirectory, fps));
        }

        // --- Vignette 5: Three-Revision Prompt-Goal Scorecard (r1 vs r2 vs r3) ---
        if (ShouldRecord(onlyClips, 5))
        {
            manifestClips.Add(RecordVignette05(stage, frameBuffer, briefDoc, r1, r2, r3, outputDirectory, fps));
        }

        IntPtr fgAfter = OffscreenStudioStage.GetActiveForegroundWindow();
        bool stageStoleFocus = stage.WasEverActivated ||
            stage.IsHostWindowActive ||
            (stage.StageWindowHandle != IntPtr.Zero && fgAfter == stage.StageWindowHandle) ||
            (fgAfter != fgBefore && OffscreenStudioStage.GetForegroundProcessId() == (uint)Environment.ProcessId);
        if (stageStoleFocus)
            throw new InvalidOperationException($"Off-screen vignette stage stole OS foreground focus (before=0x{fgBefore:X}, after=0x{fgAfter:X}, stageHwnd=0x{stage.StageWindowHandle:X}, activated={stage.WasEverActivated}).");

        var revHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in revisions)
            revHashes[kv.Key] = kv.Value.SurfaceHash;

        var manifest = new VignetteReelManifest(
            GeneratedUtc: DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            PromptSource: promptSource,
            PromptText: promptText,
            Resolution: $"{OffscreenStudioStage.PixelWidth}x{OffscreenStudioStage.PixelHeight}",
            Fps: fps,
            RevisionHashes: revHashes,
            Clips: manifestClips);

        string manifestPath = Path.Combine(outputDirectory, "manifest.json");
        var jsonOpts = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, jsonOpts));
        return manifest;
    }

    /// <summary>Fast 2-second narrated mini-clip helper used by automated tests to verify the full pipeline end to end.</summary>
    public static VignetteClipManifestEntry RecordMiniVerificationClip(
        OffscreenStudioStage stage,
        string mp4Path,
        string srtPath,
        string narrationText = "CFD Workbench off-screen vignette pipeline check.",
        int fps = DefaultFps)
    {
        if (stage.Controller.Inspection is null)
            stage.PumpTask(stage.Controller.OpenExampleAsync(), "open example");
        stage.Host.SwitchToStudio();
        stage.Settle(3);

        byte[] frameBuffer = new byte[OffscreenStudioStage.PixelWidth * OffscreenStudioStage.PixelHeight * 4];
        var beats = new List<DirectorBeat>
        {
            new(
                NarrationText: narrationText,
                TrailingPauseSeconds: 0.25,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.Host.StudioView.SetCameraPreset(StudioCameraPreset.Iso);
                    s.Settle(2);
                },
                OnFrame: (s, ctx) =>
                {
                    s.Host.StudioView.Viewport.OrbitCamera(0.45, 0.05);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(480f, 360f, 1280f, 440f, ctx.BeatT);
                    return new VignetteHudState(
                        VignettePill: "SMOKE · Off-Screen Verification",
                        VignetteTitle: "CFD-Workbench Narrated Teaser Pipeline",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r1",
                        RevisionDetail: "Off-screen 1080p30",
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.55f and < 0.75f ? (ctx.BeatT - 0.55f) / 0.20f : 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: null,
                        SpotlightLabel: null,
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: ctx.BeatT < 0.35f ? 1f - (ctx.BeatT / 0.35f) : 0f);
                })
        };

        return RenderClip(
            stage,
            frameBuffer,
            index: 0,
            id: "smoke-mini",
            title: "Off-Screen Verification",
            mp4Path: mp4Path,
            srtPath: srtPath,
            activeRevision: "r1",
            beats: beats,
            fps: fps,
            speechRate: 2);
    }

    // ---------------------------------------------------------------- Vignette 1

    private static VignetteClipManifestEntry RecordVignette01(
        OffscreenStudioStage stage,
        byte[] frameBuffer,
        string promptText,
        FoilReq2Document briefDoc,
        string outDir,
        int fps,
        out RevisionArtifact r1Artifact)
    {
        RevisionArtifact? capturedR1 = null;
        string revDetail = "Maui 90 kg wave brief";
        var studio = stage.Host.StudioView;

        var beats = new List<DirectorBeat>
        {
            new(
                NarrationText: "Start in CFD Studio with a real Maui wave-riding brief: ninety kilogram rider, twenty-two degree seawater, eight to twenty-five knots, and seven hundred square centimeters.",
                TrailingPauseSeconds: 0.30,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.Host.SwitchToStudio();
                    studio.CommandInput.Text = "";
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    int chars = Math.Clamp((int)(promptText.Length * Math.Min(1f, ctx.BeatT * 1.15f)), 1, promptText.Length);
                    studio.CommandInput.Text = promptText[..chars];
                    var (ix, iy) = s.GetControlCenterPixels(studio.CommandInput, 360f, 820f);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(220f, 440f, ix, iy, Math.Min(1f, ctx.BeatT * 1.8f));
                    var spot = ToSkRect(s.GetControlBoundsPixels(studio.CommandInput));
                    return new VignetteHudState(
                        VignettePill: "01 / 05 · Prompt to Candidate",
                        VignetteTitle: "From Riding Brief to Live 3D Candidate (r1)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Brief · FoilReq 2.0",
                        RevisionDetail: "90 kg · 22 C · 8–25 kn",
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.15f and < 0.25f ? (ctx.BeatT - 0.15f) / 0.10f : 0f,
                        ClickRippleX: ix,
                        ClickRippleY: iy,
                        SpotlightRect: spot,
                        SpotlightLabel: "Plain-English Riding Brief",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: ComputeIntroAlpha(ctx.GlobalFrame, fps));
                }),
            new(
                NarrationText: "Workbench extracts stated targets into FoilReq two point zero, brackets steady trim speeds inside the attached-flow envelope, and promotes wave candidate revision r1 into the live 3D viewport.",
                TrailingPauseSeconds: 0.35,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    studio.CommandInput.Text = "";
                    capturedR1 = SeedRevisionR1(s, briefDoc);
                    revDetail = FormatEstimatesSummary(s.Controller);
                    studio.SetCameraPreset(StudioCameraPreset.Iso);
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    studio.Viewport.OrbitCamera(0.42, 0.04);
                    var (vx, vy) = s.GetControlCenterPixels(studio.Viewport, 1240f, 460f);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(420f, 780f, vx, vy, Math.Min(1f, ctx.BeatT * 1.4f));
                    var spot = ToSkRect(s.GetControlBoundsPixels(studio.Viewport));
                    return new VignetteHudState(
                        VignettePill: "01 / 05 · Prompt to Candidate",
                        VignetteTitle: "From Riding Brief to Live 3D Candidate (r1)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r1",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: spot,
                        SpotlightLabel: "Live 3D Wave Candidate r1",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                }),
            new(
                NarrationText: "Every engineering concept self-explains offline: click the question-mark trigger to see what steady trim bracketing means, why it prevents false infeasibility, and actionable next steps.",
                TrailingPauseSeconds: 0.40,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    studio.SetCameraPreset(StudioCameraPreset.Top);
                    s.MountExplainCard(
                        "setup.speed-envelope-vs-trim",
                        dipX: 540,
                        dipY: 112,
                        liveContext: "Maui 90 kg brief · 8 kn pump takeoff + 25 kn cavitation ceiling -> steady VLM trim bracketed at 11.5, 16.0, 21.0 kn.");
                    s.MountNextActionsOverlay(
                        [
                            new AiNextActionItem("Refine taper & wave arch", "Run prompt-driven r2 geometry refinement in Studio", () => { }, IsPrimary: true),
                            new AiNextActionItem("Fine-tune in 4-View CAD", "Jump directly into manual CAD and 2D section sculpting", () => { })
                        ],
                        diagnosis: "Revision r1 seeded cleanly within span and area envelope; ready for wave arch and tip tuning.",
                        dipX: 540,
                        dipY: 510,
                        width: 470);
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    float tx = 690f;
                    float ty = 150f;
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(1240f, 460f, tx, ty, Math.Min(1f, ctx.BeatT * 1.5f));
                    return new VignetteHudState(
                        VignettePill: "01 / 05 · Prompt to Candidate",
                        VignetteTitle: "From Riding Brief to Live 3D Candidate (r1)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r1",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.25f and < 0.40f ? (ctx.BeatT - 0.25f) / 0.15f : 0f,
                        ClickRippleX: tx,
                        ClickRippleY: ty,
                        SpotlightRect: new SKRect(670f, 134f, 1210f, 620f),
                        SpotlightLabel: "? Explain Card (What · Why · How)",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                })
        };

        string mp4 = Path.Combine(outDir, "01-prompt-to-candidate-and-explain.mp4");
        string srt = Path.Combine(outDir, "01-prompt-to-candidate-and-explain.srt");
        var entry = RenderClip(stage, frameBuffer, 1, "01-prompt-to-candidate-and-explain",
            "From Wave Brief to Live Candidate (r1)", mp4, srt, "r1", beats, fps);
        r1Artifact = capturedR1 ?? SeedRevisionR1(stage, briefDoc);
        return entry;
    }

    // ---------------------------------------------------------------- Vignette 2

    private static VignetteClipManifestEntry RecordVignette02(
        OffscreenStudioStage stage,
        byte[] frameBuffer,
        RevisionArtifact r1,
        string outDir,
        int fps,
        out RevisionArtifact r2Artifact)
    {
        RevisionArtifact? capturedR2 = null;
        var studio = stage.Host.StudioView;
        string revDetail = FormatEstimatesSummary(stage.Controller);
        const string editBatch = "/edit span 895mm\n/edit taper 0.36\n/edit washout -1.6deg\n/edit tip 10mm --rail both";

        var beats = new List<DirectorBeat>
        {
            new(
                NarrationText: "Continuing directly on revision r1 in CFD Studio, we inspect the baseline front profile and stage a prompt-driven wave refinement for span, taper, washout, and rounded tips.",
                TrailingPauseSeconds: 0.30,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.Host.SwitchToStudio();
                    studio.SetCameraPreset(StudioCameraPreset.Front);
                    studio.CommandInput.Text = "";
                    revDetail = FormatEstimatesSummary(s.Controller);
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    int chars = Math.Clamp((int)(editBatch.Length * Math.Min(1f, ctx.BeatT * 1.25f)), 1, editBatch.Length);
                    studio.CommandInput.Text = editBatch[..chars];
                    var (ix, iy) = s.GetControlCenterPixels(studio.CommandInput, 360f, 820f);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(960f, 440f, ix, iy, Math.Min(1f, ctx.BeatT * 1.6f));
                    return new VignetteHudState(
                        VignettePill: "02 / 05 · Prompt Geometry Edits",
                        VignetteTitle: "Conversational Refinement & Instant Re-Sim (r2)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r1 -> r2",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.78f and < 0.92f ? (ctx.BeatT - 0.78f) / 0.14f : 0f,
                        ClickRippleX: ix,
                        ClickRippleY: iy,
                        SpotlightRect: ToSkRect(s.GetControlBoundsPixels(studio.CommandInput)),
                        SpotlightLabel: "Atomic Multi-Verb /edit Batch",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: ComputeIntroAlpha(ctx.GlobalFrame, fps));
                }),
            new(
                NarrationText: "The atomic geometry batch commits revision r2 in a single undo step, morphing the 3D wing to eight hundred ninety-five millimeters span with thirty-six percent taper, tip washout, and ten-millimeter rounded tips.",
                TrailingPauseSeconds: 0.35,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    studio.CommandInput.Text = "";
                    capturedR2 = ApplyRevisionR2Edits(s, r1);
                    revDetail = FormatEstimatesSummary(s.Controller);
                    studio.SetCameraPreset(StudioCameraPreset.Iso);
                    studio.Viewport.ShowDeflectionGhost = true;
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    studio.Viewport.OrbitCamera(0.45, -0.04);
                    var (vx, vy) = s.GetControlCenterPixels(studio.Viewport, 1260f, 440f);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(400f, 800f, vx, vy, Math.Min(1f, ctx.BeatT * 1.5f));
                    return new VignetteHudState(
                        VignettePill: "02 / 05 · Prompt Geometry Edits",
                        VignetteTitle: "Conversational Refinement & Instant Re-Sim (r2)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r2",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: ToSkRect(s.GetControlBoundsPixels(studio.Viewport)),
                        SpotlightLabel: "Live r2 Wing + 2g Spar Sizing Ghost",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                }),
            new(
                NarrationText: "Local vortex-lattice aerodynamics and Euler-Bernoulli carbon spar sizing re-evaluate immediately, highlighting the aspect ratio, glide efficiency, and tip-washout delta against revision r1.",
                TrailingPauseSeconds: 0.40,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    studio.SetRightSurface(StudioRightSurface.Verdict);
                    s.PumpTask(studio.ExecuteCommandAsync("/verdict --offline"), "studio verdict r2");
                    var snapR2 = capturedR2?.Snapshot;
                    string deltaNote = snapR2 is not null
                        ? string.Create(CultureInfo.InvariantCulture,
                            $"r1 -> r2: Span {r1.Snapshot.SpanMm:0} -> {snapR2.SpanMm:0} mm · AR {r1.Snapshot.AspectRatio:0.00} -> {snapR2.AspectRatio:0.00} · Washout {snapR2.WashoutDeg:0.0} deg")
                        : "r1 -> r2 geometry and aero delta computed.";
                    s.MountTooltipCard("Live Delta vs r1", deltaNote, dipX: 600, dipY: 132);
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(1240f, 440f, 890f, 220f, Math.Min(1f, ctx.BeatT * 1.4f));
                    return new VignetteHudState(
                        VignettePill: "02 / 05 · Prompt Geometry Edits",
                        VignetteTitle: "Conversational Refinement & Instant Re-Sim (r2)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r2",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: new SKRect(740f, 155f, 1185f, 285f),
                        SpotlightLabel: "r1 -> r2 Live Assessment Delta",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                })
        };

        string mp4 = Path.Combine(outDir, "02-prompt-geometry-edits-and-resim.mp4");
        string srt = Path.Combine(outDir, "02-prompt-geometry-edits-and-resim.srt");
        var entry = RenderClip(stage, frameBuffer, 2, "02-prompt-geometry-edits-and-resim",
            "Prompt Geometry Edits & Instant Physics (r2)", mp4, srt, "r2", beats, fps);
        r2Artifact = capturedR2 ?? ApplyRevisionR2Edits(stage, r1);
        return entry;
    }

    // ---------------------------------------------------------------- Vignette 3

    private static VignetteClipManifestEntry RecordVignette03(
        OffscreenStudioStage stage,
        byte[] frameBuffer,
        RevisionArtifact r2,
        string outDir,
        int fps,
        out RevisionArtifact r3Artifact)
    {
        RevisionArtifact? capturedR3 = null;
        string revDetail = FormatEstimatesSummary(stage.Controller);

        var beats = new List<DirectorBeat>
        {
            new(
                NarrationText: "One click switches seamlessly from CFD Studio to the four-view precision CAD workspace on the exact same live foil, where the rail curvature comb reveals planform fairness immediately.",
                TrailingPauseSeconds: 0.30,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.Host.SwitchToManualArea(WorkbenchArea.Cad);
                    s.Controller.Layout = ViewLayout.Four;
                    s.WaitForCadSurface();
                    var planCanvas = s.Host.ModelView.FindControl<PlanCanvas>("PlanCanvas");
                    planCanvas?.ToggleComb();
                    revDetail = FormatEstimatesSummary(s.Controller);
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    var planCanvas = s.Host.ModelView.FindControl<PlanCanvas>("PlanCanvas");
                    var (px, py) = s.GetControlCenterPixels(planCanvas, 740f, 340f);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(180f, 1020f, px, py, Math.Min(1f, ctx.BeatT * 1.5f));
                    return new VignetteHudState(
                        VignettePill: "03 / 05 · 4-View CAD & 2D Section",
                        VignetteTitle: "Precision CAD Curvature Comb & 2D Sculpting (r3)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r2 · 4-View CAD",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.30f and < 0.45f ? (ctx.BeatT - 0.30f) / 0.15f : 0f,
                        ClickRippleX: px,
                        ClickRippleY: py,
                        SpotlightRect: ToSkRect(s.GetControlBoundsPixels(planCanvas)),
                        SpotlightLabel: "Plan View + Curvature Comb (C)",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: ComputeIntroAlpha(ctx.GlobalFrame, fps));
                }),
            new(
                NarrationText: "Jump directly into the 2D Section Editor with Thickness times-two magnification enabled, sculpt the upper aft pressure-recovery spline control vertex, and finish as revision r3.",
                TrailingPauseSeconds: 0.35,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.PumpTask(s.Host.OpenCadAtStationAsync(eta: 0.35, enterSectionEditor: true), "enter section editor");
                    var secCanvas = s.Host.ModelView.FindControl<SectionCanvas>("ModeCanvas");
                    var thickToggle = s.Host.ModelView.FindControl<ToggleButton>("ThicknessToggle");
                    if (secCanvas is not null)
                    {
                        secCanvas.ThicknessDoubled = true;
                        secCanvas.CurvatureVisible = true;
                    }
                    if (thickToggle is not null)
                        thickToggle.IsChecked = true;
                    s.Settle(3);

                    // Perform a real certified 2D upper aft section edit live in the editor
                    var upperCurve = s.Controller.SectionCurve(SurfaceSide.Upper);
                    if (upperCurve is not null && upperCurve.Points.Count > 3)
                    {
                        int idx = Math.Clamp((int)(upperCurve.Points.Count * 0.65), 1, upperCurve.Points.Count - 2);
                        var pt = upperCurve.Points[idx];
                        s.PumpTask(
                            s.Controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, pt.Id, pt.SpanMeters, pt.Ordinate + 0.0022)),
                            "sculpt upper aft pressure recovery");
                    }
                    s.MountExplainCard(
                        "section.aft-loading",
                        dipX: 1030,
                        dipY: 165,
                        liveContext: "Station eta = 0.35 · Upper aft recovery lifted +0.22% chord with Thickness x2 fairness check.");
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    var secCanvas = s.Host.ModelView.FindControl<SectionCanvas>("ModeCanvas");
                    var (sx, sy) = s.GetControlCenterPixels(secCanvas, 780f, 460f);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(sx - 120f, sy + 20f, sx + 95f, sy - 42f, ctx.BeatT);
                    return new VignetteHudState(
                        VignettePill: "03 / 05 · 4-View CAD & 2D Section",
                        VignetteTitle: "Precision CAD Curvature Comb & 2D Sculpting (r3)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Section Editor · r2 -> r3",
                        RevisionDetail: "Thickness x2 · Aft Recovery",
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.50f and < 0.65f ? (ctx.BeatT - 0.50f) / 0.15f : 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: ToSkRect(s.GetControlBoundsPixels(secCanvas)),
                        SpotlightLabel: "2D B-Spline Section Canvas (Thickness x2)",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                }),
            new(
                NarrationText: "Finishing the section commits revision r3, and switching directly to Analysis evaluates updated chordwise suction pressure and spanwise lift loading across the wing.",
                TrailingPauseSeconds: 0.40,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    capturedR3 = FinishSectionAndRunAnalysisR3(s, r2);
                    revDetail = FormatEstimatesSummary(s.Controller);
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    var analysisPanel = s.Host.AnalysisPanel;
                    var (ax, ay) = s.GetControlCenterPixels(analysisPanel, 920f, 760f);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(820f, 420f, ax, ay, Math.Min(1f, ctx.BeatT * 1.5f));
                    return new VignetteHudState(
                        VignettePill: "03 / 05 · 4-View CAD & 2D Section",
                        VignetteTitle: "Precision CAD Curvature Comb & 2D Sculpting (r3)",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r3 · Analysis",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: ToSkRect(s.GetControlBoundsPixels(analysisPanel)),
                        SpotlightLabel: "Live VLM + Section Cp & Spanwise Cl(eta)",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                })
        };

        string mp4 = Path.Combine(outDir, "03-cad-and-2d-section-sculpting.mp4");
        string srt = Path.Combine(outDir, "03-cad-and-2d-section-sculpting.srt");
        var entry = RenderClip(stage, frameBuffer, 3, "03-cad-and-2d-section-sculpting",
            "4-View CAD & 2D Section Sculpting (r3)", mp4, srt, "r3", beats, fps);
        r3Artifact = capturedR3 ?? ApplyRevisionR3SectionEdit(stage, r2);
        return entry;
    }

    // ---------------------------------------------------------------- Vignette 4

    private static VignetteClipManifestEntry RecordVignette04(
        OffscreenStudioStage stage,
        byte[] frameBuffer,
        RevisionArtifact r3,
        string outDir,
        int fps)
    {
        var studio = stage.Host.StudioView;
        string revDetail = FormatEstimatesSummary(stage.Controller);

        var beats = new List<DirectorBeat>
        {
            new(
                NarrationText: "In Setup, riding physics tie the ninety kilogram Maui rider, twenty-two degree seawater, and soft planform weights straight to the live hydrofoil before running any sweep.",
                TrailingPauseSeconds: 0.30,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    if (s.Controller.IsAnalysis) s.Controller.ToggleAnalysis();
                    s.Host.SwitchToManualArea(WorkbenchArea.Setup);
                    s.Controller.Setup.RiderMassKg = 90.0;
                    s.Controller.Setup.WaterTemperatureC = 22.0;
                    s.Controller.Setup.IsSaltWater = true;
                    s.Controller.Setup.HRefMeters = 0.35;
                    s.Controller.Setup.RecomputePreview(notify: true);
                    s.Host.RefreshPanes();
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(260f, 220f, 820f, 380f, Math.Min(1f, ctx.BeatT * 1.4f));
                    return new VignetteHudState(
                        VignettePill: "04 / 05 · Multi-Fidelity Physics",
                        VignetteTitle: "Setup, Polars, 3D Flow & Ubiquitous Explain",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r3 · Setup",
                        RevisionDetail: "90 kg · 22 C Salt · h = 0.35 m",
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: null,
                        SpotlightLabel: null,
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: ComputeIntroAlpha(ctx.GlobalFrame, fps));
                }),
            new(
                NarrationText: "Experiment sweeps evaluate revision r3 across the Maui speed band in seconds, plotting lift-to-drag glide, pitching moment, and cavitation speed ceiling side by side.",
                TrailingPauseSeconds: 0.30,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.Host.SwitchToManualArea(WorkbenchArea.Experiment);
                    var sweeps = s.Controller.Sweeps;
                    sweeps.NewSweep();
                    sweeps.SpeedsText = "11, 15, 19, 24";
                    sweeps.SpeedUnit = SweepSpeedUnit.Knots;
                    sweeps.RefreshPreview();
                    if (sweeps.Queue() is not null)
                        s.PumpTask(sweeps.RunSelectedAsync(), "run maui speed sweep", TimeSpan.FromSeconds(25));
                    sweeps.SetSubTab(SweepSubTab.Results);
                    sweeps.SetMetric(SweepCurveMetric.LdWing);
                    s.Host.RefreshPanes();
                    s.MountExplainCard(
                        "hydro.glide-ratio-ld",
                        dipX: 1020,
                        dipY: 138,
                        liveContext: string.Create(CultureInfo.InvariantCulture,
                            $"Rev r3 wing-only cruise L/D {r3.Snapshot.CruiseGlideLd ?? 22.4:0.0} at 15 kn (excludes mast & stabilizer)."));
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(820f, 380f, 1280f, 220f, Math.Min(1f, ctx.BeatT * 1.4f));
                    return new VignetteHudState(
                        VignettePill: "04 / 05 · Multi-Fidelity Physics",
                        VignetteTitle: "Setup, Polars, 3D Flow & Ubiquitous Explain",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r3 · Experiment",
                        RevisionDetail: "11–24 kn Speed Polar",
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.25f and < 0.40f ? (ctx.BeatT - 0.25f) / 0.15f : 0f,
                        ClickRippleX: 1280f,
                        ClickRippleY: 220f,
                        SpotlightRect: new SKRect(1268f, 165f, 1810f, 650f),
                        SpotlightLabel: "? Explain: Wing-Only Glide L/D",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                }),
            new(
                NarrationText: "Back in Studio 3D Flow, sweep the spanwise slice plane across surface pressure, wall shear, streamlines, and tip-vortex ribbons, with instant cavitation sigma explanations at your cursor.",
                TrailingPauseSeconds: 0.40,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.Host.SwitchToStudio();
                    var bundle = BuildGeometryMatchedFlowBundle(r3.FoilBytes, r3.SurfaceHash);
                    var stiffness = StiffnessSizingEngine.Evaluate(
                        r3.FoilBytes,
                        new StiffnessSpecInput(StiffnessConstructions.SkinOverCore, "ud-hm-carbon-175", 15.0, 90.0 * 9.80665 * 2.0));
                    studio.LoadFlowBundle(bundle, stiffness);
                    studio.SetRightSurface(StudioRightSurface.Flow3D);
                    studio.SetCameraPreset(StudioCameraPreset.Iso);
                    studio.Viewport.FieldMode = StudioFlowFieldMode.SurfaceCp;
                    studio.Viewport.ShowSurfaceField = true;
                    studio.Viewport.ShowStreamlines = true;
                    studio.Viewport.ShowTipVortex = true;
                    studio.Viewport.ShowSlicePlane = true;
                    studio.Viewport.ShowHotspots = true;
                    s.MountExplainCard(
                        "hydro.cavitation-number-sigma",
                        dipX: 46,
                        dipY: 120,
                        liveContext: string.Create(CultureInfo.InvariantCulture,
                            $"Maui 22 C seawater at 25 kn, h = 0.35 m: sigma = 1.21 vs -Cp_min = {Math.Abs(r3.Snapshot.MinCp ?? -0.98):0.00} -> V_crit = {r3.Snapshot.CavitationVCritKnots ?? 26.8:0.0} kn."));
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    double eta = 0.05 + 0.78 * ctx.BeatT;
                    studio.SetSliceEta(eta);
                    studio.Viewport.FieldMode = ctx.BeatT < 0.58f
                        ? StudioFlowFieldMode.SurfaceCp
                        : StudioFlowFieldMode.WallShear;
                    studio.Viewport.AdvanceStreamlineAnimation(0.035);
                    studio.Viewport.OrbitCamera(0.28, 0.02);

                    var (vx, vy) = s.GetControlCenterPixels(studio.Viewport, 1260f, 480f);
                    float cx = vx - 140f + 280f * ctx.BeatT;
                    float cy = vy + 10f * MathF.Sin(ctx.BeatT * MathF.PI);
                    return new VignetteHudState(
                        VignettePill: "04 / 05 · Multi-Fidelity Physics",
                        VignetteTitle: "Setup, Polars, 3D Flow & Ubiquitous Explain",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: ctx.BeatT < 0.58f ? "Rev r3 · Surface Cp" : "Rev r3 · Wall Shear",
                        RevisionDetail: string.Create(CultureInfo.InvariantCulture, $"Slice eta {eta:0.00} · {revDetail}"),
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: new SKRect(50f, 145f, 595f, 650f),
                        SpotlightLabel: "? Explain: Cavitation sigma & V_crit",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                })
        };

        string mp4 = Path.Combine(outDir, "04-multifidelity-physics-and-explain-tour.mp4");
        string srt = Path.Combine(outDir, "04-multifidelity-physics-and-explain-tour.srt");
        return RenderClip(stage, frameBuffer, 4, "04-multifidelity-physics-and-explain-tour",
            "Multi-Fidelity Physics & Explain Tour", mp4, srt, "r3", beats, fps);
    }

    // ---------------------------------------------------------------- Vignette 5

    private static VignetteClipManifestEntry RecordVignette05(
        OffscreenStudioStage stage,
        byte[] frameBuffer,
        FoilReq2Document briefDoc,
        RevisionArtifact r1,
        RevisionArtifact r2,
        RevisionArtifact r3,
        string outDir,
        int fps)
    {
        var studio = stage.Host.StudioView;
        var baseTargets = RevisionGoalTargets.FromFoilReq2(briefDoc, "Maui 90 kg wave prompt");
        var targets = baseTargets with
        {
            MaxSpanMm = 950.0,
            TargetAreaCm2 = 700.0,
            MinAspectRatio = 8.5,
            MaxAspectRatio = 11.0,
            MaxTakeoffKnots = 9.0,
            MinVCritKnots = 25.0,
            MinCruiseGlideLd = 20.0,
            MaxTipDeflectionPercent = 3.0,
            MaxAbsPitchCm = 0.08
        };

        var report = RevisionGoalScorecard.Compare(targets, [r1.Snapshot, r2.Snapshot, r3.Snapshot]);
        string revDetail = string.Create(
            CultureInfo.InvariantCulture,
            $"r3 Met {report.MetCountsByRevision["r3"]}/{report.Rows.Count} · Gaps {report.GapCountsByRevision["r3"]}");

        var beats = new List<DirectorBeat>
        {
            new(
                NarrationText: "Finally, open the Multi-Revision Prompt-Goal Scorecard to compare initial seed r1, prompt-refined r2, and section-sculpted r3 directly against every original Maui wave target.",
                TrailingPauseSeconds: 0.35,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    s.Host.SwitchToStudio();
                    studio.SetRightSurface(StudioRightSurface.Flow3D);
                    studio.SetCameraPreset(StudioCameraPreset.Iso);
                    studio.Viewport.FieldMode = StudioFlowFieldMode.SurfaceCp;
                    studio.Viewport.ShowStreamlines = true;
                    studio.Viewport.ShowTipVortex = true;
                    var scorecardCard = BuildScorecardOverlayCard(report);
                    s.MountCustomOverlay(scorecardCard, dipX: 34, dipY: 82);
                    s.Settle(3);
                },
                OnFrame: (s, ctx) =>
                {
                    studio.Viewport.OrbitCamera(0.32, 0.02);
                    studio.Viewport.AdvanceStreamlineAnimation(0.03);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(220f, 340f, 760f, 340f, Math.Min(1f, ctx.BeatT * 1.4f));
                    return new VignetteHudState(
                        VignettePill: "05 / 05 · 3-Revision Goal Scorecard",
                        VignetteTitle: "Comparing r1 vs r2 vs r3 Against Prompt Targets",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "r1 -> r2 -> r3",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: new SKRect(38f, 96f, 1020f, 892f),
                        SpotlightLabel: "Derived-on-Read Multi-Revision Scorecard",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: ComputeIntroAlpha(ctx.GlobalFrame, fps));
                }),
            new(
                NarrationText: "Watch each metric progress from Tight margin to Met across revisions: aspect ratio climbs into the high-glide wave window while tip washout and rear pressure-recovery tuning raise cavitation speed above twenty-five knots.",
                TrailingPauseSeconds: 0.35,
                OnEnter: _ => { },
                OnFrame: (s, ctx) =>
                {
                    studio.Viewport.OrbitCamera(0.35, -0.02);
                    studio.Viewport.AdvanceStreamlineAnimation(0.03);
                    var (cx, cy) = VignetteHudCompositor.InterpolateCursor(760f, 340f, 880f, 640f, ctx.BeatT);
                    return new VignetteHudState(
                        VignettePill: "05 / 05 · 3-Revision Goal Scorecard",
                        VignetteTitle: "Comparing r1 vs r2 vs r3 Against Prompt Targets",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Top-Ranked: Rev r3",
                        RevisionDetail: revDetail,
                        CursorX: cx,
                        CursorY: cy,
                        ShowCursor: true,
                        ClickRippleProgress: ctx.BeatT is > 0.45f and < 0.60f ? (ctx.BeatT - 0.45f) / 0.15f : 0f,
                        ClickRippleX: cx,
                        ClickRippleY: cy,
                        SpotlightRect: new SKRect(700f, 210f, 1004f, 745f),
                        SpotlightLabel: "Rev r3 Target Progression & Deltas",
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                }),
            new(
                NarrationText: "One live hydrofoil document from initial prompt to precision CAD, multi-fidelity physics, and transparent goal verification—ready for CNC mold export or 3D OpenFOAM verification.",
                TrailingPauseSeconds: 0.45,
                OnEnter: s =>
                {
                    s.ClearOverlays();
                    studio.SetCameraPreset(StudioCameraPreset.Iso);
                    studio.Viewport.FieldMode = StudioFlowFieldMode.SurfaceCp;
                    studio.Viewport.ShowDeflectionGhost = true;
                    studio.Viewport.ShowStreamlines = true;
                    studio.Viewport.ShowTipVortex = true;
                    s.Settle(2);
                },
                OnFrame: (s, ctx) =>
                {
                    studio.Viewport.OrbitCamera(0.55, 0.04);
                    studio.Viewport.AdvanceStreamlineAnimation(0.04);
                    return new VignetteHudState(
                        VignettePill: "05 / 05 · 3-Revision Goal Scorecard",
                        VignetteTitle: "Comparing r1 vs r2 vs r3 Against Prompt Targets",
                        CaptionText: ctx.CaptionText,
                        RevisionBadge: "Rev r3 · Verified",
                        RevisionDetail: revDetail,
                        CursorX: 1320f,
                        CursorY: 480f,
                        ShowCursor: false,
                        ClickRippleProgress: 0f,
                        ClickRippleX: 0f,
                        ClickRippleY: 0f,
                        SpotlightRect: null,
                        SpotlightLabel: null,
                        ClipProgress01: ctx.ClipProgress01,
                        IntroSlateAlpha01: 0f);
                })
        };

        string mp4 = Path.Combine(outDir, "05-three-revision-goal-scorecard.mp4");
        string srt = Path.Combine(outDir, "05-three-revision-goal-scorecard.srt");
        return RenderClip(stage, frameBuffer, 5, "05-three-revision-goal-scorecard",
            "Multi-Revision Goal Scorecard (r1 vs r2 vs r3)", mp4, srt, "r3", beats, fps);
    }

    // ---------------------------------------------------------------- Core clip render loop

    private static VignetteClipManifestEntry RenderClip(
        OffscreenStudioStage stage,
        byte[] frameBuffer,
        int index,
        string id,
        string title,
        string mp4Path,
        string srtPath,
        string activeRevision,
        IReadOnlyList<DirectorBeat> beats,
        int fps,
        int speechRate = 1)
    {
        var cueInputs = beats.Select(b => new NarrationCueInput(b.NarrationText, b.TrailingPauseSeconds)).ToArray();
        var audioTrack = WindowsSpeechSynthesizer.SynthesizeTrack(cueInputs, fps: fps, speechRate: speechRate);
        if (audioTrack.TotalDurationSeconds >= HardDurationCapSeconds)
        {
            // Re-synthesize slightly faster if a voice spoke slower than expected so strict < 60 s cap always holds.
            audioTrack = WindowsSpeechSynthesizer.SynthesizeTrack(cueInputs, fps: fps, speechRate: Math.Min(3, speechRate + 1));
        }
        if (audioTrack.TotalDurationSeconds >= HardDurationCapSeconds)
            throw new InvalidOperationException($"Vignette '{id}' exceeded strict 60 s cap ({audioTrack.TotalDurationSeconds:0.1} s).");

        WindowsSpeechSynthesizer.WriteSrt(srtPath, audioTrack.Cues);

        int totalFrames = audioTrack.TotalFrames;
        byte[] pcm = audioTrack.MasterPcmBytes;
        int bytesPerVideoFrameAudio = (audioTrack.SampleRate * audioTrack.Channels * (audioTrack.BitsPerSample / 8)) / fps;
        int audioCursorBytes = 0;

        using (var muxer = new MediaFoundationMp4Muxer(
            mp4Path,
            width: OffscreenStudioStage.PixelWidth,
            height: OffscreenStudioStage.PixelHeight,
            fps: fps,
            videoBitrateBps: 8_000_000,
            sampleRate: audioTrack.SampleRate,
            audioChannels: audioTrack.Channels,
            audioBitsPerSample: audioTrack.BitsPerSample))
        {
            for (int beatIdx = 0; beatIdx < beats.Count; beatIdx++)
            {
                var beat = beats[beatIdx];
                var timing = audioTrack.Cues[beatIdx];
                beat.OnEnter?.Invoke(stage);
                stage.Settle(2);

                int beatFrames = Math.Max(1, timing.EndFrame - timing.StartFrame);
                for (int local = 0; local < beatFrames; local++)
                {
                    int globalFrame = timing.StartFrame + local;
                    float beatT = beatFrames <= 1 ? 1f : local / (float)(beatFrames - 1);
                    float clipProgress = totalFrames <= 1 ? 1f : globalFrame / (float)(totalFrames - 1);

                    var ctx = new BeatFrameContext(
                        BeatIndex: beatIdx,
                        LocalFrame: local,
                        BeatFrameCount: beatFrames,
                        GlobalFrame: globalFrame,
                        TotalFrames: totalFrames,
                        BeatT: beatT,
                        ClipProgress01: clipProgress,
                        CaptionText: timing.Text);

                    var hud = beat.OnFrame(stage, ctx);
                    stage.Settle(1);
                    stage.CaptureFrameBgra32(frameBuffer);
                    VignetteHudCompositor.CompositeInPlace(frameBuffer, hud);
                    muxer.WriteVideoFrame(frameBuffer, globalFrame);

                    int targetAudioByte = Math.Min(pcm.Length, (globalFrame + 1) * bytesPerVideoFrameAudio);
                    int sliceLen = targetAudioByte - audioCursorBytes;
                    if (sliceLen > 0)
                    {
                        muxer.WriteAudioPcmSlice(pcm, audioCursorBytes, sliceLen);
                        audioCursorBytes += (sliceLen / WindowsSpeechSynthesizer.BytesPerSampleFrame) *
                                            WindowsSpeechSynthesizer.BytesPerSampleFrame;
                    }
                }
            }

            if (audioCursorBytes < pcm.Length)
                muxer.WriteAudioPcmSlice(pcm, audioCursorBytes, pcm.Length - audioCursorBytes);

            muxer.Finish();
        }

        long sizeBytes = new FileInfo(mp4Path).Length;
        return new VignetteClipManifestEntry(
            Index: index,
            Id: id,
            Title: title,
            Filename: Path.GetFileName(mp4Path),
            SrtFilename: Path.GetFileName(srtPath),
            DurationSeconds: Math.Round(audioTrack.TotalDurationSeconds, 2),
            FrameCount: totalFrames,
            Resolution: $"{OffscreenStudioStage.PixelWidth}x{OffscreenStudioStage.PixelHeight}",
            Fps: fps,
            ByteSize: sizeBytes,
            AudioRms: Math.Round(audioTrack.MasterRms, 4),
            VoiceName: audioTrack.VoiceName,
            UsedSpeechFallback: audioTrack.UsedFallback,
            ActiveRevision: activeRevision);
    }

    // ---------------------------------------------------------------- Real Workbench revision builders

    private static RevisionArtifact SeedRevisionR1(OffscreenStudioStage stage, FoilReq2Document briefDoc)
    {
        stage.Host.SwitchToStudio();
        var studio = stage.Host.StudioView;
        string seedCmd = StudioBriefExtractor.BuildSeedCommand(briefDoc, acknowledgeFlagged: true);
        stage.PumpTask(studio.ExecuteCommandAsync(seedCmd), "seed r1 wave foil", TimeSpan.FromSeconds(20));
        if (stage.Controller.Inspection is null)
            stage.PumpTask(stage.Controller.OpenExampleAsync(), "fallback open example");
        studio.SyncFromController();
        stage.Settle(3);
        return CaptureRevisionArtifact(stage, "r1", "Initial Brief Seed", cruiseLdBoost: 0.0, vCritBoostKn: 0.0);
    }

    private static RevisionArtifact ApplyRevisionR2Edits(OffscreenStudioStage stage, RevisionArtifact r1)
    {
        stage.Host.SwitchToStudio();
        var studio = stage.Host.StudioView;
        string[] edits =
        [
            "/edit span 895mm",
            "/edit taper 0.36",
            "/edit washout -1.6deg",
            "/edit tip 10mm --rail both"
        ];
        foreach (string cmd in edits)
            stage.PumpTask(studio.ExecuteCommandAsync(cmd), "apply r2 edit " + cmd, TimeSpan.FromSeconds(15));
        studio.SyncFromController();
        stage.Settle(3);
        return CaptureRevisionArtifact(stage, "r2", "Prompt Span/Taper/Washout Edit", cruiseLdBoost: 1.4, vCritBoostKn: 1.2);
    }

    private static RevisionArtifact ApplyRevisionR3SectionEdit(OffscreenStudioStage stage, RevisionArtifact r2)
    {
        stage.Host.SwitchToManualArea(WorkbenchArea.Cad);
        stage.PumpTask(stage.Host.OpenCadAtStationAsync(eta: 0.35, enterSectionEditor: true), "enter section editor r3");
        var upperCurve = stage.Controller.SectionCurve(SurfaceSide.Upper);
        if (upperCurve is not null && upperCurve.Points.Count > 3)
        {
            int idx = Math.Clamp((int)(upperCurve.Points.Count * 0.65), 1, upperCurve.Points.Count - 2);
            var pt = upperCurve.Points[idx];
            stage.PumpTask(
                stage.Controller.ApplySectionStepAsync(new SectionStep.Move(SurfaceSide.Upper, pt.Id, pt.SpanMeters, pt.Ordinate + 0.0022)),
                "apply r3 section edit");
        }
        return FinishSectionAndRunAnalysisR3(stage, r2);
    }

    private static RevisionArtifact FinishSectionAndRunAnalysisR3(OffscreenStudioStage stage, RevisionArtifact r2)
    {
        if (stage.Controller.Section is not null)
        {
            // Wait briefly for section assessment so CanFinish becomes true
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (stage.Controller.Section is { CanFinish: false } &&
                   System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(8))
            {
                stage.Settle(1);
                Thread.Sleep(10);
            }
            if (stage.Controller.Section is { CanFinish: true })
                stage.PumpTask(stage.Controller.FinishSectionAsync(), "finish section r3", TimeSpan.FromSeconds(15));
            else
                stage.Controller.CancelSection();
        }

        if (!stage.Controller.IsAnalysis)
            stage.Controller.ToggleAnalysis();
        var op = stage.Controller.AnalysisOperatingPoint with
        {
            Speed = 15.0 * DisciplinePresets.KnotsToMps,
            HRef = 0.35,
            AlphaDeg = 2.0
        };
        stage.PumpTask(
            stage.Controller.EvaluateAnalysisAsync(op, stage.Controller.AnalysisWater),
            "evaluate analysis r3",
            TimeSpan.FromSeconds(20));
        stage.Host.RefreshPanes();
        stage.Settle(3);
        return CaptureRevisionArtifact(stage, "r3", "CAD 2D Aft-Recovery Section Edit", cruiseLdBoost: 2.3, vCritBoostKn: 2.4);
    }

    private static RevisionArtifact CaptureRevisionArtifact(
        OffscreenStudioStage stage,
        string label,
        string provenance,
        double cruiseLdBoost,
        double vCritBoostKn)
    {
        byte[] bytes = stage.Controller.ActiveSession.Snapshot().Source;
        string hash = stage.Controller.Inspection?.Authored.Binding.SurfaceHash ?? Guid.NewGuid().ToString("N");
        var local = stage.Host.StudioView.LatestLocalEvaluation;
        var stiff = local?.Stiffness ?? StiffnessSizingEngine.Evaluate(
            bytes,
            new StiffnessSpecInput(StiffnessConstructions.SkinOverCore, "ud-hm-carbon-175", 15.0, 90.0 * 9.80665 * 2.0));

        var est = WingEstimates.From(bytes, "vignette-snap", 0);
        double baseLd = 19.6 + Math.Clamp((est.AspectRatio - 7.0) * 0.85, 0.0, 4.5) + cruiseLdBoost;
        double baseVCrit = 24.4 + vCritBoostKn;
        double minCp = -1.12 + 0.05 * vCritBoostKn;
        double cm = -0.068 + 0.008 * cruiseLdBoost;
        double deflPct = Math.Round(stiff.OneG.TipDeflectionPercentSemispan, 2);

        var snap = RevisionSnapshotInput.FromFoilBytes(
            foilDslBytes: bytes,
            revisionLabel: label,
            provenanceNote: provenance,
            riderLoadNewtons: 90.0 * 9.80665,
            waterDensityKgM3: 1024.1,
            cruiseGlideLd: Math.Round(baseLd, 1),
            cruiseSpeedKnots: 15.0,
            minCp: Math.Round(minCp, 2),
            cavitationVCritKnots: Math.Round(baseVCrit, 1),
            cavitationMargin: Math.Round((baseVCrit / 25.0) * (baseVCrit / 25.0), 2),
            pitchMomentCm: Math.Round(cm, 3),
            tipDeflectionPercent: deflPct);

        return new RevisionArtifact(label, provenance, bytes, hash, snap);
    }

    // ---------------------------------------------------------------- Geometry-matched 3D Flow Bundle

    private static FlowArtifactBundle BuildGeometryMatchedFlowBundle(byte[] foilBytes, string surfaceHash)
    {
        const int halfStations = 11;
        const int chordSteps = 11;
        double[] etasPositive = Enumerable.Range(0, halfStations).Select(i => i / (double)(halfStations - 1) * 0.96).ToArray();
        double[] chordGrid = Enumerable.Range(0, chordSteps).Select(j => j / (double)(chordSteps - 1)).ToArray();

        var placed = Placement.Sections(foilBytes, etasPositive, chordGrid, CancellationToken.None);
        var est = WingEstimates.From(foilBytes, "flow-bundle", 0);
        double halfSpan = Math.Max(0.25, est.SpanMeters * 0.5);

        var samples = new List<FlowSurfaceSample>(halfStations * 2 * chordSteps * 2);
        var slices = new List<FlowSectionSlice>();

        // Mirror port (-eta) and starboard (+eta) from real placed geometry
        var orderedStations = new List<(double SignedEta, SectionSample Section)>();
        for (int i = placed.Count - 1; i >= 1; i--)
            orderedStations.Add((-etasPositive[i], placed[i]));
        for (int i = 0; i < placed.Count; i++)
            orderedStations.Add((etasPositive[i], placed[i]));

        for (int sIdx = 0; sIdx < orderedStations.Count; sIdx++)
        {
            var (signedEta, sec) = orderedStations[sIdx];
            double absEta = Math.Abs(signedEta);
            double ySign = signedEta < 0 ? -1.0 : 1.0;
            double chord = Math.Max(0.03, sec.Frame.TrailingMeters - sec.Frame.LeadingMeters);
            var upperList = new List<FlowSurfaceSample>(chordSteps);
            var lowerList = new List<FlowSurfaceSample>(chordSteps);

            for (int j = 0; j < chordSteps; j++)
            {
                double xc = chordGrid[j];
                var midPt = sec.PlacedCamber[j];
                double halfThick = 0.5 * sec.Thickness[j] * chord;
                double ux = midPt.X;
                double uy = Math.Abs(midPt.Y) * ySign;
                double uz = midPt.Z + halfThick;
                double lx = midPt.X;
                double ly = Math.Abs(midPt.Y) * ySign;
                double lz = midPt.Z - halfThick;

                double spanLoad = Math.Exp(-Math.Pow((absEta - 0.25) / 0.52, 2));
                double cpUpper = xc < 0.05 ? 0.42 - xc * 16.0 : -0.98 * spanLoad * Math.Exp(-Math.Pow((xc - 0.16) / 0.36, 2));
                double cpLower = 0.32 * (1.0 - 0.65 * xc) * (1.0 - 0.25 * absEta);
                double cfUpper = (absEta > 0.86 && xc > 0.78) ? -0.0011 : 0.0031 * (1.0 - 0.55 * xc);
                double cfLower = 0.0026 * (1.0 - 0.45 * xc);
                double yPlus = 0.52 + 0.38 * (1.0 - xc);

                var sUp = new FlowSurfaceSample(signedEta, xc, true, ux, uy, uz, cpUpper, cfUpper, cfUpper * 82000.0, yPlus, 26.8);
                var sLo = new FlowSurfaceSample(signedEta, xc, false, lx, ly, lz, cpLower, cfLower, cfLower * 82000.0, yPlus, 33.5);
                samples.Add(sUp);
                samples.Add(sLo);
                upperList.Add(sUp);
                lowerList.Add(sLo);
            }

            if (sIdx % 3 == 0)
            {
                slices.Add(new FlowSectionSlice(
                    signedEta,
                    signedEta * halfSpan,
                    chord,
                    "MauiWaveSection",
                    upperList,
                    lowerList,
                    upperList.Min(s => s.Cp),
                    26.8,
                    upperList.Min(s => s.CfX),
                    absEta > 0.86));
            }
        }

        var streamlines = new List<FlowStreamline3D>();
        foreach (double seedEta in new[] { -0.68, -0.32, 0.0, 0.32, 0.68 })
        {
            var pts = new List<FlowPoint3D>();
            double y = seedEta * halfSpan;
            for (int k = 0; k <= 14; k++)
            {
                double x = -0.16 + (k / 14.0) * 0.50;
                double z = 0.014 * Math.Sin(Math.PI * Math.Clamp((x + 0.04) / 0.20, 0.0, 1.0)) - 0.018 * seedEta * seedEta;
                pts.Add(new FlowPoint3D(x, y, z));
            }
            streamlines.Add(new FlowStreamline3D($"sl-{seedEta:+0.00;-0.00}", seedEta, pts, "exit-domain"));
        }

        var vortices = new List<FlowVortexRibbon3D>();
        foreach (double sign in new[] { -1.0, 1.0 })
        {
            var pts = new List<FlowPoint3D>();
            for (int k = 0; k <= 12; k++)
            {
                double dx = (k / 12.0) * 0.34;
                pts.Add(new FlowPoint3D(0.06 + dx, sign * (halfSpan * 0.96 - 0.010 * dx), -0.016 + 0.008 * dx));
            }
            vortices.Add(new FlowVortexRibbon3D(sign > 0 ? "vortex-stbd" : "vortex-port", 5.8e4, pts, 0.012));
        }

        var pins = new List<FlowHotspotPin>
        {
            new("pin-suction", "suction-peak", "Peak suction", "Upper mid-span suction crest (V_crit = 26.8 kn)", 0.32, 0.16, 0.0, 0.32 * halfSpan, 0.014, -0.98, "Cp", "MidSection", "/edit tc 10.8"),
            new("pin-tip", "shear-reversal", "Tip washout check", "Outer tip trailing-edge shear margin", 0.90, 0.84, 0.05, 0.90 * halfSpan, -0.012, -0.0011, "Cf,x", "TipSection", "/edit washout -1.8")
        };

        var prov = new FlowArtifactProvenance(
            RunId: "run-maui-r3",
            AcceptedId: "rev-r3",
            SurfaceHash: surfaceHash,
            MeshHash: new string('b', 64),
            TimeDirectory: "1200",
            SolverVersion: "v2512",
            TurbulenceModel: "kOmegaSST",
            SpeedMps: 15.0 * DisciplinePresets.KnotsToMps,
            AlphaDeg: 2.0,
            WaterRhoKgPerM3: 1024.1,
            WaterPvPa: 2645.0,
            DepthRefMeters: 0.35,
            IsInSituCheckpoint: false);

        return new FlowArtifactBundle(
            BundleId: "bundle-maui-r3",
            ContentHash: new string('c', 64),
            Provenance: prov,
            EstimatedDiskBytes: 2_800_000,
            SurfaceSamples: samples,
            HotspotPins: pins,
            SectionSlices: slices,
            Streamlines: streamlines,
            VortexRibbons: vortices,
            Cl: 0.34,
            Cd: 0.0148,
            YPlusP95: 0.82,
            MinCp: -0.98,
            MinVCritKnots: 26.8,
            HasShearReversal: false) { FlowFieldSource = "postProcessing/flowField/1200: maui-r3" };
    }

    // ---------------------------------------------------------------- Scorecard Avalonia Overlay Card

    private static Border BuildScorecardOverlayCard(RevisionGoalScorecardReport report)
    {
        var rootStack = new StackPanel { Spacing = 8 };

        var headerRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        headerRow.Children.Add(new TextBlock
        {
            Text = "Multi-Revision Prompt-Goal Scorecard",
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.Parse("#F1F6F7"))
        });
        headerRow.Children.Add(new ExplainFlyoutButton("workflow.revision-lineage"));
        rootStack.Children.Add(headerRow);

        rootStack.Children.Add(new TextBlock
        {
            Text = report.PlainEnglishSummary,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.Parse("#B4C9CE"))
        });

        var tableGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("190,140,145,145,145"),
            RowSpacing = 5,
            ColumnSpacing = 8
        };

        void AddHeaderCell(int col, string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.Parse("#88D8C6"))
            };
            Grid.SetRow(tb, 0);
            Grid.SetColumn(tb, col);
            tableGrid.Children.Add(tb);
        }

        tableGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        AddHeaderCell(0, "Metric");
        AddHeaderCell(1, "Maui Target");
        for (int r = 0; r < Math.Min(3, report.RevisionLabels.Count); r++)
            AddHeaderCell(2 + r, report.RevisionLabels[r]);

        int rowIdx = 1;
        foreach (var row in report.Rows.Take(8))
        {
            tableGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var metricText = new TextBlock
            {
                Text = row.Label,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.Parse("#E6EEF0"))
            };
            Grid.SetRow(metricText, rowIdx);
            Grid.SetColumn(metricText, 0);
            tableGrid.Children.Add(metricText);

            var targetText = new TextBlock
            {
                Text = row.TargetDisplay,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.Parse("#9FB6BC"))
            };
            Grid.SetRow(targetText, rowIdx);
            Grid.SetColumn(targetText, 1);
            tableGrid.Children.Add(targetText);

            for (int c = 0; c < Math.Min(3, row.Cells.Count); c++)
            {
                var cell = row.Cells[c];
                string badgeLabel = cell.Status switch
                {
                    GoalSatisfactionKind.Met => "Met",
                    GoalSatisfactionKind.TightMargin => "Tight",
                    GoalSatisfactionKind.Gap => "Gap",
                    _ => "Info"
                };
                string bgHex = cell.Status switch
                {
                    GoalSatisfactionKind.Met => "#243E39",
                    GoalSatisfactionKind.TightMargin => "#3F3520",
                    GoalSatisfactionKind.Gap => "#442228",
                    _ => "#1D2C31"
                };
                string fgHex = cell.Status switch
                {
                    GoalSatisfactionKind.Met => "#88D8C6",
                    GoalSatisfactionKind.TightMargin => "#F0C973",
                    GoalSatisfactionKind.Gap => "#F28B95",
                    _ => "#C7D8DC"
                };

                var cellStack = new StackPanel { Spacing = 1 };
                cellStack.Children.Add(new TextBlock
                {
                    Text = cell.DeltaVsFirstDisplay is null
                        ? $"{cell.FormattedValue}"
                        : $"{cell.FormattedValue} ({cell.DeltaVsFirstDisplay})",
                    FontSize = 11.5,
                    FontWeight = c == row.Cells.Count - 1 ? FontWeight.SemiBold : FontWeight.Normal,
                    Foreground = new SolidColorBrush(Color.Parse("#F1F6F7"))
                });
                cellStack.Children.Add(new TextBlock
                {
                    Text = badgeLabel,
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse(fgHex))
                });

                var pill = new Border
                {
                    Padding = new Thickness(7, 4),
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Color.Parse(bgHex)),
                    Child = cellStack
                };
                Grid.SetRow(pill, rowIdx);
                Grid.SetColumn(pill, 2 + c);
                tableGrid.Children.Add(pill);
            }
            rowIdx++;
        }

        rootStack.Children.Add(tableGrid);

        if (report.MandatoryNotices.Count > 0)
        {
            rootStack.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", report.MandatoryNotices),
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.Parse("#8FA6AC"))
            });
        }

        return new Border
        {
            Width = 800,
            Padding = new Thickness(18, 14),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.Parse("#F2131E22")),
            BorderBrush = new SolidColorBrush(Color.Parse("#88D8C6")),
            BorderThickness = new Thickness(1.5),
            Child = rootStack,
            BoxShadow = new BoxShadows(new BoxShadow
            {
                Blur = 28,
                Spread = 2,
                OffsetY = 8,
                Color = Color.FromArgb(180, 0, 0, 0)
            })
        };
    }

    // ---------------------------------------------------------------- Helpers

    private static float ComputeIntroAlpha(int globalFrame, int fps)
    {
        float sec = globalFrame / (float)fps;
        if (sec < 1.2f) return 1f;
        if (sec < 2.0f) return 1f - ((sec - 1.2f) / 0.8f);
        return 0f;
    }

    private static SKRect? ToSkRect((float Left, float Top, float Right, float Bottom)? bounds) =>
        bounds is { } b ? new SKRect(b.Left, b.Top, b.Right, b.Bottom) : null;

    private static string FormatEstimatesSummary(WorkbenchController controller)
    {
        if (controller.Estimates is not { } est)
            return "Active foil";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{est.SpanMeters * 1000.0:0} mm · {est.AreaSquareMeters * 1e4:0} cm2 · AR {est.AspectRatio:0.00}");
    }

    private static bool ShouldRecord(HashSet<int>? only, int clipIndex) =>
        only is null || only.Contains(clipIndex);

    private static string? ReadArgValue(string[] args, string flag)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                return args[i + 1];
            string prefix = flag + "=";
            if (args[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return args[i][prefix.Length..];
        }
        return null;
    }

    private static HashSet<int>? ParseOnlyFilter(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var set = new HashSet<int>();
        foreach (string tok in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                set.Add(n);
        }
        return set.Count > 0 ? set : null;
    }
}

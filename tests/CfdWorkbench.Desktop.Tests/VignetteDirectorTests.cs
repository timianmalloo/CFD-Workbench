using Avalonia.Styling;
using CfdWorkbench.Desktop.Studio;
using CfdWorkbench.Desktop.Tests.Vignettes;
using SkiaSharp;

namespace CfdWorkbench.Desktop.Tests;

/// <summary>
/// Wave 5 Track T6 automated verification suite (<c>--wave5-ux</c>): verifies zero-focus-theft
/// off-screen 1920x1080 rendering, right-side-up styled HUD compositing, Windows COM SAPI narration
/// synthesis, and native Media Foundation H.264 + AAC MP4 / SRT output.
/// </summary>
public static class VignetteDirectorTests
{
    public static void Run()
    {
        DesktopChecks.Check(
            "VignetteDirector_OffscreenRenderAndHud_ProducesStyled1080pRightSideUpFrame_WithoutChangingForegroundWindow",
            CheckOffscreenRenderAndHud);

        DesktopChecks.Check(
            "VignetteDirector_SpeechAndMediaFoundationMuxer_WritesValidPlayableH264AacMp4AndSrt",
            CheckSpeechAndMediaFoundationMuxer);
    }

    private static void CheckOffscreenRenderAndHud()
    {
        IntPtr fgBefore = OffscreenStudioStage.GetActiveForegroundWindow();

        using var stage = new OffscreenStudioStage(ThemeVariant.Dark);
        stage.PumpTask(stage.Controller.OpenExampleAsync(), "open example foil");
        stage.Host.SwitchToStudio();
        stage.Host.StudioView.SetCameraPreset(StudioCameraPreset.Iso);
        stage.MountExplainCard(
            "hydro.cavitation-number-sigma",
            dipX: 540,
            dipY: 130,
            liveContext: "sigma = 1.21 at 25 kn, h = 0.35 m");
        stage.Settle(3);

        byte[] frame = new byte[OffscreenStudioStage.PixelWidth * OffscreenStudioStage.PixelHeight * 4];
        stage.CaptureFrameBgra32(frame);

        var distinctBeforeHud = CountDistinctSampledColors(frame, OffscreenStudioStage.PixelWidth, OffscreenStudioStage.PixelHeight);
        if (distinctBeforeHud < 20)
            throw new InvalidOperationException($"Off-screen styled Studio render appears blank or unstyled (only {distinctBeforeHud} distinct sampled colors).");

        var hud = new VignetteHudState(
            VignettePill: "01 / 05 · Prompt to Candidate",
            VignetteTitle: "From Wave Brief to Live Candidate (r1)",
            CaptionText: "Verify styled 1080p off-screen capture with HUD cursor, spotlight, and lower-third caption.",
            RevisionBadge: "Rev r1",
            RevisionDetail: "895 mm · 700 cm2 · AR 9.6",
            CursorX: 960f,
            CursorY: 500f,
            ShowCursor: true,
            ClickRippleProgress: 0.45f,
            ClickRippleX: 960f,
            ClickRippleY: 500f,
            SpotlightRect: new SKRect(660f, 150f, 1200f, 520f),
            SpotlightLabel: "? Explain Card",
            ClipProgress01: 0.5f,
            IntroSlateAlpha01: 0f);
        VignetteHudCompositor.CompositeInPlace(frame, hud);

        // Verify lower-third teal pill (#006C67) is present across the bottom-left pill band (y=972, x=68..220)
        // and NOT flipped to the top mirror band (y=108).
        int bottomTealPixels = CountTealPillPixels(frame, OffscreenStudioStage.PixelWidth, y: 972, xStart: 68, xEnd: 220);
        int topTealPixels = CountTealPillPixels(frame, OffscreenStudioStage.PixelWidth, y: 108, xStart: 68, xEnd: 220);
        if (bottomTealPixels < 20 || bottomTealPixels <= topTealPixels)
        {
            throw new InvalidOperationException(
                $"Lower-third teal vignette pill missing or inverted: bottomTealPixels={bottomTealPixels}, topTealPixels={topTealPixels}.");
        }

        // Verify vector cursor rendered bright white body near (964, 514)
        var cursorRgb = SampleRgb(frame, OffscreenStudioStage.PixelWidth, x: 964, y: 514);
        if (cursorRgb.R < 150 && cursorRgb.G < 150 && cursorRgb.B < 150)
            throw new InvalidOperationException($"Vector HUD cursor did not render visibly at (964,514): rgb=({cursorRgb.R},{cursorRgb.G},{cursorRgb.B}).");

        IntPtr fgAfter = OffscreenStudioStage.GetActiveForegroundWindow();
        bool stageStoleFocus = stage.WasEverActivated ||
            stage.IsHostWindowActive ||
            (stage.StageWindowHandle != IntPtr.Zero && fgAfter == stage.StageWindowHandle) ||
            (fgBefore != IntPtr.Zero && fgAfter != IntPtr.Zero && fgBefore != fgAfter && OffscreenStudioStage.GetForegroundProcessId() == (uint)Environment.ProcessId);
        if (stageStoleFocus)
            throw new InvalidOperationException($"Off-screen stage stole OS foreground focus (before=0x{fgBefore:X}, after=0x{fgAfter:X}, stageHwnd=0x{stage.StageWindowHandle:X}, activated={stage.WasEverActivated}).");
    }

    private static void CheckSpeechAndMediaFoundationMuxer()
    {
        IntPtr fgBefore = OffscreenStudioStage.GetActiveForegroundWindow();
        string tempDir = TestTemp.NewDirectory("cfdw-vignette-test-");
        try
        {
            string mp4Path = Path.Combine(tempDir, "mini-teaser.mp4");
            string srtPath = Path.Combine(tempDir, "mini-teaser.srt");

            using var stage = new OffscreenStudioStage(ThemeVariant.Dark);
            var clip = VignetteDirectorRunner.RecordMiniVerificationClip(
                stage,
                mp4Path,
                srtPath,
                narrationText: "CFD Workbench records 1080p narrated hydrofoil vignettes off-screen.");

            if (clip.UsedSpeechFallback)
                throw new InvalidOperationException("Expected real Windows SAPI speech synthesis on this host, but fallback audio was used.");
            if (!(clip.AudioRms > 0.005))
                throw new InvalidOperationException($"Synthesized SAPI speech PCM appears silent (rms={clip.AudioRms:0.0000}).");
            if (!(clip.DurationSeconds > 0.5) || !(clip.DurationSeconds < VignetteDirectorRunner.HardDurationCapSeconds))
                throw new InvalidOperationException($"Unexpected mini clip duration: {clip.DurationSeconds:0.2} s.");

            if (!File.Exists(mp4Path))
                throw new InvalidOperationException("MediaFoundationMp4Muxer did not write the MP4 file.");
            var boxes = MediaFoundationMp4Muxer.VerifyMp4Structure(mp4Path);
            if (!boxes.HasFtyp || !boxes.HasMoov || !boxes.HasMdat)
                throw new InvalidOperationException($"MP4 missing required ISO BMFF atoms (ftyp={boxes.HasFtyp}, moov={boxes.HasMoov}, mdat={boxes.HasMdat}, boxes=[{string.Join(",", boxes.TopLevelBoxes)}]).");
            if (boxes.FileBytes < 25_000)
                throw new InvalidOperationException($"MP4 file unexpectedly small ({boxes.FileBytes} bytes < 25 KB).");

            if (!File.Exists(srtPath))
                throw new InvalidOperationException("SRT subtitle file was not created.");
            string srt = File.ReadAllText(srtPath);
            if (!srt.Contains("00:00:00,000 -->", StringComparison.Ordinal) ||
                !srt.Contains("CFD Workbench records 1080p", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"SRT content malformed: '{srt}'.");
            }

            // Decode frame 0 back from the H.264 stream via Media Foundation IMFSourceReader to prove
            // the encoded video is genuinely playable, 1920x1080, non-blank, and right-side-up!
            bool decoded = MediaFoundationMp4Muxer.TryDecodeFirstVideoFrameTopDown(
                mp4Path,
                out int decW,
                out int decH,
                out byte[] decodedFrame);
            if (!decoded || decW != OffscreenStudioStage.PixelWidth || decH != OffscreenStudioStage.PixelHeight)
                throw new InvalidOperationException($"IMFSourceReader failed to decode 1920x1080 H.264 frame 0 (decoded={decoded}, size={decW}x{decH}).");

            int decodedDistinct = CountDistinctSampledColors(decodedFrame, decW, decH);
            if (decodedDistinct < 15)
                throw new InvalidOperationException($"Decoded H.264 frame 0 appears blank (only {decodedDistinct} distinct colors).");

            // Check right-side-up orientation on decoded H.264 frame 0:
            // Lower-third teal pill sits at y=972 (x=68..220); if encoded upside-down, it would be at y=108 instead!
            int decBottomTeal = CountTealPillPixels(decodedFrame, decW, y: 972, xStart: 68, xEnd: 220);
            int decTopTeal = CountTealPillPixels(decodedFrame, decW, y: 108, xStart: 68, xEnd: 220);
            if (decBottomTeal < 15 || decBottomTeal <= decTopTeal)
            {
                throw new InvalidOperationException(
                    $"Decoded H.264 frame 0 appears upside-down or corrupted: bottomTealPixels={decBottomTeal}, topTealPixels={decTopTeal}.");
            }

            IntPtr fgAfter = OffscreenStudioStage.GetActiveForegroundWindow();
            bool stageStoleFocus = stage.WasEverActivated ||
                stage.IsHostWindowActive ||
                (stage.StageWindowHandle != IntPtr.Zero && fgAfter == stage.StageWindowHandle) ||
                (fgBefore != IntPtr.Zero && fgAfter != IntPtr.Zero && fgBefore != fgAfter && OffscreenStudioStage.GetForegroundProcessId() == (uint)Environment.ProcessId);
            if (stageStoleFocus)
                throw new InvalidOperationException($"Mini clip recording stole OS foreground focus (before=0x{fgBefore:X}, after=0x{fgAfter:X}, stageHwnd=0x{stage.StageWindowHandle:X}, activated={stage.WasEverActivated}).");

            // BLK-L1-01 boundary guard: verify out-of-range PCM and frame slices throw before any unmanaged Buffer.MemoryCopy.
            string boundsMp4 = Path.Combine(tempDir, "bounds-check.mp4");
            using (var boundsMuxer = new MediaFoundationMp4Muxer(boundsMp4))
            {
                bool rejectedPcmSlice = false;
                try { boundsMuxer.WriteAudioPcmSlice(new byte[16], offset: 8, count: 16); }
                catch (ArgumentOutOfRangeException) { rejectedPcmSlice = true; }
                if (!rejectedPcmSlice)
                    throw new InvalidOperationException("WriteAudioPcmSlice failed to reject out-of-bounds (offset + count > Length) slice.");

                bool rejectedShortFrame = false;
                try { boundsMuxer.WriteVideoFrame(new byte[128], frameIndex: 0); }
                catch (ArgumentException) { rejectedShortFrame = true; }
                if (!rejectedShortFrame)
                    throw new InvalidOperationException("WriteVideoFrame failed to reject undersized frame buffer.");
            }
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); }
            catch (IOException) { }
        }
    }

    private static int CountDistinctSampledColors(byte[] bgra, int width, int height)
    {
        var set = new HashSet<int>();
        int stride = width * 4;
        for (int y = 0; y < height; y += 16)
        {
            int row = y * stride;
            for (int x = 0; x < width; x += 16)
            {
                int i = row + x * 4;
                int key = ((bgra[i + 2] >> 3) << 10) | ((bgra[i + 1] >> 3) << 5) | (bgra[i] >> 3);
                set.Add(key);
            }
        }
        return set.Count;
    }

    private static int CountTealPillPixels(byte[] bgra, int width, int y, int xStart, int xEnd)
    {
        int count = 0;
        int row = y * width * 4;
        for (int x = xStart; x <= xEnd; x++)
        {
            int i = row + x * 4;
            byte b = bgra[i];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];
            if (g > r + 20 && b > r + 15 && g >= 60)
                count++;
        }
        return count;
    }

    private static (byte R, byte G, byte B) SampleRgb(byte[] bgra, int width, int x, int y)
    {
        int i = (y * width + x) * 4;
        return (bgra[i + 2], bgra[i + 1], bgra[i]);
    }
}

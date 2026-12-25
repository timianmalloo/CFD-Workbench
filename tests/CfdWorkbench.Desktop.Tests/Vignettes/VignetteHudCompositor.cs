using SkiaSharp;

namespace CfdWorkbench.Desktop.Tests.Vignettes;

/// <summary>Per-frame HUD state composited onto a 1920x1080 BGRA32 frame by <see cref="VignetteHudCompositor"/>.</summary>
public sealed record VignetteHudState(
    string VignettePill,
    string VignetteTitle,
    string CaptionText,
    string RevisionBadge,
    string? RevisionDetail,
    float CursorX,
    float CursorY,
    bool ShowCursor,
    float ClickRippleProgress,
    float ClickRippleX,
    float ClickRippleY,
    SKRect? SpotlightRect,
    string? SpotlightLabel,
    float ClipProgress01,
    float IntroSlateAlpha01);

/// <summary>
/// High-contrast SkiaSharp broadcast HUD compositor operating directly in-place on a 1920x1080
/// top-down BGRA32 frame buffer: draws cubic-eased vector cursor, click ripple pulse, control
/// spotlight frame, revision badge, lower-third narration caption bar, and opening title badge.
/// </summary>
public static class VignetteHudCompositor
{
    public const int Width = OffscreenStudioStage.PixelWidth;
    public const int Height = OffscreenStudioStage.PixelHeight;

    private static readonly SKColor TealPrimary = new(0x00, 0x6C, 0x67, 0xFF);
    private static readonly SKColor TealAccent = new(0x88, 0xD8, 0xC6, 0xFF);
    private static readonly SKColor SlateFill = new(0x14, 0x20, 0x24, 0xE2);
    private static readonly SKColor BadgeFill = new(0x12, 0x23, 0x28, 0xEB);
    private static readonly SKColor InkLight = new(0xF1, 0xF6, 0xF7, 0xFF);
    private static readonly SKColor InkMuted = new(0xB4, 0xC9, 0xCE, 0xFF);
    private static readonly SKColor BorderTeal = new(0x88, 0xD8, 0xC6, 0x7A);

    public static float EaseInOutCubic(float t)
    {
        float u = Math.Clamp(t, 0f, 1f);
        return u < 0.5f
            ? 4f * u * u * u
            : 1f - MathF.Pow(-2f * u + 2f, 3f) * 0.5f;
    }

    public static (float X, float Y) InterpolateCursor(float x0, float y0, float x1, float y1, float t)
    {
        float e = EaseInOutCubic(t);
        return (x0 + (x1 - x0) * e, y0 + (y1 - y0) * e);
    }

    /// <summary>Composites all broadcast HUD layers onto <paramref name="bgraBuffer"/> in-place.</summary>
    public static unsafe void CompositeInPlace(byte[] bgraBuffer, VignetteHudState hud)
    {
        const int expectedLen = Width * Height * 4;
        if (bgraBuffer.Length < expectedLen)
            throw new ArgumentException($"BGRA buffer must be at least {expectedLen} bytes.", nameof(bgraBuffer));

        var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        fixed (byte* ptr = bgraBuffer)
        {
            using var surface = SKSurface.Create(info, (IntPtr)ptr, Width * 4);
            if (surface is null)
                throw new InvalidOperationException("Failed to create SkiaSharp surface over BGRA32 frame buffer.");
            var canvas = surface.Canvas;

            if (hud.SpotlightRect is { } spot && spot.Width > 4f && spot.Height > 4f)
                DrawSpotlight(canvas, spot, hud.SpotlightLabel);

            DrawRevisionBadge(canvas, hud.RevisionBadge, hud.RevisionDetail);
            DrawLowerThird(canvas, hud);

            if (hud.IntroSlateAlpha01 > 0.01f)
                DrawIntroTitleSlate(canvas, hud.VignettePill, hud.VignetteTitle, hud.IntroSlateAlpha01);

            if (hud.ClickRippleProgress is > 0f and < 1f)
                DrawClickRipple(canvas, hud.ClickRippleX, hud.ClickRippleY, hud.ClickRippleProgress);

            if (hud.ShowCursor)
                DrawVectorCursor(canvas, hud.CursorX, hud.CursorY);

            canvas.Flush();
        }
    }

    private static void DrawSpotlight(SKCanvas canvas, SKRect rect, string? label)
    {
        var padded = new SKRect(rect.Left - 5f, rect.Top - 5f, rect.Right + 5f, rect.Bottom + 5f);
        using var outerGlow = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 6f,
            Color = new SKColor(0x88, 0xD8, 0xC6, 0x45)
        };
        using var border = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.25f,
            Color = TealAccent
        };
        canvas.DrawRoundRect(padded, 8f, 8f, outerGlow);
        canvas.DrawRoundRect(padded, 8f, 8f, border);

        if (!string.IsNullOrWhiteSpace(label))
        {
            using var txt = CreateTextPaint(15f, bold: true, TealAccent, SKTextAlign.Left);
            float textWidth = txt.MeasureText(label);
            float pillW = textWidth + 20f;
            float pillH = 28f;
            float px = Math.Clamp(padded.Left, 18f, Width - pillW - 18f);
            float py = padded.Top >= 46f ? padded.Top - pillH - 6f : padded.Bottom + 8f;
            var pillRect = new SKRect(px, py, px + pillW, py + pillH);

            using var bg = new SKPaint { IsAntialias = true, Color = BadgeFill };
            using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.25f, Color = TealAccent };
            canvas.DrawRoundRect(pillRect, 6f, 6f, bg);
            canvas.DrawRoundRect(pillRect, 6f, 6f, stroke);
            canvas.DrawText(label, px + 10f, py + 19.5f, txt);
        }
    }

    private static void DrawRevisionBadge(SKCanvas canvas, string badge, string? detail)
    {
        if (string.IsNullOrWhiteSpace(badge)) return;

        using var badgePaint = CreateTextPaint(16f, bold: true, InkLight, SKTextAlign.Left);
        using var detailPaint = CreateTextPaint(14f, bold: false, InkMuted, SKTextAlign.Left);

        float badgeW = badgePaint.MeasureText(badge);
        float detailW = string.IsNullOrWhiteSpace(detail) ? 0f : detailPaint.MeasureText(detail) + 14f;
        float totalW = 28f + badgeW + detailW + 18f;
        float totalH = 38f;
        float x = Width - totalW - 24f;
        float y = 44f;
        var rect = new SKRect(x, y, x + totalW, y + totalH);

        using var bg = new SKPaint { IsAntialias = true, Color = BadgeFill };
        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = BorderTeal };
        canvas.DrawRoundRect(rect, 9f, 9f, bg);
        canvas.DrawRoundRect(rect, 9f, 9f, border);

        using var dotPaint = new SKPaint { IsAntialias = true, Color = TealAccent };
        canvas.DrawCircle(x + 16f, y + totalH * 0.5f, 5f, dotPaint);
        canvas.DrawText(badge, x + 28f, y + 24.5f, badgePaint);

        if (!string.IsNullOrWhiteSpace(detail))
        {
            using var sepPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x88, 0xD8, 0xC6, 0x55), StrokeWidth = 1f };
            float sepX = x + 28f + badgeW + 8f;
            canvas.DrawLine(sepX, y + 9f, sepX, y + totalH - 9f, sepPaint);
            canvas.DrawText(detail, sepX + 9f, y + 24f, detailPaint);
        }
    }

    private static void DrawLowerThird(SKCanvas canvas, VignetteHudState hud)
    {
        const float marginX = 48f;
        const float top = 948f;
        const float bottom = 1054f;
        var bar = new SKRect(marginX, top, Width - marginX, bottom);

        using var bg = new SKPaint { IsAntialias = true, Color = SlateFill };
        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, Color = BorderTeal };
        canvas.DrawRoundRect(bar, 12f, 12f, bg);
        canvas.DrawRoundRect(bar, 12f, 12f, border);

        // Vignette pill in top-left of lower-third
        using var pillInk = CreateTextPaint(14.5f, bold: true, InkLight, SKTextAlign.Left);
        string pillText = string.IsNullOrWhiteSpace(hud.VignettePill) ? "CFD-Workbench" : hud.VignettePill;
        float pillW = pillInk.MeasureText(pillText) + 22f;
        var pillRect = new SKRect(bar.Left + 18f, bar.Top + 12f, bar.Left + 18f + pillW, bar.Top + 37f);
        using var pillBg = new SKPaint { IsAntialias = true, Color = TealPrimary };
        canvas.DrawRoundRect(pillRect, 6f, 6f, pillBg);
        canvas.DrawText(pillText, pillRect.Left + 11f, pillRect.Top + 17.5f, pillInk);

        // Brand tag on top-right of lower-third
        using var brandInk = CreateTextPaint(13.5f, bold: false, TealAccent, SKTextAlign.Right);
        canvas.DrawText("CFD-Workbench · Maui 90 kg Wave Foil Showcase", bar.Right - 20f, bar.Top + 29f, brandInk);

        // Narration caption (up to 2 crisp wrapped lines)
        using var capInk = CreateTextPaint(21.5f, bold: false, InkLight, SKTextAlign.Left);
        float maxCapWidth = bar.Width - 36f;
        var lines = WrapText(hud.CaptionText ?? "", capInk, maxCapWidth, maxLines: 2);
        float baselineY = lines.Count <= 1 ? bar.Top + 74f : bar.Top + 64f;
        for (int i = 0; i < lines.Count; i++)
        {
            canvas.DrawText(lines[i], bar.Left + 18f, baselineY + i * 26f, capInk);
        }

        // Subtle clip progress bar along bottom edge
        float prog = Math.Clamp(hud.ClipProgress01, 0f, 1f);
        float trackLeft = bar.Left + 14f;
        float trackRight = bar.Right - 14f;
        float trackY = bar.Bottom - 6f;
        using var trackPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x88, 0xD8, 0xC6, 0x33), StrokeWidth = 3f, StrokeCap = SKStrokeCap.Round };
        using var fillPaint = new SKPaint { IsAntialias = true, Color = TealAccent, StrokeWidth = 3f, StrokeCap = SKStrokeCap.Round };
        canvas.DrawLine(trackLeft, trackY, trackRight, trackY, trackPaint);
        canvas.DrawLine(trackLeft, trackY, trackLeft + (trackRight - trackLeft) * prog, trackY, fillPaint);
    }

    private static void DrawIntroTitleSlate(SKCanvas canvas, string pill, string title, float alpha01)
    {
        byte a = (byte)Math.Clamp((int)(alpha01 * 235f), 0, 235);
        byte textA = (byte)Math.Clamp((int)(alpha01 * 255f), 0, 255);
        var card = new SKRect(56f, 64f, 820f, 174f);
        using var bg = new SKPaint { IsAntialias = true, Color = new SKColor(0x10, 0x1D, 0x21, a) };
        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, Color = new SKColor(0x88, 0xD8, 0xC6, textA) };
        canvas.DrawRoundRect(card, 12f, 12f, bg);
        canvas.DrawRoundRect(card, 12f, 12f, border);

        using var pillPaint = CreateTextPaint(15f, bold: true, new SKColor(0x88, 0xD8, 0xC6, textA), SKTextAlign.Left);
        using var titlePaint = CreateTextPaint(26f, bold: true, new SKColor(0xF5, 0xFA, 0xFB, textA), SKTextAlign.Left);
        canvas.DrawText(pill, card.Left + 22f, card.Top + 36f, pillPaint);
        canvas.DrawText(title, card.Left + 22f, card.Top + 78f, titlePaint);
    }

    private static void DrawClickRipple(SKCanvas canvas, float x, float y, float progress01)
    {
        float p = Math.Clamp(progress01, 0f, 1f);
        float radius = 8f + 28f * (1f - MathF.Pow(1f - p, 2f));
        byte strokeAlpha = (byte)Math.Clamp((int)((1f - p) * 230f), 0, 230);
        byte fillAlpha = (byte)Math.Clamp((int)((1f - p) * 75f), 0, 75);

        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(0x88, 0xD8, 0xC6, fillAlpha) };
        using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3f, Color = new SKColor(0x88, 0xD8, 0xC6, strokeAlpha) };
        canvas.DrawCircle(x, y, radius, fill);
        canvas.DrawCircle(x, y, radius, ring);
    }

    private static void DrawVectorCursor(SKCanvas canvas, float x, float y)
    {
        using var path = new SKPath();
        path.MoveTo(x, y);
        path.LineTo(x, y + 27f);
        path.LineTo(x + 7.5f, y + 20.5f);
        path.LineTo(x + 12.5f, y + 31f);
        path.LineTo(x + 16.5f, y + 29f);
        path.LineTo(x + 11.5f, y + 18.5f);
        path.LineTo(x + 20.5f, y + 18.5f);
        path.Close();

        using var shadowPath = new SKPath();
        shadowPath.AddPath(path, 2f, 3f);
        using var shadowPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(0, 0, 0, 115) };
        using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(0xFA, 0xFD, 0xFD, 0xFF) };
        using var outlinePaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, StrokeJoin = SKStrokeJoin.Round, Color = new SKColor(0x09, 0x26, 0x28, 0xFF) };
        using var tipAccent = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = TealPrimary };

        canvas.DrawPath(shadowPath, shadowPaint);
        canvas.DrawPath(path, fillPaint);
        canvas.DrawPath(path, outlinePaint);
        canvas.DrawCircle(x + 4.5f, y + 11f, 2.2f, tipAccent);
    }

    private static SKPaint CreateTextPaint(float size, bool bold, SKColor color, SKTextAlign align)
    {
        var style = bold ? SKFontStyle.Bold : SKFontStyle.Normal;
        var typeface = SKTypeface.FromFamilyName("Segoe UI", style) ?? SKTypeface.Default;
        return new SKPaint
        {
            IsAntialias = true,
            SubpixelText = true,
            Typeface = typeface,
            TextSize = size,
            TextAlign = align,
            Color = color
        };
    }

    private static List<string> WrapText(string text, SKPaint paint, float maxWidth, int maxLines)
    {
        var result = new List<string>(maxLines);
        if (string.IsNullOrWhiteSpace(text)) return result;
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string current = "";
        for (int i = 0; i < words.Length; i++)
        {
            string candidate = current.Length == 0 ? words[i] : current + " " + words[i];
            if (paint.MeasureText(candidate) <= maxWidth)
            {
                current = candidate;
            }
            else
            {
                if (result.Count == maxLines - 1)
                {
                    while (current.Length > 3 && paint.MeasureText(current + "…") > maxWidth)
                        current = current[..^1].TrimEnd();
                    result.Add(current + "…");
                    return result;
                }
                if (current.Length > 0) result.Add(current);
                current = words[i];
            }
        }
        if (current.Length > 0) result.Add(current);
        return result;
    }
}

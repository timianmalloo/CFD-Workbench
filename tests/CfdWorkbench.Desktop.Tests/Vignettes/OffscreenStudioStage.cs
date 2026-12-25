using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CfdWorkbench.Core.Explain;
using CfdWorkbench.Desktop.Common;
using CfdWorkbench.Desktop.Shell;

namespace CfdWorkbench.Desktop.Tests.Vignettes;

/// <summary>
/// Zero-focus-theft, off-screen 1920x1080 (1536x864 DIP at 120 DPI) Avalonia rendering stage
/// hosting a full <see cref="ShellHost"/> plus an inline overlay <see cref="Canvas"/> for
/// crisp capture of <see cref="ExplainFlyoutButton"/> cards, tooltips, and scorecards inside
/// <see cref="RenderTargetBitmap"/> frames without ever calling <c>Window.Show()</c> or
/// touching OS foreground focus or the physical cursor.
/// </summary>
public sealed class OffscreenStudioStage : IDisposable
{
    public const int LogicalWidth = 1536;
    public const int LogicalHeight = 864;
    public const int PixelWidth = 1920;
    public const int PixelHeight = 1080;
    public const double RenderDpi = 120.0;
    public const double DipToPixelScale = RenderDpi / 96.0;

    private readonly Window unshownHostWindow;
    private readonly Grid stageRoot;
    private readonly Canvas overlayLayer;
    private readonly RenderTargetBitmap reusableBitmap;
    private bool disposed;

    public WorkbenchController Controller { get; }
    public ShellHost Host { get; }
    public IntPtr StageWindowHandle { get; }
    public bool IsHostWindowActive => unshownHostWindow.IsActive;
    public bool WasEverActivated { get; private set; }

    public OffscreenStudioStage(ThemeVariant? theme = null)
    {
        Controller = new WorkbenchController();
        Host = new ShellHost(Controller);
        Host.ShowMenuBar();

        overlayLayer = new Canvas
        {
            Name = "VignetteOverlayLayer",
            IsHitTestVisible = false,
            Background = Brushes.Transparent,
            Width = LogicalWidth,
            Height = LogicalHeight
        };

        stageRoot = new Grid
        {
            Width = LogicalWidth,
            Height = LogicalHeight,
            Children = { Host, overlayLayer }
        };
        stageRoot.Bind(Panel.BackgroundProperty, stageRoot.GetResourceObservable("AppBackgroundBrush"));

        unshownHostWindow = new Window
        {
            Width = LogicalWidth,
            Height = LogicalHeight,
            ShowActivated = false,
            ShowInTaskbar = false,
            CanResize = false,
            Focusable = false,
            SystemDecorations = SystemDecorations.None,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Position = new PixelPoint(-32000, -32000),
            RequestedThemeVariant = theme ?? ThemeVariant.Dark,
            Content = stageRoot
        };

        // Mark the hidden off-screen Win32 HWND non-activating and tool-only BEFORE Show() so
        // Windows never activates it, never moves OS foreground focus, and never shows it in
        // the taskbar or Alt+Tab, while Avalonia still attaches Styles.axaml and DockControl.
        unshownHostWindow.Activated += (_, _) => WasEverActivated = true;
        StageWindowHandle = unshownHostWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        ApplyWin32NoActivateStyle(unshownHostWindow);
        unshownHostWindow.Show();
        if (StageWindowHandle == IntPtr.Zero)
            StageWindowHandle = unshownHostWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        Host.RefreshPanes();
        Settle(passes: 4);
        reusableBitmap = new RenderTargetBitmap(
            new PixelSize(PixelWidth, PixelHeight),
            new Vector(RenderDpi, RenderDpi));
    }

    /// <summary>Returns the current Win32 foreground window handle for zero-focus-theft assertions.</summary>
    public static IntPtr GetActiveForegroundWindow() =>
        OperatingSystem.IsWindows() ? GetForegroundWindow() : IntPtr.Zero;

    /// <summary>Returns the Win32 process ID owning the current OS foreground window.</summary>
    public static uint GetForegroundProcessId()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return 0;
        _ = GetWindowThreadProcessId(fg, out uint pid);
        return pid;
    }

    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExTransparent = 0x00000020L;

    private static void ApplyWin32NoActivateStyle(Window window)
    {
        if (!OperatingSystem.IsWindows()) return;
        IntPtr hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero) return;
        IntPtr exStyle = GetWindowLongPtr(hwnd, GwlExStyle);
        IntPtr nextStyle = new(exStyle.ToInt64() | WsExToolWindow | WsExNoActivate | WsExTransparent);
        SetWindowLongPtr(hwnd, GwlExStyle, nextStyle);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    /// <summary>Pumps UI jobs and performs full measure/arrange layout passes off-screen.</summary>
    public void Settle(int passes = 3)
    {
        var size = new Size(LogicalWidth, LogicalHeight);
        var rect = new Rect(0, 0, LogicalWidth, LogicalHeight);
        for (int i = 0; i < Math.Max(1, passes); i++)
        {
            Dispatcher.UIThread.RunJobs();
            unshownHostWindow.Measure(size);
            unshownHostWindow.Arrange(rect);
            stageRoot.Measure(size);
            stageRoot.Arrange(rect);
            unshownHostWindow.UpdateLayout();
        }
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Pumps UI jobs while waiting for a background controller/view task to finish.</summary>
    public void PumpTask(Task task, string what, TimeSpan? timeout = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(20);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (!task.IsCompleted && System.Diagnostics.Stopwatch.GetElapsedTime(start) < limit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(4);
        }
        if (!task.IsCompleted)
            throw new TimeoutException($"{what} did not complete within {limit.TotalSeconds:0.#} s.");
        task.GetAwaiter().GetResult();
        Settle(2);
    }

    /// <summary>Waits until Manual CAD 3D surface generation completes when a foil is open.</summary>
    public void WaitForCadSurface(TimeSpan? timeout = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(12);
        Controller.SurfaceWanted = true;
        Host.RefreshPanes();
        Settle(2);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while ((Controller.Surface is null || Controller.SurfaceUpdating) &&
               System.Diagnostics.Stopwatch.GetElapsedTime(start) < limit)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Host.RefreshPanes();
        Settle(2);
    }

    /// <summary>Clears any inline overlay cards (Explain cards, tooltips, scorecard panels).</summary>
    public void ClearOverlays()
    {
        overlayLayer.Children.Clear();
        Settle(1);
    }

    /// <summary>
    /// Mounts a real Avalonia <see cref="ExplainFlyoutButton.BuildFlyoutCard"/> directly onto the
    /// off-screen overlay canvas at DIP coordinates so it renders crisply inside <see cref="RenderTargetBitmap"/>.
    /// </summary>
    public Border MountExplainCard(
        string topicId,
        double dipX,
        double dipY,
        string? liveContext = null,
        Action<EngineeringExplainTopic>? onAskAiDeeper = null)
    {
        var btn = new ExplainFlyoutButton(
            topicId,
            onAskAiDeeper: onAskAiDeeper ?? (_ => { }),
            liveContextProvider: liveContext is null ? null : () => liveContext);
        var card = btn.BuildFlyoutCard();
        card.BoxShadow = new BoxShadows(new BoxShadow
        {
            Blur = 24,
            Spread = 2,
            OffsetY = 8,
            Color = Color.FromArgb(170, 0, 0, 0)
        });
        card.BorderBrush = new SolidColorBrush(Color.Parse("#88D8C6"));
        card.BorderThickness = new Thickness(1.5);
        card.MaxWidth = 420;

        double clampedX = Math.Clamp(dipX, 24, LogicalWidth - 450);
        double clampedY = Math.Clamp(dipY, 56, LogicalHeight - 380);
        Canvas.SetLeft(card, clampedX);
        Canvas.SetTop(card, clampedY);
        overlayLayer.Children.Add(card);
        Settle(2);
        return card;
    }

    /// <summary>Mounts a real Avalonia <see cref="AiNextActionsBar"/> onto the inline overlay canvas.</summary>
    public AiNextActionsBar MountNextActionsOverlay(
        IReadOnlyList<AiNextActionItem> items,
        string? diagnosis,
        double dipX,
        double dipY,
        double width = 520)
    {
        var bar = new AiNextActionsBar
        {
            Width = width,
            BorderBrush = new SolidColorBrush(Color.Parse("#88D8C6")),
            BorderThickness = new Thickness(1.5),
            BoxShadow = new BoxShadows(new BoxShadow
            {
                Blur = 18,
                Spread = 1,
                OffsetY = 6,
                Color = Color.FromArgb(160, 0, 0, 0)
            })
        };
        bar.BindActions(items, diagnosis);
        Canvas.SetLeft(bar, Math.Clamp(dipX, 24, LogicalWidth - width - 24));
        Canvas.SetTop(bar, Math.Clamp(dipY, 56, LogicalHeight - 220));
        overlayLayer.Children.Add(bar);
        Settle(2);
        return bar;
    }

    /// <summary>Mounts a crisp Avalonia-styled tooltip bubble anchored near a control in DIP space.</summary>
    public Border MountTooltipCard(string title, string detail, double dipX, double dipY)
    {
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#88D8C6"))
        });
        stack.Children.Add(new TextBlock
        {
            Text = detail,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.Parse("#E6EEF0"))
        });
        var border = new Border
        {
            MaxWidth = 340,
            Padding = new Thickness(10, 7),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.Parse("#F0142024")),
            BorderBrush = new SolidColorBrush(Color.Parse("#88D8C6")),
            BorderThickness = new Thickness(1),
            Child = stack,
            BoxShadow = new BoxShadows(new BoxShadow
            {
                Blur = 16,
                OffsetY = 5,
                Color = Color.FromArgb(150, 0, 0, 0)
            })
        };
        Canvas.SetLeft(border, Math.Clamp(dipX, 24, LogicalWidth - 364));
        Canvas.SetTop(border, Math.Clamp(dipY, 52, LogicalHeight - 150));
        overlayLayer.Children.Add(border);
        Settle(2);
        return border;
    }

    /// <summary>Mounts an arbitrary styled Avalonia overlay control (such as the 3-way Revision Goal Scorecard).</summary>
    public void MountCustomOverlay(Control overlay, double dipX, double dipY)
    {
        Canvas.SetLeft(overlay, dipX);
        Canvas.SetTop(overlay, dipY);
        overlayLayer.Children.Add(overlay);
        Settle(2);
    }

    /// <summary>Translates a visual control's center into 1920x1080 output pixel coordinates.</summary>
    public (float X, float Y) GetControlCenterPixels(Visual? visual, float fallbackX = 960f, float fallbackY = 540f)
    {
        if (visual is null || visual.Bounds.Width <= 0 || visual.Bounds.Height <= 0)
            return (fallbackX, fallbackY);
        var centerLocal = new Point(visual.Bounds.Width * 0.5, visual.Bounds.Height * 0.5);
        var inStage = visual.TranslatePoint(centerLocal, stageRoot);
        if (inStage is not { } p)
            return (fallbackX, fallbackY);
        return (
            Math.Clamp((float)(p.X * DipToPixelScale), 16f, PixelWidth - 16f),
            Math.Clamp((float)(p.Y * DipToPixelScale), 16f, PixelHeight - 16f));
    }

    /// <summary>Translates a visual control's bounding rectangle into 1920x1080 output pixel coordinates.</summary>
    public (float Left, float Top, float Right, float Bottom)? GetControlBoundsPixels(Visual? visual)
    {
        if (visual is null || visual.Bounds.Width <= 0 || visual.Bounds.Height <= 0)
            return null;
        var tl = visual.TranslatePoint(new Point(0, 0), stageRoot);
        var br = visual.TranslatePoint(new Point(visual.Bounds.Width, visual.Bounds.Height), stageRoot);
        if (tl is not { } p0 || br is not { } p1)
            return null;
        return (
            Math.Clamp((float)(p0.X * DipToPixelScale), 4f, PixelWidth - 4f),
            Math.Clamp((float)(p0.Y * DipToPixelScale), 4f, PixelHeight - 4f),
            Math.Clamp((float)(p1.X * DipToPixelScale), 4f, PixelWidth - 4f),
            Math.Clamp((float)(p1.Y * DipToPixelScale), 4f, PixelHeight - 4f));
    }

    /// <summary>
    /// Renders the entire 1920x1080 off-screen stage directly into a caller-supplied top-down
    /// BGRA32 byte buffer (<c>1920 * 1080 * 4</c> bytes) via <see cref="RenderTargetBitmap.CopyPixels"/>.
    /// </summary>
    public unsafe void CaptureFrameBgra32(byte[] destination)
    {
        const int expectedLength = PixelWidth * PixelHeight * 4;
        if (destination.Length < expectedLength)
            throw new ArgumentException($"Destination buffer must be at least {expectedLength} bytes.", nameof(destination));

        reusableBitmap.Render(stageRoot);
        fixed (byte* ptr = destination)
        {
            reusableBitmap.CopyPixels(
                new PixelRect(0, 0, PixelWidth, PixelHeight),
                (IntPtr)ptr,
                expectedLength,
                PixelWidth * 4);
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { unshownHostWindow.Close(); } catch { }
        Dispatcher.UIThread.RunJobs();
        reusableBitmap.Dispose();
        Controller.Dispose();
    }
}

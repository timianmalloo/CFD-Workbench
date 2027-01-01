using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using CfdWorkbench.Core;
using CfdWorkbench.Desktop.Shell;
using CfdWorkbench.Persistence;
using System.Globalization;
using System.Text;

namespace CfdWorkbench.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        AppRecording.Run(Environment.GetEnvironmentVariable, record =>
        {
            NativeReviewOptions.Current = NativeReviewOptions.Parse(Environment.GetEnvironmentVariable);
            BuildAvaloniaApp().AfterSetup(_ => AppRecording.WatchDispatcher(record)).StartWithClassicDesktopLifetime(args);
        });
    }

    private static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}

/// <summary>
/// Runs the app with the local app record beside it (FR-006). Whatever fails in the record, the app's behaviour and exit code are those of
/// an app without one: the exit handler is there first, and each way into the record is contained.
/// </summary>
internal static class AppRecording
{
    internal static void Run(Func<string, string?> environment, Action<AppRecord?> app, Action<string>? boundary = null)
    {
        AppRecord? record = null;
        StartupFailure.Install(onCrash: error => record?.Crash(error));
        record = Start(environment, boundary);
        app(record);
        record?.Dispose();
    }

    /// <summary>The record, or null when this start keeps none or it cannot begin.</summary>
    private static AppRecord? Start(Func<string, string?> environment, Action<string>? boundary)
    {
        try
        {
            if (AppRecord.ProductFolder(environment) is not { } folder) return null;
            var record = new AppRecord(folder, App.AppVersion, () => ShellEvents.LastName, AppRecord.MaxBytes, boundary);
            TaskScheduler.UnobservedTaskException += (_, e) => record.Unobserved(e.Exception);
            return record;
        }
        catch (Exception) { return null; }
    }

    /// <summary>An exception in a dispatcher job is recorded where it was thrown; what the app then does is unchanged.</summary>
    internal static void WatchDispatcher(AppRecord? record, Action<string>? boundary = null)
    {
        if (record is null) return;
        try
        {
            boundary?.Invoke("watch");
            Dispatcher.UIThread.UnhandledException += (_, e) => record.Crash(e.Exception);
        }
        catch (Exception) { }   // a start must not end for the record
    }
}

/// <summary>Turns an unhandled exception into a named non-zero exit instead of a runtime abort and an OS crash report.</summary>
public static class StartupFailure
{
    /// <summary>EX_SOFTWARE from sysexits.h: an internal software error.</summary>
    public const int ExitCode = 70;
    public const string Code = "APP-UNHANDLED";
    public const string FailureCode = "APP-CRASH";

    /// <summary>
    /// The first line is always <c>code type</c>. With <paramref name="detail"/> the message and stack follow, for the test harness
    /// (a crash with no frame cannot be diagnosed). The product handler passes false: exception text can carry paths
    /// (docs/security/threat-model.md "Crash output").
    /// </summary>
    public static string Describe(object? exceptionObject, bool detail)
    {
        string head = $"{Code} {FailureCode} {exceptionObject?.GetType().FullName ?? "UnknownException"}";
        return detail && exceptionObject is Exception exception ? head + Environment.NewLine + exception : head;
    }

    /// <summary><paramref name="onCrash"/> goes first, because the exit ends every other handler; its failure changes nothing.</summary>
    public static void Install(bool detail = false, Action<object?>? onCrash = null) => AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
    {
        try { onCrash?.Invoke(eventArgs.ExceptionObject); }
        catch (Exception) { }   // the app's own error is the one to report
        Console.Error.WriteLine(Describe(eventArgs.ExceptionObject, detail));
        Console.Error.Flush();
        Environment.Exit(ExitCode);
    };
}

public static class NativeReviewThemes
{
    public static readonly ThemeVariant HighContrast = new("HighContrast", ThemeVariant.Dark);
}

/// <summary>
/// OS-level accessibility preference probes (F-13): High Contrast via Avalonia PlatformSettings and Reduced Motion via
/// Windows SystemParametersInfo (SPI_GETCLIENTAREAANIMATION) alongside review env selectors.
/// </summary>
public static class OsAccessibility
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    internal static Func<bool?>? HighContrastOverride { get; set; }
    internal static Func<bool?>? ReducedMotionOverride { get; set; }

    public static bool IsHighContrast(Avalonia.Platform.IPlatformSettings? settings)
    {
        if (HighContrastOverride?.Invoke() is { } forced) return forced;
        try
        {
            return settings?.GetColorValues().ContrastPreference == Avalonia.Platform.ColorContrastPreference.High;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool IsReducedMotion()
    {
        if (NativeReviewOptions.Current?.ReducedMotion == true) return true;
        if (ReducedMotionOverride?.Invoke() is { } forced) return forced;
        if (OperatingSystem.IsWindows())
        {
            try
            {
                if (SystemParametersInfoW(SpiGetClientAreaAnimation, 0, out bool animationsEnabled, 0))
                    return !animationsEnabled;
            }
            catch (Exception)
            {
                return false;
            }
        }
        return false;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam,
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] out bool pvParam, uint fWinIni);
}

/// <summary>Process-local, review-only selectors. They exercise real controller states and never invent geometry.</summary>
public sealed record NativeReviewOptions(string Persona, int Width, int Height, string State,
    string Theme, bool ReducedMotion, string? Path)
{
    public static NativeReviewOptions? Current { get; internal set; }

    public static NativeReviewOptions? Parse(Func<string, string?> read)
    {
        var enabled = read("CFDW_REVIEW_MODE");
        if (enabled is null) return null;
        if (enabled != "1") throw new ArgumentException("CFDW_REVIEW_MODE must be 1");
        var persona = read("CFDW_REVIEW_PERSONA") ?? "designer";
        if (persona is not ("designer" or "keyboard" or "screen-reader" or "dense"))
            throw new ArgumentException("Unknown review persona");
        var size = (read("CFDW_REVIEW_SIZE") ?? "1280x800").Split('x');
        if (size.Length != 2 || !int.TryParse(size[0], NumberStyles.None, CultureInfo.InvariantCulture, out int width) ||
            !int.TryParse(size[1], NumberStyles.None, CultureInfo.InvariantCulture, out int height) ||
            width is < 1024 or > 2560 || height is < 700 or > 1600)
            throw new ArgumentException("Review window must be within 1024x700 and 2560x1600");
        var state = read("CFDW_REVIEW_STATE") ?? "example";
        if (state is not ("empty" or "example" or "invalid-input" or "refused-open" or
            "file" or "import" or "recovery" or "not-assessed" or "invalid-geometry"))
            throw new ArgumentException("Unknown review state");
        var theme = read("CFDW_REVIEW_THEME") ?? "system";
        if (theme is not ("system" or "light" or "dark" or "high-contrast"))
            throw new ArgumentException("Unknown review theme");
        var motion = read("CFDW_REVIEW_REDUCED_MOTION") ?? "0";
        if (motion is not ("0" or "1")) throw new ArgumentException("Review motion selector must be 0 or 1");
        var path = read("CFDW_REVIEW_PATH");
        if (state is "import" or "not-assessed" or "invalid-geometry" && (path is null || !path.EndsWith(".foil", StringComparison.OrdinalIgnoreCase)) ||
            state == "recovery" && (path is null || !NativeProject.IsProjectPath(path)) ||
            state == "file" && (path is null || !(path.EndsWith(".foil", StringComparison.OrdinalIgnoreCase) ||
                NativeProject.IsProjectPath(path))))
            throw new ArgumentException("Review state requires a matching real source path");
        if (persona == "dense" && state != "file") throw new ArgumentException("Dense review requires a real certified file");
        return new(persona, width, height, state, theme, motion == "1", path);
    }

    public async Task ApplyStateAsync(WorkbenchController workbench)
    {
        if (State == "empty") return;
        if (State is "not-assessed" or "invalid-geometry")
        {
            var bytes = await CfdWorkbench.Cli.Cli.ReadFoilBoundedAsync(Path!);
            var parsed = FoilSource.Parse(bytes);
            var expected = State == "not-assessed" ? GeometryStatus.NotAssessed : GeometryStatus.Invalid;
            if (!parsed.IsParsed || Geometry.Assess(parsed).Status != expected)
                throw new ArgumentException($"Review source did not produce {expected} geometry");
            await workbench.OpenFoilAsync(bytes, Path!);
            if (workbench.PendingOriginal is null || workbench.Inspection is not null)
                throw new InvalidOperationException($"{expected} source was not retained without acceptance");
            return;
        }
        if (State is "file" or "import" or "recovery")
        {
            await workbench.OpenPathAsync(Path!);
            if (State == "file" && workbench.Inspection?.Geometry.Status != GeometryStatus.Certified)
                throw new ArgumentException("Review file did not yield certified accepted geometry");
            if (Persona == "dense" && workbench.Inspection is { } dense &&
                dense.Authored.Assignments.Count + dense.Authored.Rails.Sum(rail => rail.Controls.Count) < 16)
                throw new ArgumentException("Dense review file has fewer than 16 actual station/control annotations");
            if (State == "import" && workbench.PendingCandidate is null)
                throw new ArgumentException("Review source did not produce an explicit-ID import candidate");
            if (State == "recovery" && !workbench.HasRecovery)
                throw new ArgumentException("Review project had no separate recovery offer");
            return;
        }
        await workbench.OpenExampleAsync();
        if (State == "refused-open")
        {
            await workbench.OpenFoilAsync(Encoding.UTF8.GetBytes("not FoilDSL"), "Review invalid source");
            if (workbench.PendingOriginal is null || workbench.Inspection?.Geometry.Status != GeometryStatus.Certified)
                throw new InvalidOperationException("Refused-open state did not retain the accepted example");
            return;
        }
    }
}

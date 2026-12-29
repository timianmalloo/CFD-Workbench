using System.Diagnostics;
using System.Globalization;
using System.Text;
using CfdWorkbench.Core.CfdRun;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Studio;

namespace CfdWorkbench.Analysis.Studio;

/// <summary>
/// What the live monitor polls: the run's case directory, the poll period (1 s by default, bounded to [50 ms, 10 s]), the
/// Cl/Cd trend window in iterations, and the extraction request used for in-situ flow snapshots (null: telemetry only).
/// </summary>
public sealed record StudioStreamOptions(string CaseDirectory)
{
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    public int WindowIterations { get; init; } = 100;

    public FlowExtractionRequest? SnapshotRequest { get; init; }
}

/// <summary>
/// One monitor frame. <see cref="Snapshot"/> is set only on the frame where a new wingSurface time appeared and extracted
/// cleanly; <see cref="SnapshotNote"/> says why a new time did not extract (a file still being written, for example).
/// </summary>
public sealed record StudioStreamFrame(
    int Sequence,
    double ElapsedSeconds,
    string State,
    FlowRunTelemetry Telemetry,
    FlowArtifactBundle? Snapshot,
    string? SnapshotNote,
    string Summary)
{
    /// <summary>The followed case's wall treatment; null when the monitor was not told.</summary>
    public WallTreatmentKind? WallTreatment { get; init; }
}

/// <summary>The end of a monitor run: how many frames were reported, for how long, and the last frame.</summary>
public sealed record StudioStreamResult(int FramesReported, double ElapsedSeconds, string State, StudioStreamFrame? LastFrame);

/// <summary>
/// The 1 Hz in-situ run monitor (ADR-0016): polls an active OpenFOAM case with delete- and write-sharing readers (the solver
/// keeps writing), reports residual drops, the Cl/Cd window trend, y+ statistics, elapsed time and fresh flow snapshots
/// through <see cref="IProgress{T}"/>, and stops cleanly on cancellation (the poll wait and the extraction both observe the
/// token, so a stop lands within one poll period plus one extraction phase, far inside 5 s).
/// </summary>
public sealed class StudioInSituStreamer
{
    private readonly StudioStreamOptions options;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private int sequence;
    private string? lastSnapshotTime;

    public StudioInSituStreamer(StudioStreamOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.CaseDirectory);
        if (options.PollInterval < TimeSpan.FromMilliseconds(50) || options.PollInterval > TimeSpan.FromSeconds(10))
            throw new ContractError("STU-STREAM-INTERVAL", "The monitor polls between every 50 ms and every 10 s.");
        if (options.WindowIterations < 1) throw new ContractError("STU-STREAM-WINDOW", "The trend window needs at least one iteration.");
        this.options = options;
    }

    /// <summary>One synchronous poll of the case.</summary>
    public StudioStreamFrame Poll(CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var telemetry = Directory.Exists(options.CaseDirectory)
            ? FlowArtifactExtractor.ReadTelemetry(options.CaseDirectory, options.WindowIterations)
            : new FlowRunTelemetry(null, 0, new Dictionary<string, double>(), new Dictionary<string, double>(), null, null, null, null, null, null, null, null);
        FlowArtifactBundle? snapshot = null;
        string? note = null;
        if (options.SnapshotRequest is { } request && telemetry.LatestSurfaceTime is { } time && !string.Equals(time, lastSnapshotTime, StringComparison.Ordinal))
        {
            try
            {
                snapshot = FlowArtifactExtractor.Extract(request with { CaseDirectory = options.CaseDirectory, IsInSituCheckpoint = true }, cancellation);
                lastSnapshotTime = time;
            }
            catch (ContractError error)
            {
                note = "Flow snapshot at iteration " + time + " is not ready yet: " + error.Message;
            }
            catch (IOException error)
            {
                note = "Flow snapshot at iteration " + time + " could not be read yet: " + error.Message;
            }
        }
        bool running = telemetry.Iteration > 0 || telemetry.LatestSurfaceTime is not null;
        return new StudioStreamFrame(++sequence, clock.Elapsed.TotalSeconds, running ? "running" : "waiting", telemetry, snapshot, note,
            Describe(telemetry, running, options.SnapshotRequest?.WallTreatment)) { WallTreatment = options.SnapshotRequest?.WallTreatment };
    }

    /// <summary>Polls every <see cref="StudioStreamOptions.PollInterval"/> until <paramref name="cancellation"/> fires, then returns the stopped result.</summary>
    public async Task<StudioStreamResult> RunAsync(IProgress<StudioStreamFrame> progress, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var started = Stopwatch.StartNew();
        int frames = 0;
        StudioStreamFrame? last = null;
        try
        {
            while (true)
            {
                last = Poll(cancellation);
                progress.Report(last);
                frames++;
                await Task.Delay(options.PollInterval, cancellation).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // The requested stop: the loop ends here and the result below reports it.
        }
        return new StudioStreamResult(frames, started.Elapsed.TotalSeconds, "stopped", last);
    }

    private static string Describe(FlowRunTelemetry telemetry, bool running, WallTreatmentKind? treatment)
    {
        if (!running) return "Waiting for the solver to write its first results.";
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Iteration {telemetry.Iteration}");
        if (telemetry.Cl is { } cl) text.Append(CultureInfo.InvariantCulture, $" · Cl {cl:0.0000}");
        if (telemetry.Cd is { } cd) text.Append(CultureInfo.InvariantCulture, $" · Cd {cd:0.00000}");
        if (telemetry.ClHalfBand is { } band) text.Append(CultureInfo.InvariantCulture, $" · Cl window ±{band:0.0000}");
        if (telemetry.ResidualDropOrders.Count > 0)
            text.Append(CultureInfo.InvariantCulture, $" · residuals down {telemetry.ResidualDropOrders.Values.Min():0.0} orders or more");
        if (telemetry.YPlusMax is { } yMax) text.Append(CultureInfo.InvariantCulture, $" · y+ max {yMax:0.00} ({WallTreatmentText.Of(treatment)})");
        return text.Append('.').ToString();
    }
}

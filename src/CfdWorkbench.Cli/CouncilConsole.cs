using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.WingDesign;

namespace CfdWorkbench.Cli;

/// <summary>
/// The live side of <c>wing council</c>: who is asked, what each model does and for how long, a way to drop one of them, and the
/// facts of each stage on disk before the next stage spends anything. It writes to the error stream, so a report on the
/// output stream stays clean.
/// </summary>
internal sealed class CouncilConsole : IProgress<CouncilProgressUpdate>
{
    private static readonly string[] Stages = ["open", "collaborate", "disconfirm", "converge"];
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

    private readonly TextWriter output;
    private readonly ISkippableRigorCouncil? council;
    private readonly CouncilBatchConsent consent;
    private readonly Func<string, string> stageFile;
    private readonly Lock gate = new();
    private readonly Stopwatch run = Stopwatch.StartNew();
    private IReadOnlyList<CouncilSeatProgress> seats = [];
    private long heardAt = Stopwatch.GetTimestamp();
    private string lastStates = "";

    /// <param name="stageFile">The path for the facts of one stage.</param>
    public CouncilConsole(TextWriter output, ISkippableRigorCouncil? council, CouncilBatchConsent consent, Func<string, string> stageFile)
    {
        this.output = output;
        this.council = council;
        this.consent = consent;
        this.stageFile = stageFile;
        Line("No time limit is set. " + (council == null ? "Press Ctrl+C to stop."
            : "To drop one model, type skip and its number, then Enter: " + string.Join(", ", consent.Seats.Select((s, i) => $"{i + 1} {s.ModelId.Value}")) +
              ". Ctrl+C stops the whole council."));
    }

    public void Report(CouncilProgressUpdate update)
    {
        lock (gate)
        {
            if (update.StageFacts is { } facts) Save(update.Stage, facts);
            if (update.Seats.Count > 0)
            {
                seats = update.Seats;
                heardAt = Stopwatch.GetTimestamp();
            }
            // A stream reports many times a second. A line is due when a model changes what it does, not when it counts.
            string states = update.Stage + "|" + update.Summary.Split('(')[0] + "|" + string.Join("|", seats.Select(s => Word(s.State)));
            if (states == lastStates || update.StageFacts != null) return;
            lastStates = states;
            Line(update.ConsoleLine is { Length: > 0 } line ? line.Split(" (", 2) is [var head, var tail] && tail.EndsWith("chars)", StringComparison.Ordinal) ? head : line
                : update.Summary);
        }
    }

    /// <summary>One line with every model that the council waits for.</summary>
    public void Tick()
    {
        lock (gate)
        {
            double since = Stopwatch.GetElapsedTime(heardAt).TotalSeconds;
            string[] waiting = [.. seats.Select((s, i) => (Seat: s, Number: i + 1)).Where(x => x.Seat.WaitedSeconds != null)
                .Select(x => $"{x.Number} {x.Seat.ModelId}: {x.Seat.State}, {Clock(x.Seat.WaitedSeconds!.Value + since)}" + (x.Seat.CanSkip ? "" : " (needed)"))];
            if (waiting.Length > 0) Line("Waiting for " + string.Join(" · ", waiting));
        }
    }

    /// <summary>Reads skip commands until the input ends. A pipe works too: <c>tail -f commands.txt | cfd-workbench wing council …</c></summary>
    public void Listen(TextReader commands)
    {
        while (commands.ReadLine() is { } typed) Command(typed);
    }

    internal void Command(string typed)
    {
        string[] words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0 || council == null) return;
        if (words is not ["skip", var name]) { Say("Type skip and the number of a model."); return; }
        int index = int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number - 1
            : consent.Seats.ToList().FindIndex(s => s.ModelId.Value.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || index >= consent.Seats.Count) { Say($"No model {name} in this council."); return; }
        var seat = consent.Seats[index];
        Say(council.TrySkipSeat(consent.ConsentId, seat.ProviderKind) ? $"{seat.ModelId.Value} is skipped. The others go on."
            : $"{seat.ModelId.Value} was not skipped: it is not working now, or it is one of the last two models.");
    }

    private void Say(string text) { lock (gate) Line(text); }

    private void Line(string text) => output.WriteLine($"[{Clock(run.Elapsed.TotalSeconds)}] {text}");

    private static string Word(string state) => state.Split('(')[0].Trim();

    private static string Clock(double seconds) => TimeSpan.FromSeconds(Math.Floor(seconds)).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);

    private void Save(string stage, IReadOnlyList<CouncilFact> facts)
    {
        string path = stageFile($"{Array.IndexOf(Stages, stage) + 1}-{stage}");
        try
        {
            string json = JsonSerializer.Serialize(new
            {
                schemaVersion = 1, artifactKind = "wing-council-stage", stage, consent.ConsentId, consent.Packet.PacketBlake3,
                seats = consent.Seats.Select((s, i) => new { seatId = $"seat-{i + 1}", providerKind = s.ProviderKind.ToString(), modelId = s.ModelId.Value }),
                facts
            }, Wire);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // The next stage costs money, so this one must be on disk first: written, flushed, then moved into place.
            string temp = path + ".tmp";
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(Encoding.UTF8.GetBytes(json));
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            Line($"Stage {stage} ended. Its answers and facts are in {path}" + (CouncilModelTable.MeasuredText(facts) is { } cost ? $" · {cost}" : ""));
        }
        // The answers are paid for and still in memory: a full disk must not end the council.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Line($"The facts of stage {stage} could not be written to {path}. The council goes on.");
        }
    }
}

using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CfdWorkbench.Analysis.Assistant;
using CfdWorkbench.Analysis.WingDesign;
using CfdWorkbench.Core;
using CfdWorkbench.Core.Assistant;
using CfdWorkbench.Core.Notebook;
using CfdWorkbench.Core.Studio;
using CfdWorkbench.Core.WingDesign;
using CfdWorkbench.Desktop.Studio;

namespace CfdWorkbench.Desktop.Tests.BriefStyles;

// The scorer of the brief-style corpus (tests/fixtures/wing-brief/brief-styles.json, docs/design/brief-style-corpus.md, level 1).
// Written by neither the author of the corpus nor the author of the reader; keep it so. It reads each text on the path of typed words
// and compares the whole result with the reading that the corpus holds right. No model is called.

/// <summary>
/// Right: held as the corpus says. NamedRight: a wind that is named as not used. Kept: a wish that is named as typed. Asked: not used, and a
/// line names it. Stopped: the brief rightly stops for its own contradiction. NoHome: named, and the product has no field for it. Doubtful:
/// the corpus marks a second reading, so there is no verdict. Refused, Silent, Wrong and Extra are faults.
/// </summary>
internal enum Verdict { Right, NamedRight, Kept, Asked, Stopped, Refused, Silent, Wrong, Extra, NoHome, Doubtful }

internal sealed record Row(string Part, string Entry, Verdict Verdict, string Words, string Detail);

internal sealed record Expected(string Quantity, string Role, string Words, string Unit, double? Min, double? Max, bool MinStrict, bool MaxStrict, bool Doubt)
{
    public string Range => $"{(Min is { } a ? (MinStrict ? ">" : "") + a.ToString("0.####") : "")}..{(Max is { } b ? (MaxStrict ? "<" : "") + b.ToString("0.####") : "")}";
}
internal sealed record Wish(string Id, string Words, bool Doubt);

internal sealed record Brief(string Name, string? FactSet, string Text, Expected[] Readings, Wish[] Wishes, Wish[] Labels, (string Quantity, double Value)[] Never, string[] NeverGoals, bool Impossible, string[] Quoted)
{
    public static Brief[] Load(string path) => [.. JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("briefs").EnumerateArray().Select(Of)];

    public static Brief Of(JsonElement b)
    {
        static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        static double? Num(JsonElement e, string name) => e.GetProperty(name).ValueKind == JsonValueKind.Number ? e.GetProperty(name).GetDouble() : null;
        static string S(JsonElement e, string name) => e.GetProperty(name).GetString()!;
        string text = string.Join("\n\n", b.GetProperty("messages").EnumerateArray().Select(m => string.Join("\n", m.EnumerateArray().Select(l => l.GetString()))));
        if (text != text.Trim()) throw new InvalidDataException("the text has blanks at an end: " + S(b, "name"));
        var made = new Brief(S(b, "name"), b.GetProperty("factSet").GetString(), text,
            [.. b.GetProperty("readings").EnumerateArray().Select(r => new Expected(S(r, "quantity"), S(r, "role"), S(r, "words"), S(r, "unit"), Num(r, "min"), Num(r, "max"), Flag(r, "minStrict"), Flag(r, "maxStrict"), r.TryGetProperty("doubt", out _)))],
            [.. b.GetProperty("wishes").EnumerateArray().Select(w => new Wish(S(w, "id"), S(w, "words"), w.TryGetProperty("doubt", out _)))],
            [.. b.GetProperty("labels").EnumerateArray().Select(l => new Wish(S(l, "id") + "=" + S(l, "value"), S(l, "words"), false))],
            [.. b.GetProperty("never").EnumerateArray().Select(n => (S(n, "quantity"), n.GetProperty("value").GetDouble()))],
            [.. b.GetProperty("neverGoals").EnumerateArray().Select(n => n.GetString()!)], b.GetProperty("conflicts").EnumerateArray().Any(c => c.GetProperty("kind").GetString() == "geometry"),
            [.. b.GetProperty("context").EnumerateArray().Where(c => S(c, "kind").StartsWith("quoted", StringComparison.Ordinal)).Select(c => S(c, "words"))]);
        foreach (string words in made.Readings.Select(r => r.Words).Concat(made.Wishes.Select(w => w.Words)))
        {
            int at = text.IndexOf(words, StringComparison.Ordinal);
            if (at < 0 || text.IndexOf(words, at + 1, StringComparison.Ordinal) >= 0) throw new InvalidDataException($"{made.Name}: words do not occur exactly once: {words}");
        }
        return made;
    }
}

/// <summary>One value that the product holds as stated.</summary>
internal sealed record Held(string Quantity, double? Min, double? Max, bool MinStrict, bool MaxStrict, string Quote, bool Wish = false)
{
    public override string ToString() => $"{Quantity} {(Min is { } a ? (MinStrict ? ">" : "") + a.ToString("0.####") : "")}..{(Max is { } b ? (MaxStrict ? "<" : "") + b.ToString("0.####") : "")} from \"{Quote}\"{(Wish ? " as a goal" : "")}";
}
internal sealed record Seen(int Index, string Text, bool Used, string Cause);

/// <summary>All that a brief became, in the words of the corpus.</summary>
internal sealed record Outcome
{
    public string? Refusal { get; init; }
    /// <summary>Set when the Studio would not take the text as a brief at all.</summary>
    public string? Route { get; init; }
    public List<Held> Used { get; init; } = [];
    public List<Seen> Numbers { get; init; } = [];
    public HashSet<string> Goals { get; init; } = [];
    public string? Discipline { get; init; }
    public string ShownDiscipline { get; init; } = "";
    public string? Water { get; init; }
    public List<string> Lines { get; init; } = [];
    public List<string> Notes { get; init; } = [];
    /// <summary>The words that the receipt names as kept for the council.</summary>
    public List<string> Wishes { get; init; } = [];
    public string? WaterQuestion { get; init; }
    /// <summary>"wingfoil" or "none": the discipline is assumed and a line says so.</summary>
    public string? AssumedDiscipline { get; init; }
}

internal static class Product
{
    private static readonly Type View = typeof(StudioWorkspaceView);
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static object? Call(Type type, string name, params object?[] with)
    {
        var method = type.GetMethod(name, Any) ?? throw new MissingMethodException(type.Name, name);
        try { return method.Invoke(null, with); }
        catch (TargetInvocationException e) when (e.InnerException is not null) { ExceptionDispatchInfo.Throw(e.InnerException); throw; }
    }
    private static FoilReq2Document Baseline() => ((Lazy<FoilReq2Document>)View.GetField("DefaultFoilReq2", Any)!.GetValue(null)!).Value;

    /// <summary>What the strategist of the command line would send for these words. Nothing is sent.</summary>
    public static AssistantPreviewRequest StrategistRequest(string text)
    {
        var words = StudioBriefExtractor.ExtractFromPlainText(text, Baseline());
        var brief = WingBriefCompiler.Compile((WingBriefRequest)Call(View, "BuildWingBriefRequest", new StudioWingBriefArgs(NaturalBriefText: text), words, words.Document, null, true)!);
        return ((ValueTuple<AssistantPreviewRequest, AssistantValidationInput>)Call(typeof(ByokWingStrategist), "BuildPreviewRequest", brief, "Design a wing for this brief.")!).Item1;
    }

    /// <summary>The same steps as StudioWorkspaceView.ExecuteCommandAsync for typed words with no wing open: split, route, the gate CheckBrief, and the lines of the receipt.</summary>
    public static Outcome Read(string text)
    {
        string? route = null;
        var split = StudioSlashCommandParser.SplitBatchCommands(text);
        if (split.Count != 1 || split[0] != text) route = "the text is split or changed before it is read";
        else if (StudioExplainBuilder.ClassifyFocus(text) == StudioExplainFocus.LastDecision && !StudioBriefExtractor.RequestsExplicitNewWingReset(text)) route = "taken as a question about the last decision";
        else if (Regex.IsMatch(text, @"(?i)^(?:please\s+)?(?:analy[sz]e\b|grill me\b)")) route = "taken as an analysis command";
        var unread = StudioBriefExtractor.ExtractFromPlainText(text, Baseline());
        bool creation = unread.RequestsImmediateSeed || StudioBriefExtractor.RequestsExplicitNewWingReset(text);
        // `/wing brief` takes every text as a brief, so the gate is asked in the same way here.
        object check = Call(View, "CheckBrief", text, Baseline(), true, null)!;
        string? refusal = (string?)check.GetType().GetProperty("Refusal")!.GetValue(check);
        var words = (StudioBriefExtractionResult?)check.GetType().GetProperty("Words")!.GetValue(check) ?? unread;
        // A refused brief lists what was understood of it.
        if (refusal is not null) words = words with { Request = WingRequestReader.ReadRest(text) };
        if (route is null && !unread.MatchedAnyField && !creation && refusal is null) (route, refusal) = ("no value matched", "Could not extract riding brief parameters. State a discipline, rider mass, span, or speed target, or use /seed or /grill.");
        object?[] found = [text, null];
        bool named = (bool)typeof(StudioBriefExtractor).GetMethod("TryDetectDiscipline", Any)!.Invoke(null, found)!;
        return Of(words, refusal, route, named ? (string?)found[1] : null, text);
    }

    public static Outcome Of(StudioBriefExtractionResult words, string? refusal, string? route, string? discipline, string text)
    {
        string? question = (string?)Call(View, "WaterQuestion", text);
        var read = words.Request;
        if (read is null) return new() { Refusal = refusal ?? words.Unreadable, Route = route, Discipline = discipline, ShownDiscipline = "none, refused" };
        var doc = words.Document;
        var used = new List<Held>();
        var notes = new List<string>();
        static bool Upper(WingLimitRelation r) => r is WingLimitRelation.Below or WingLimitRelation.AtMost;
        static bool Lower(WingLimitRelation r) => r is WingLimitRelation.Above or WingLimitRelation.AtLeast;
        static Held One(string q, WingLimitRelation r, double v, string quote) => Upper(r) ? new(q, null, v, false, r == WingLimitRelation.Below, quote)
            : Lower(r) ? new(q, v, null, r == WingLimitRelation.Above, false, quote) : new(q, v, v, false, false, quote);
        foreach (var kind in read.Limits.GroupBy(l => l.Kind))
        {
            string q = kind.Key switch
            {
                WingLimitKind.Span => "spanMm", WingLimitKind.Area => "areaCm2", WingLimitKind.AspectRatio => "aspectRatio", WingLimitKind.RootChord => "rootChordMm",
                WingLimitKind.TipChordRatio => "tipChordPctOfRoot", _ => "tipChordMm"
            };
            foreach (var l in kind.Where(l => l.Relation == WingLimitRelation.About).DistinctBy(l => l.Value)) used.Add(One(q, l.Relation, l.Value, l.Quote) with { Wish = l.Wish });
            var low = kind.Where(l => Lower(l.Relation)).MaxBy(l => l.Value);
            var high = kind.Where(l => Upper(l.Relation)).MinBy(l => l.Value);
            if (low is not null || high is not null)
                used.Add(new(q, low?.Value, high?.Value, low?.Relation == WingLimitRelation.Above, high?.Relation == WingLimitRelation.Below, string.Join(" / ", new[] { low?.Quote, high?.Quote }.Where(x => x is not null).Distinct()), low?.Wish == true || high?.Wish == true));
        }
        // The document marks an end of a plain range as derived ("End of the stated range ..."). Without that mark it reads as stated.
        bool Derived(string key) => doc.Objectives.FirstOrDefault(x => x.Key == key) is { Tag: { Kind: not "@stated", Rationale: { } why } } && why.StartsWith("End of the stated range", StringComparison.Ordinal);
        foreach (var b in read.Brief)
        {
            if (b.Field == WingBriefField.TakeoffSpeed && Derived("takeoff_speed") || b.Field == WingBriefField.TopSpeed && Derived("top_speed")) continue;
            string q = b.Field switch
            {
                WingBriefField.RiderMass => "riderKg", WingBriefField.KitMass => "gearKg", WingBriefField.WaterTemperature => "waterTempC", WingBriefField.RootThickness => "thicknessPct",
                WingBriefField.TakeoffSpeed => "takeoffSpeedKn", WingBriefField.TopSpeed => "topSpeedKn", _ => b.Field.ToString()
            };
            if (b.Field is WingBriefField.CruiseSpeed && used.Any(u => u.Quantity == q && u.Quote == b.Quote)) continue;
            used.Add(One(q, b.Relation, b.Value, b.Quote));
        }
        var namedSpeeds = read.Brief.Where(b => b.Field is WingBriefField.TakeoffSpeed or WingBriefField.TopSpeed or WingBriefField.CruiseSpeed or WingBriefField.DropSpeed).ToArray();
        foreach (var (key, q) in new[] { ("takeoff_speed", "takeoffSpeedKn"), ("top_speed", "topSpeedKn") })
            if (doc.Objectives.FirstOrDefault(x => x.Key == key) is { Tag.Kind: "@stated", Quantity: { } aim } && !used.Any(u => u.Quantity == q)) used.Add(new(q, aim.Value, aim.Value, false, false, "the document: " + key));
        if (read.SpeedRange is { } range) used.Add(new("speedKn", range.LowKn, range.HighKn, false, false, read.Speeds.First(s => s.SpeedKn == range.LowKn).Quote ?? ""));
        foreach (var s in read.Speeds.Where(s => s.Stated && !(read.SpeedRange is { } r && (s.SpeedKn == r.LowKn || s.SpeedKn == r.HighKn)) && !namedSpeeds.Any(n => n.Value == s.SpeedKn)))
            used.Add(One("speedKn", s.Relation, s.SpeedKn, s.Quote ?? ""));

        // An open question for the water: its reading is not shown and not used, so nothing is held (Ruling 426 D2).
        if (question is not null) used.RemoveAll(u => u.Quantity == "waterTempC");
        // The line of a value and the document that the next steps read must say the same.
        void Same(string q, double? held)
        {
            if (used.FirstOrDefault(u => u.Quantity == q) is { } u && (u.Max ?? u.Min) is { } v && !(held is { } h && Math.Abs(h - v) <= 0.006 * Math.Max(1, Math.Abs(v))))
                notes.Add($"MISMATCH {q}: the reading says {u}, the document holds {held?.ToString() ?? "nothing stated"}");
        }
        static double? Stated(FoilReqTag? tag, FoilReqQty? qty) => tag?.Kind == "@stated" ? qty?.Value : null;
        Same("riderKg", doc.Rider.Find("mass") is { } m ? Stated(m.Tag, m.Quantity) : null);
        Same("gearKg", doc.Rider.Find("foil_mass") is { } k ? Stated(k.Tag, k.Quantity) : null);
        Same("waterTempC", Stated(doc.Water.TempTag, doc.Water.Temp));
        if (used.Any(u => u.Quantity == "spanMm" && u.Max is not null)) Same("spanMm", doc.FindConstraint("max_span") is { } sp ? Stated(sp.Tag, sp.Quantity) : null);
        Same("thicknessPct", doc.FindConstraint("root_tc") is { } tc ? Stated(tc.Tag, tc.Quantity) : null);
        if (!words.MatchedAnyField) notes.Add("the document could not take the values: MatchedAnyField is false");

        var goals = new HashSet<string>();
        if (discipline?.Contains("freeride") == true) goals.Add("free-ride");
        if (discipline?.Contains("surf") == true) goals.Add("wave-riding");
        if (discipline?.Contains("race") == true) goals.Add("racing");
        if (discipline == "pump") goals.Add("easy-pumping");
        if (read.Rounding is not null) goals.Add("rounded-tips");
        if (doc.Stiffness is { LaminateTag.Kind: "@stated" }) goals.Add("stiff");
        if (used.FirstOrDefault(u => u.Quantity == "areaCm2" && u.Min < u.Max) is { } a && doc.FindConstraint("target_area")?.Quantity is { } plan && plan.Value < (a.Min + a.Max) / 2 - 0.2) goals.Add("smallest-area");

        var lines = new List<string>();
        string shown = doc.Brief.Discipline;
        try
        {
            var with = new StudioWingBriefArgs(NaturalBriefText: text);
            var request = (WingBriefRequest)Call(View, "BuildWingBriefRequest", with, words, doc, null, true)!;
            var compiled = WingBriefCompiler.Compile(request);
            shown = compiled.Discipline;
            lines.AddRange((IReadOnlyList<string>)Call(View, "StatedLines", read, with, request, compiled, text)!);
            lines.AddRange((string[])Call(View, "AssumedDiscipline", text, with, compiled)!);
        }
        catch (ContractError e)
        {
            notes.Add("no plan: " + e.Reason);
            foreach (var r in read.Readings.Where(r => r.Unused is not null)) lines.Add(StudioCopy.WingBriefStated(r.Words, (string)Call(View, "NotUsed", r, r.Unused!)!));
        }
        if (refusal is not null) { lines.Clear(); lines.AddRange(((string)Call(View, "RestOf", text)!).Split((char)10, StringSplitOptions.RemoveEmptyEntries)); notes.Clear(); }
        else if (question is not null) lines.Add(question);
        return new()
        {
            Wishes = refusal is null && lines.Any(l => l.StartsWith("In words, for the council", StringComparison.Ordinal)) ? [.. read.Wishes] : [], WaterQuestion = question,
            AssumedDiscipline = lines.Any(l => l.EndsWith(" assumed.", StringComparison.Ordinal) && (l.StartsWith("Wing foiling", StringComparison.Ordinal) || l.StartsWith("Your words name no", StringComparison.Ordinal))) ? StudioBriefExtractor.OpenDiscipline(text) : null,
            Refusal = refusal, Route = route, Used = used, Goals = goals, Discipline = discipline, ShownDiscipline = shown, Lines = lines, Notes = notes,
            Numbers = [.. read.Numbers.Select(n => new Seen(n.Index, n.Text, n.Use != WingNumberUse.NotChecked, n.Unused is { } u ? u.Cause + (u.Word is null ? "" : $" ({u.Word})") : ""))],
            Water = doc.Water.KindTag.Kind == "@stated" ? doc.Water.Kind == "fresh" ? "fresh" : "sea" : null
        };
    }
}

internal static class Scorer
{
    private static readonly Dictionary<string, string> Own = new()
    {
        ["riderKg"] = "kg", ["gearKg"] = "kg", ["waterTempC"] = "degC", ["speedKn"] = "kn", ["windKn"] = "kn", ["rootChordMm"] = "mm", ["areaCm2"] = "cm2", ["aspectRatio"] = "-", ["spanMm"] = "mm",
        ["thicknessPct"] = "%", ["tipChordPctOfRoot"] = "%", ["takeoffSpeedKn"] = "kn", ["topSpeedKn"] = "kn", ["thicknessPositionPct"] = "%"
    };

    private static bool Near(double? a, double? b, bool converted) => a is null || b is null ? a is null && b is null
        : Math.Abs(a.Value - b.Value) <= (converted ? 0.0025 * Math.Abs(a.Value) : 1e-6);

    private static bool Fits(Expected e, Held h)
    {
        bool c = e.Unit != Own[e.Quantity];
        return Near(e.Min, h.Min, c) && Near(e.Max, h.Max, c) && e.MinStrict == h.MinStrict && e.MaxStrict == h.MaxStrict && !(e.Role == "limit" && h.Wish);
    }

    public static bool IsFault(Verdict v) => v is Verdict.Wrong or Verdict.Extra or Verdict.Silent or Verdict.Refused;

    /// <summary>How many stated values and labels are used right, or named as a wind should be.</summary>
    public static int Facts(IEnumerable<Row> rows) => rows.Count(r => r.Part is "values" or "labels" && r.Verdict is (Verdict.Right or Verdict.NamedRight));

    public static List<Row> Score(Brief b, Outcome o)
    {
        var rows = new List<Row>();
        if (o.Refusal is not null && b.Impossible)
        {
            // Right by design: the sizes cannot stand together. The values must still be read right in the list below the refusal.
            rows.AddRange(Score(b, o with { Refusal = null }).Where(x => x.Part == "values"));
            rows.Add(new("conflicts", "sizes", Verdict.Right, "", "the brief is refused: " + o.Refusal));
            rows.AddRange(b.Labels.Select(l => new Row("labels", l.Id.Split((char)61)[0], Verdict.Stopped, l.Words, "rightly refused; the list below the refusal holds numbers only")));
            rows.AddRange(b.Wishes.Select(w => new Row("goals", w.Id, Verdict.Stopped, w.Words, "rightly refused; the list below the refusal holds numbers only")));
            return rows;
        }
        if (o.Refusal is not null)
        {
            // Nothing of the text becomes the brief. An entry that stands in the quoted words is asked, the rest goes with the brief.
            var spans = Regex.Matches(o.Refusal, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).Append(Regex.Match(o.Refusal, "\"(.+)\"").Groups[1].Value).Where(q => q.Length > 0)
                .Select(q => (At: b.Text.IndexOf(q, StringComparison.Ordinal), q.Length)).Where(s => s.At >= 0).ToArray();
            Row Gone(string part, string entry, string words)
            {
                int at = b.Text.IndexOf(words, StringComparison.Ordinal);
                bool quoted = part == "values" && spans.Any(s => at < s.At + s.Length && s.At < at + words.Length);
                return new(part, entry, quoted ? Verdict.Asked : Verdict.Refused, words, quoted ? "the brief is refused and these words are quoted" : "the brief is refused for another line");
            }
            foreach (var e in b.Readings) rows.Add(e.Doubt ? new("values", e.Quantity, Verdict.Doubtful, e.Words, "the brief is refused") : e.Quantity == "thicknessPositionPct" ? new("values", e.Quantity, Verdict.NoHome, e.Words, "the brief is refused") : Gone("values", e.Quantity, e.Words));
            foreach (var l in b.Labels) rows.Add(Gone("labels", l.Id.Split('=')[0], l.Words));
            foreach (var w in b.Wishes) rows.Add(w.Doubt ? new("goals", w.Id, Verdict.Doubtful, w.Words, "the brief is refused") : Gone("goals", w.Id, w.Words));
            return rows;
        }

        var wrong = new HashSet<string>();
        foreach (var e in b.Readings)
        {
            int at = b.Text.IndexOf(e.Words, StringComparison.Ordinal);
            var inside = o.Numbers.Where(n => n.Index >= at && n.Index < at + e.Words.Length).ToArray();
            // A number in digits that the reader does not list at all.
            var unseen = Regex.Matches(e.Words, @"\d+(?:[.,]\d+)*").Where(m => !(m.Index > 0 && Regex.IsMatch(e.Words[..m.Index], @"(?:^|[^A-Za-z])(?:cm|dm|m)$")) && !inside.Any(n => n.Index < at + m.Index + m.Length && at + m.Index < n.Index + n.Text.Length)).Select(m => m.Value).ToArray();
            string causes = string.Join(", ", inside.Select(n => $"{n.Text}: {(n.Used ? "used" : n.Cause)}"));
            var held = o.Used.Where(h => h.Quantity == e.Quantity).ToArray();
            // A number in words can be named in two pieces: "a hundred" and "twenty to ...".
            string[] unusedWords = [.. o.Lines.Where(l => l.Contains("not used", StringComparison.Ordinal)).Select(l => l.Split("not used")[0])];
            bool Named(Seen n) => unusedWords.Any(l => l.Contains(n.Text, StringComparison.Ordinal)) || !n.Text.Any(char.IsDigit) && n.Text.Split((char)32).All(t => unusedWords.Any(l => l.Contains(t, StringComparison.Ordinal)));
            Row Say(Verdict v, string detail) => new("values", e.Quantity, e.Doubt ? Verdict.Doubtful : v, e.Words, e.Doubt ? $"would be {v}: {detail}" : detail);
            Row NotHeld()
            {
                if (e.Quantity == "waterTempC" && o.WaterQuestion is { } asks) return Say(Verdict.Asked, "a question: " + asks);
                if (inside.Length == 0 || unseen.Length > 0 && inside.All(n => !n.Used)) return Say(Verdict.Silent, inside.Length == 0 ? "no number is seen in these words and no line names them" : $"not seen: {string.Join(", ", unseen)}; {causes}");
                if (inside.FirstOrDefault(n => !Named(n)) is { } mute) return Say(Verdict.Silent, $"{mute.Text} is not used and no line says so; {causes}");
                return Say(e.Role == "named-not-used" ? Verdict.NamedRight : Verdict.Asked, causes);
            }
            if (e.Quantity == "thicknessPositionPct" && !inside.Any(n => n.Used)) { rows.Add(new("values", e.Quantity, e.Doubt ? Verdict.Doubtful : Verdict.NoHome, e.Words, NotHeld().Verdict is Verdict.Silent ? "not named either; " + causes : "named as not used; " + causes)); continue; }
            Row row;
            if (e.Role != "named-not-used" && held.Any(h => Fits(e, h))) row = Say(Verdict.Right, held.First(h => Fits(e, h)).ToString());
            else if (e.Quantity == "waterTempC" && o.WaterQuestion is not null) row = NotHeld();
            else if (inside.Any(n => n.Used))
            {
                row = Say(Verdict.Wrong, $"wanted {e.Range}; held {(held.Length > 0 ? string.Join("; ", held.AsEnumerable()) : string.Join("; ", o.Used.Where(h => inside.Any(n => h.Quote.Contains(n.Text, StringComparison.Ordinal)))))}; {causes}");
                wrong.Add(e.Quantity);
            }
            else row = NotHeld();
            rows.Add(row);
        }
        foreach (string note in o.Notes.Where(n => n.StartsWith("MISMATCH", StringComparison.Ordinal))) rows.Add(new("values", note.Split(' ')[1].TrimEnd(':'), Verdict.Wrong, "", note));

        // A stated value that the brief does not hold. An end that the entry of its quantity holds is no extra one.
        foreach (var h in o.Used)
        {
            var same = b.Readings.Where(e => e.Quantity == h.Quantity).ToArray();
            if (wrong.Contains(h.Quantity) || same.Any(e => e.Doubt)) continue;
            // Words that a doubtful entry carries give no verdict for another quantity either (b05: "15 to 25 knots").
            bool doubtful = b.Readings.Any(e => e.Doubt && h.Quote.Length > 0 && e.Words.Contains(h.Quote, StringComparison.Ordinal));
            foreach (double v in new[] { h.Min, h.Max }.OfType<double>().Distinct())
            {
                if (same.Any(e => Near(v, e.Min, e.Unit != Own[e.Quantity]) || Near(v, e.Max, e.Unit != Own[e.Quantity]))) continue;
                string listed = b.Never.Any(n => n.Quantity == h.Quantity && Math.Abs(n.Value - v) < 1e-6) ? "; the corpus lists it under never" : "";
                rows.Add(new("values", h.Quantity, doubtful ? Verdict.Doubtful : Verdict.Extra, h.Quote, $"held as stated: {h.Quantity} {v:0.####}{listed}"));
            }
        }

        // A line that says that Workbench does not know a word of the entry names it.
        bool Unknown(string words) => o.Lines.Any(l => Regex.Match(l, "does not know what .([^ ]+). does") is { Success: true } m && Regex.IsMatch(words, @"\b" + Regex.Escape(m.Groups[1].Value) + @"\b"));
        foreach (var l in b.Labels)
        {
            string id = l.Id.Split('=')[0], want = l.Id.Split('=')[1];
            if (id == "water") rows.Add(new("labels", id, o.Water is null ? Unknown(l.Words) ? Verdict.Asked : Verdict.Silent : o.Water == want ? Verdict.Right : Verdict.Wrong, l.Words, o.Water ?? "not read; the receipt calls the water \"default\", salt"));
            else
            {
                bool fits = o.Discipline is { } d && want switch { "wingfoil" => d.StartsWith("wingfoil", StringComparison.Ordinal), "downwind" => d == "downwind", "kite-race" => d == "kitefoil", "prone-surf" => d == "surffoil", _ => false };
                rows.Add(new("labels", id, o.Discipline is null ? o.AssumedDiscipline is null ? Verdict.Silent : o.AssumedDiscipline == want ? Verdict.Right : Verdict.Asked : fits ? Verdict.Right : Verdict.Wrong, l.Words, o.Discipline ?? (o.AssumedDiscipline is { } open ? $"{(open == "none" ? "not known" : "read")}; {o.ShownDiscipline} is named as assumed" : null) ?? $"not read; the brief shows \"{o.ShownDiscipline}\" in its place, not marked as assumed"));
            }
        }

        foreach (var w in b.Wishes)
        {
            bool has = o.Goals.Contains(w.Id);
            string? kept = o.Wishes.FirstOrDefault(k => Regex.Replace(k, @"\s+", " ").Contains(w.Words.Trim((char)46), StringComparison.Ordinal));
            Verdict v = w.Doubt ? Verdict.Doubtful : has ? Verdict.Right : kept is not null ? Verdict.Kept : Verdict.Silent;
            rows.Add(new("goals", w.Id, v, w.Words, has ? "held" : kept is not null ? "named as typed: " + kept : w.Id is "wave-riding" or "free-ride" ? $"one place for the use; it holds {o.Discipline ?? "nothing read"}" : "not held, not in the wishes that are named"));
        }
        // "Plans the middle" is true only when the middle beside the tolerance is held.
        foreach (string line in o.Lines.Where(l => l.Contains("plans the middle", StringComparison.Ordinal)))
        {
            string tolerance = Regex.Match(line, "\"([^\"]+)\"").Groups[1].Value;
            if (!o.Used.Any(u => u.Min is not null && u.Min == u.Max && u.Quote.Contains(tolerance, StringComparison.Ordinal)))
                rows.Add(new("receipt", "tolerance", Verdict.Wrong, tolerance, "the line says that the middle is planned, and no middle is held: " + line));
        }
        // The sizes cannot stand together: one line names the three, or the line of a size that is asked about says that their check waits.
        string? conflict = o.Lines.FirstOrDefault(l => Regex.IsMatch(l, @"^Span .+ and area .+ give an aspect ratio of .+, not .+\. Which of the three may give way\?$"));
        if (b.Impossible)
        {
            string? said = conflict ?? o.Lines.FirstOrDefault(l => l.Contains("checks your sizes against each other when this one is clear", StringComparison.Ordinal));
            rows.Add(new("conflicts", "sizes", said is null ? Verdict.Silent : Verdict.Right, "", said ?? "the stated sizes contradict each other and no line says so"));
        }
        else if (conflict is not null) rows.Add(new("conflicts", "sizes", Verdict.Extra, "", "named as a contradiction, and the corpus holds none: " + conflict));
        // A quotation of more than four words is no wish of the writer, whole or in part. It is named as quoted.
        var quotations = Regex.Matches(b.Text, "\"[^\"]+\"").Where(m => Regex.Count(m.Value, @"[\w']+") > 4).Select(m => (m.Index, m.Length)).Concat(b.Quoted.Select(q => (b.Text.IndexOf(q, StringComparison.Ordinal), q.Length))).ToArray();
        string[] carried = [.. o.Wishes.Where(w => b.Text.IndexOf(w, StringComparison.Ordinal) is >= 0 and var from && quotations.Any(q => q.Item1 < from + w.Length && from < q.Item1 + q.Item2))];
        foreach (string wish in carried) rows.Add(new("goals", "quotation", Verdict.Extra, wish, "stands as a wish of the writer, and it is a part of a quotation"));
        if (quotations.Length > 0 && carried.Length == 0)
            rows.Add(o.Lines.FirstOrDefault(l => l.Contains("quoted, not used", StringComparison.OrdinalIgnoreCase)) is { } told ? new("goals", "quotation", Verdict.Right, "", told) : new("goals", "quotation", Verdict.Silent, "", "the quotation is set aside and no line says so"));
        // A wish stands in the text as the person wrote it. One that begins or ends inside a number was cut out of a value.
        bool Whole(string w) => b.Text.IndexOf(w, StringComparison.Ordinal) is >= 0 and var at && !Regex.IsMatch(b.Text[..at] + "\uE000" + b.Text[at..(at + w.Length)] + "\uE000" + b.Text[(at + w.Length)..], @"\d[.,]?\uE000[.,]?\d");
        foreach (string cut in o.Wishes.Where(w => !Whole(w))) rows.Add(new("goals", "cut wish", Verdict.Extra, cut, "named as a wish for the council; the person did not write it"));
        foreach (string goal in o.Goals.Where(g => b.Wishes.All(w => w.Id != g) && !(g is "wave-riding" && b.Labels.Any(l => l.Id == "discipline=prone-surf")) && !(g == "racing" && b.Labels.Any(l => l.Id == "discipline=kite-race"))))
            rows.Add(new("goals", goal, Verdict.Extra, "", $"held as a goal, from {o.Discipline}{(b.NeverGoals.Contains(goal) ? "; the corpus lists it under neverGoals" : "")}"));
        return rows;
    }
}

internal static class Proof
{
    public static (bool Passed, List<string> Lines) Run(Brief[] briefs)
    {
        var lines = new List<string>();
        bool passed = true;
        void Check(string name, bool ok, string found) { passed &= ok; lines.Add($"{(ok ? "PASS" : "FAIL")} {name}: {found}"); }
        static bool Fault(Row r) => r.Verdict is Verdict.Wrong or Verdict.Extra or Verdict.Silent or Verdict.Asked or Verdict.Refused;
        static string Show(IEnumerable<Row> rows) => string.Join("; ", rows.Select(r => $"{r.Verdict} {r.Entry} \"{r.Words}\" ({r.Detail})"));

        // 1. The right reading of every brief, made from the corpus, has no fault.
        var bad = briefs.SelectMany(b => Scorer.Score(b, Perfect(b)).Where(Fault).Select(r => b.Name + " " + Show([r]))).ToArray();
        Check("the right reading of all briefs has no fault", bad.Length == 0, bad.Length == 0 ? $"{briefs.Length} briefs, 0 faults" : string.Join(" / ", bad.Take(5)));

        // 2. The three planted readings, in the product's own records, through the same path as the run.
        const string text = "Wingfoil front wing for sea water, wave riding. Rider 84 kg, gear under 7 kg, foil speed 9 to 21 kn. Span under 920 mm. Rounded tips.";
        var plain = new Brief("planted", null, text,
            [new("riderKg", "input", "Rider 84 kg", "kg", 84, 84, false, false, false), new("gearKg", "input", "gear under 7 kg", "kg", null, 7, false, true, false),
             new("speedKn", "goal", "foil speed 9 to 21 kn", "kn", 9, 21, false, false, false), new("spanMm", "limit", "Span under 920 mm", "mm", null, 920, false, true, false)],
            [new("wave-riding", "wave riding", false), new("rounded-tips", "Rounded tips", false)], [new("discipline=wingfoil", "Wingfoil", false), new("water=sea", "sea water", false)], [("speedKn", 14)], ["racing"], false, []);
        var words = StudioBriefExtractor.ExtractFromPlainText(text);
        var request = words.Request!;
        List<Row> With(WingRequest r) => [.. Scorer.Score(plain, Product.Of(words with { Request = r }, null, null, "wingfoil-surf", text)).Where(Fault)];
        var none = With(request);
        Check("the product's own reading of a plain brief has no fault", none.Count == 0, none.Count == 0 ? "0 faults" : Show(none));
        var lost = With(request with { Rounding = null, Wishes = [.. request.Wishes.Where(w => !w.Contains("Rounded", StringComparison.Ordinal))] });
        Check("planted: a goal is lost", lost is [{ Verdict: Verdict.Silent, Entry: "rounded-tips" }], Show(lost));
        var more = With(request with { Speeds = [.. request.Speeds, new WingRequestSpeed(14, true, "planted 14 kn")] });
        Check("planted: one speed too many", more is [{ Verdict: Verdict.Extra, Entry: "speedKn" }], Show(more));
        var loose = With(request with { Limits = [.. request.Limits.Select(l => l.Kind == WingLimitKind.Span ? l with { Relation = WingLimitRelation.AtMost } : l)] });
        Check("planted: a strict limit is read as not strict", loose is [{ Verdict: Verdict.Wrong, Entry: "spanMm" }], Show(loose));
        // 3. An end of a plain range is right as derived and extra as stated.
        List<Row> Range(string kind, string? why) => [.. Scorer.Score(plain, Product.Of(words with { Document = words.Document with { Objectives = [.. words.Document.Objectives.Where(x => x.Key is not ("takeoff_speed" or "top_speed")),
            new FoilReqObjective("top_speed", ">=", new FoilReqQty(21, "kn"), null, false, new FoilReqPriority("medium"), new FoilReqTag(kind) with { Rationale = why })] } }, null, null, "wingfoil-surf", text)).Where(Fault)];
        var derived = Range("@inferred", "End of the stated range 9 to 21 kn");
        var stated = Range("@stated", null);
        Check("planted: an end of the range as derived is no fault, as stated it is extra", derived.Count == 0 && stated is [{ Verdict: Verdict.Extra, Entry: "topSpeedKn" }], Show(derived) + " | " + Show(stated));
        return (passed, lines);
    }

    private static Outcome Perfect(Brief b)
    {
        var numbers = new List<Seen>();
        foreach (var e in b.Readings)
        {
            int at = b.Text.IndexOf(e.Words, StringComparison.Ordinal);
            var digits = Regex.Matches(e.Words, @"\d+(?:[.,]\d+)*").Select(m => (m.Index, m.Value)).ToList();
            if (digits.Count == 0) digits.Add((0, e.Words));
            numbers.AddRange(digits.Select(m => new Seen(at + m.Index, m.Value, e.Role != "named-not-used" && e.Quantity != "thicknessPositionPct", "planted")));
        }
        string? craft = b.Labels.FirstOrDefault(l => l.Id.StartsWith("discipline", StringComparison.Ordinal))?.Id.Split('=')[1] switch { "kite-race" => "kitefoil", "prone-surf" => "surffoil", var d => d };
        return new()
        {
            Used = [.. b.Readings.Where(e => e.Role != "named-not-used" && e.Quantity != "thicknessPositionPct").Select(e => new Held(e.Quantity, e.Min, e.Max, e.MinStrict, e.MaxStrict, e.Words))],
            Numbers = numbers, Goals = [.. b.Wishes.Select(w => w.Id)], Discipline = craft, Water = b.Labels.FirstOrDefault(l => l.Id.StartsWith("water", StringComparison.Ordinal))?.Id.Split('=')[1],
            Lines = [.. b.Impossible ? ["Span 1 and area 1 give an aspect ratio of 1, not 2. Which of the three may give way?"] : Array.Empty<string>(), "planted: quoted, not used as a wish", .. b.Readings.Select(e => $"Stated \"{e.Words}\": not used: planted.")]
        };
    }
}

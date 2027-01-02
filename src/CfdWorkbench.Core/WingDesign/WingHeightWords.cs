using System.Globalization;
using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>
/// The one reader of heights in words (FR-369): "gull: 0 root, +2 % at 50 %, -1 % at 75 %, 0 tip, smooth", a list with one place in each
/// line, and plain sentences. It takes only numbers that stand with a word of the front view; every other one is left to <see cref="WingRequestReader"/>.
/// </summary>
// simplify: English, and one number with its unit for each height. Add a word when a request shows one.
internal static class WingHeightWords
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static Regex P(string pattern, RegexOptions more = RegexOptions.None) => new(pattern, Options | more);

    /// <summary>The crest of the built-in gull: what a crest without a height or without a place takes.</summary>
    private const double CrestHeight = 100 * WingArch.GullCrest, CrestPlace = 30, TipOverCrest = -WingArch.GullTipDrop / WingArch.GullCrest;

    private const string Unit = @"(?:%|percent\b|per\s+cent\b|mm\b|millimet|cm\b|centimet|m\b|m²|kn\b|kt|knots?\b|k?g\b|n\b|deg|°|sq|x\b)";
    private static readonly Regex Filler = P(@"\b(?:about|roughly|approximately|approx\b\.?|ca\b\.?|circa|nearly|exactly|precisely|just|no\s+(?:more|higher|lower|less)\s+than|not\s+more\s+than|at\s+most|at\s+least|up\s+to|maximum|max)\b|\b(?:waves?|swells?|chop)\s+(?:with|whose|and|that\s+have)\s+(?:\w+\s+){0,2}(?:crests?|peaks?|troughs?)\b");
    /// <summary>"Flat to 70 %": the height before it holds as far as there.</summary>
    private static readonly Regex FlatTo = P(@"\b(?:flat|level|constant)\s+(?:out\s+)?(?:to|until|till)\s*(?:the\s+)?$");
    /// <summary>Lines of the long form that state no height: its legend, its tolerance and its question to the model.</summary>
    private static readonly Regex Legend = P(@"\b0\s*%?\s*=\s*(?:the\s+)?root\b|\b100\s*%?\s*=\s*(?:the\s+)?tip\b|\bwithin\s+0[.,]2\s*%\s+in\s+height\s+and\s+2\s*%\s+in\s+(?:position|place)\b|^\W*(?:state|tell|report|give|name|list)\b[^\n]*\bheights?\b[^\n]*\b(?:has|have)\b[^\n]*$", RegexOptions.Multiline);
    /// <summary>Sentences of the long form that hold no number and say how the others are meant. They are read, so they are no open wish.</summary>
    private static readonly Regex Frame = P(@"^\W*(?:heights?\s+along\s+the\s+(?:half\s+)?span|heights?\s+of\s+the\s+leading\s+edge|positions?\s+in|both\s+sides\s+are|curve\s*:(?=\s)|these\s+heights\s+are)(?!\w)[^\n]*$|(?<=\.)\s*heights?\s+of\s+the\s+leading\s+edge[^\n]*$", RegexOptions.Multiline);
    private static readonly Regex Separator = P(@"[;!?\n]|\.(?!\d)|(?<!\d),|,(?!\d)|\b(?:and|(?<!\b(?:level|flush|even|line)\s+)with|but|then|while|whereas|plus)\b");
    /// <summary>A sentence that speaks of the tip or the root belongs to the heights before it.</summary>
    private static readonly Regex GoesOn = P(@"^\s*(?:and\s+)?(?:both\s+)?(?:the\s+)?(?:level\s+|flat\s+)?(?:wing[\s-]*)?(?:tips?|root)\b(?!\s+(?:chords?|corners?|radi|shape|section|speed))");
    private static readonly Regex ShapeNamed = P(@"\b(?:gull|moustache|mustache|poly-?hedral|(?:an|di)hedral)");
    private static readonly Regex ListLine = P(@"^\s*[-*•–]?\s*(?:the\s+)?(?:root|tips?|\d+(?:[.,]\d+)?\s*(?:%|percent\b|mm\b)?)\s*[:=]");
    private static readonly Regex Number = P(@"(?<![\w.,])(?:(?<sign>[+\-−–±])\s?)?(?<n>\d+(?:[.,]\d+)?)\s*(?:(?<pct>%|percent\b|per\s+cent\b)(?:\s*(?:(?:of|from|along|out)\s+)?(?:the\s+)?(?:(?<half>(?:half|semi)[\s-]*(?:wing\s*)?span)|(?<whole>(?:whole|full|total|overall|entire|complete)\s+(?:wing\s*)?span)|(?<span>(?:wing\s*)?span))\b)?|(?<mm>mm|millimet(?:re|er)s?)\b|(?<cm>cm|centimet(?:re|er)s?)\b)");
    private static readonly Regex Bare = P(@"(?<![\w.,%])(?:(?<sign>[+\-−])(?<n>\d+(?:[.,]\d+)?)|(?<n>0))(?![\w²]|[.,]\d|\s*(?:" + Unit + @"|[=/]))");
    private static readonly Regex BarePlace = P(@"\bat\s+(?<n>\d+(?:[.,]\d+)?)(?=\s*(?:$|[,;\n)]|\.(?!\d)|and\b))");
    private const string Along = @"(?:\s+(?:of\s+the\s+way|of\s+(?:the\s+)?(?:half|semi)[\s-]*span|(?:the\s+)?half[\s-]*span|out|along|between\s+(?:the\s+)?root\s+and\s+(?:the\s+)?tip|(?:out\s+)?to(?:wards?)?\s+the\s+tip|up|down)\b)*";
    /// <summary>A place in words. "Mid-span" is the middle of one half here, and a note says so.</summary>
    private static readonly Regex Fraction = P(@"(?:\bat\s+)?(?:\b(?<half>half[\s-]?way|midway)|(?<mid>\bmid[\s-]?span)|(?<=\bat\s)(?<half>half)(?=\s+(?:of\s+)?(?:the\s+)?half)|\b(?:(?:one|a)[\s-]third(?<third>))|\b(?:two[\s-]thirds(?<thirds>))|\b(?:(?:one|a)[\s-]quarter(?<quarter>))|\b(?:three[\s-]quarters(?<quarters>)))\b" + Along);
    private static readonly Regex Level = P(@"\b(?:level|flush|even|in\s+line)\s+with\s+the\s+(?:root|cent(?:re|er)|middle)\b|\b(?:back\s+)?(?:at|to)\s+(?:the\s+)?(?:root(?:['’]s)?\s+(?:height|level)|(?:height|level)\s+of\s+the\s+(?:root|cent(?:re|er)|middle))\b|\b(?:(?:at\s+)?(?:the\s+)?same\s+(?:height|level)|as\s+high)\s+as\s+the\s+(?:root|cent(?:re|er)|middle)\b|(?<=\btips?\s+(?:(?:is|are|both|stays?|ends?|should|be|back)\s+)*)level\b(?!\s+with\b)|\bzero\b(?!\s+(?:sweep|twist|lift))|\blevel(?=\s+tips?\b)");
    /// <summary>The root as what a height or a place is measured from. It names no place of its own.</summary>
    private static readonly Regex Reference = P(@"\b(?:(?:above|below|over|under|beneath|than|from|of|to|with|as|between)\s+(?:the\s+)?|the\s+)(?:root|cent(?:re|er)(?:\s*line)?|middle)(?:\s+(?:chord|section|leading\s+edge|of\s+the\s+wing))?\b");
    private static readonly Regex Name = P(@"(?<crest>\b(?:crests?|peaks?|humps?|high(?:est)?\s+points?)\b)|(?<trough>\b(?:troughs?|valleys?|low(?:est)?\s+points?|(?:a|the|one)\s+dips?)\b)|(?<corner>\b(?:corners?|kinks?)\b(?!\s+radi))|(?<tip>(?<!\b(?:from|near|towards?|before|between\s+(?:the\s+)?root\s+and)\s+(?:the\s+)?)\b(?:wing[\s-]*)?tips?\b(?!\s+(?:chords?|corners?|radi|shape|section|speed|to\s+tip)))|(?<root>\broot\b(?!\s+(?:chord|section|thick|profile)))");
    private static readonly Regex Front = P(@"\b(?:gull\w*|moustache|mustache|poly-?hedral|(?:an|di)hedral|arch(?:ed)?|heights?|crests?|troughs?|humps?|peaks?|valleys?|corners?|kinks?|high(?:er|est)?(?!\s+(?:aspect|speeds?|lift|loads?|wind|perform\w*|modulus|end|ar\b|angles?))|low(?:er|est)?\s+(?:points?|than)|ris(?:es?|ing)|drop(?:s|ped|ping)?|droop\w*|(?:above|below|under|over|beneath)\s+the\s+(?:root|cent\w+|middle)|front\s+view|from\s+the\s+front)\b");
    private static readonly Regex Foreign = P(@"\b(?:chords?|camber\w*|thick\w*|thin\w*|twist\w*|wash-?(?:out|in)|sweep|swept|areas?|span|aspect|radi(?:us|i)|round\w*|taper\w*|waves?(?!\s+wing)|swell|water|depth|mast|fuselage|stab\w*|tail|elevator|rider|speeds?|drag|lift|weight|sections?|profiles?|loads?|efficien\w+|stiff\w*|price|cost|budget|deflection|flaps?|ellips\w*|confiden\w+|power)\b");
    private static readonly Regex Refused = P(@"\b(?:no|not|without|never|instead\s+of|rather\s+than|skip|avoid|don['’]?t|isn['’]?t)\b(?!\s+(?:other|extra|further|additional|bumps?)\b)");
    private static readonly Regex Elsewhere = P(@"\b(?:my|his|her|their|your)\s+(?:old|current|last|present|previous|other)\b|\bfriend\b|\bused\s+to\b");
    private static readonly Regex Asking = P(@"^\s*(?:is|are|was|what|why|how|does|do|did|should|which|when)\b");
    private static readonly Regex DownBehind = P(@"^\s*(?:of\s+)?(?:below|beneath|under|lower|down(?:wards?)?|drop|droop|deep|anhedral)\b"), UpBehind = P(@"^\s*(?:of\s+)?(?:above|over|high(?:er)?|up(?:wards?)?|tall|rise|dihedral|height|raised)\b");
    private static readonly Regex DownBefore = P(@"\b(?:drop(?:s|ped|ping)?|droop\w*|falls?|falling|sinks?|sinking|sag\w*|dips?|down|below|lower\w*|anhedral|descend\w*)\b"), UpBefore = P(@"\b(?:ris(?:es?|ing)|climb\w*|up|upturned|lift(?:s|ed)|raised?|high\w*|above|dihedral|heights?|comes?\s+back)\b");
    private static readonly Regex FlatTips = P(@"\bflat\s+(?:wing[\s-]*)?tips?\b(?!\s+(?:chord|end))|\btips?\s+(?:(?:is|are|both|stays?|should|be)\s+)*flat\b");
    /// <summary>What else a person says of a tip: its outline, its flow and its water. None of it is a height.</summary>
    private static readonly Regex OtherOfTip = P(@"\b(?:breach\w*|ventilat\w*|vort\w*|stall\w*|sharp\w*|corners?|wide|wider|narrow\w*|small\w*|big\w*|large\w*|clean\w*|pierc\w*|surface|touch\w*|noise|noisy|hum\w*|radi\w*|square\w*|curv\w*|ellip\w*|outline)\b");
    private static readonly Regex AgainstAnother = P(@"^\s*(?:below|beneath|under|above|over|lower\s+than|higher\s+than)\s+(?:the\s+)?(?:crests?|troughs?|tips?|peaks?)\b");
    private static readonly Regex FromTip = P(@"^\s*(?:(?:in|inboard|inward|away)\s+)?(?:from|before|of)\s+(?:the\s+)?(?:wing[\s-]*)?tips?\b");
    private static readonly Regex PlaceBehind = P(@"^\s*(?:out(?:board|wards?)?\b(?:\s+from\s+the\s+(?:root|cent\w+))?|along\b|from\s+(?:the\s+)?(?:root|cent\w+|middle)\b(?:\s*line)?|(?:of\s+the\s+)?way\b|of\s+the\s+way\b(?:\s+(?:out|to\s+the\s+tip))*)");
    private static readonly Regex PlaceBefore = P(@"(?:\b(?:at|near|around|by)|@)\s*(?:the\s+|a\s+)?$"), HeightBefore = P(@"\b(?:height|rise|drop|droop)\s*(?:of|is|=|:|to|at)?\s*$");
    private static readonly Regex GullBefore = P(@"\b(?:sea-?)?gull(?:[\s-]*wings?)?\s*(?:(?:at|of|by|to|with|height|high|is|goes?|go|an?|the|wing|arch|shape)\s+)*$"), GullBehind = P(@"^\s*(?:high\s+|true\s+|smooth\s+)*(?:sea-?)?gull\b");
    private static readonly Regex Panels = P(@"\bstraight\s+(?:\w+\s+)?panels?\b|\b(?:sharp|hard)\s+(?:corners?|kinks?)\b|\bfacet\w*\b"), Polyhedral = P(@"\bpoly-?hedral\b"), Smooth = P(@"\bsmooth(?:ly)?\b"), Gull = P(@"\bgull");
    private static readonly Regex RangeBefore = P(@"(?<a>\d+(?:[.,]\d+)?)\s*(?:(?:%|mm)\s*to|to|[-–—])\s*$|\bbetween\s+(?<a>\d+(?:[.,]\d+)?)\s*(?:%|mm)?\s*and\s*$");
    private static readonly Regex Loose = P(@"(?:(?:\b(?:with|its|their|the|and|an?|has|have|is|are|of|both|on|then|at|to|smooth|curve|heights?)\b|[,:(])[ \t]*)+$");

    private enum Kind { Crest, Trough, Corner, Tip, Root, Height, Place }

    private sealed record Event(int Start, int End, Kind Kind, WingHeightLength Length = default, bool Signed = false, bool Gull = false, bool FromTip = false);

    private sealed class Record
    {
        public Kind? Name;
        public bool FromGull, Tip, Root, Signed;
        public List<Event> Places = [];
        public Event? Height;
        public List<Event> All = [];
        public bool HasPlace => Tip || Root || Places.Count > 0;
        public bool Complete => Height is not null && HasPlace;
    }

    /// <summary>The heights of these words, or null when they state none.</summary>
    public static WingHeightRequest? Read(string? words) => ReadAll(words) is { } read && (read.Points.Count > 0 || read.Problem is not null) ? read : null;

    /// <summary>The same with what was not read, also where no height is stated.</summary>
    public static WingHeightRequest? ReadAll(string? words) => string.IsNullOrWhiteSpace(words) ? null : Reading(words).Request;

    /// <summary>The text with blanks in the place of every height that is read, in the same length: the reader of sizes and speeds sees the rest.</summary>
    public static string Without(string words)
    {
        var (request, read) = Reading(words);
        if (request is null) return words;
        char[] left = words.ToCharArray();
        foreach (var (start, end) in read)
            for (int i = start; i < end; i++)
                if (left[i] is not ('\r' or '\n')) left[i] = ' ';
        return new(left);
    }

    /// <summary>The last part of a brief that states heights counts: a later wish replaces an earlier one. What the earlier part says of them is read too.</summary>
    private static (WingHeightRequest? Request, List<(int Start, int End)> Read) Reading(string words)
    {
        int later = WingRequestReader.LastPartAt(words);
        if (later <= 0) return ReadPart(words);
        var (last, read) = ReadPart(new string(' ', later) + words[later..]);
        var (first, before) = Reading(words[..later]);
        return (last ?? first, last is null ? before : [.. before, .. read]);
    }

    private static string Blank(string text, Regex what) => what.Replace(text, m => Regex.Replace(m.Value, @"[^\r\n]", " "));

    private static (WingHeightRequest? Request, List<(int Start, int End)> Read) ReadPart(string words)
    {
        string own = WingRequestReader.WithoutQuotations(words), text = Blank(Blank(own, Legend), Filler);
        var notes = new List<string>();
        var problems = new List<string>();
        bool gull = WingArch.IsGullAskedFor(own), tip = false;
        var spoken = new List<(int Start, int End, bool Tip)>();
        var records = Records(text, EventsOf(text, notes, problems, spoken), gull, problems);

        var points = new List<WingHeightPoint>();
        var used = new List<Record>();
        var corners = new List<Event>();
        foreach (var r in records)
        {
            if (r.Name == Kind.Corner && r.Height is null) { corners.AddRange(r.Places); if (r.HasPlace) used.Add(r); continue; }
            if (r.Name == Kind.Trough && (r.Height is null) != !r.HasPlace)
            {
                problems.Add(r.Height is null ? $"You gave no height for the trough at {r.Places[0].Length.Plain}. State it, for example -1 %." : $"You gave no place for the trough of {r.Height.Length.Plain}. State it in % of the half span."); // COPY-3000
                continue;
            }
            if (r.Name != Kind.Crest && !r.Complete || r.Height is null && !r.HasPlace) continue;
            used.Add(r);
            if (r.Root)
            {
                if (r.Height!.Length.Value != 0) problems.Add("Every height is measured from the root, so the root itself is 0."); // COPY-3001
                continue;
            }
            if (r.Tip)
            {
                if (tip && points.Last(p => p.Kind == WingHeightKind.Tip).Height != r.Height!.Length) problems.Add("You state two heights for the tip. State one."); // COPY-3002
                if (!tip) points.Add(new(WingHeightKind.Tip, new(100, false), r.Height!.Length));
                tip = true;
                continue;
            }
            var height = r.Height?.Length ?? new(CrestHeight, false);
            if (r.Name == Kind.Trough && !r.Signed && height.Value > 0)
            {
                height = height with { Value = -height.Value };
                notes.Add($"The trough is read as {height.Plain[1..]} below the root."); // COPY-3003
            }
            if (r.Height is null) notes.Add(string.Create(CultureInfo.InvariantCulture, $"You gave no height for the crest, so it takes the {CrestHeight:0.#} % of the built-in gull.")); // COPY-3004
            if (!r.HasPlace) notes.Add(string.Create(CultureInfo.InvariantCulture, $"You gave no place for the crest, so it stands at the {CrestPlace:0.#} % of the built-in gull.")); // COPY-3005
            var kind = r.Name switch { Kind.Crest => WingHeightKind.Crest, Kind.Trough => WingHeightKind.Trough, _ => WingHeightKind.Point };
            if (!r.HasPlace) points.Add(new(kind, new(CrestPlace, false), height));
            foreach (var place in r.Places) points.Add(new(kind, place.Length, height, place.FromTip));
        }
        if (gull && FlatTips.IsMatch(text)) problems.Add("\"Flat tips\" can mean tips at the height of the root, or something else. Write: tips level with the root. Or give the tip a height."); // COPY-3019
        bool droops = !tip || points.Any(p => p is { Kind: WingHeightKind.Tip, Height.Value: < 0 });
        string[] Unread(bool tips) => [.. spoken.Where(s => s.Tip == tips && !used.Any(r => r.All.Any(e => e.Start < s.End && e.End > s.Start)) && !Frame.Matches(own).Any(f => f.Index < s.End && f.Index + f.Length > s.Start))
            .Select(s => own[s.Start..s.End].Trim(' ', '\t', '-', ':')).Where(s => !(droops && Regex.IsMatch(s, @"^(?:\w+\s+)?droop\w*\s+tips?$", Options) && !Refused.IsMatch(s)))];
        string[] aboutTips = Unread(true), unread = gull || points.Count > 0 ? [.. Unread(false), .. aboutTips] : [];
        if (points.Count == 0 && problems.Count == 0) return (unread.Length == 0 ? null : new() { Points = [], NotRead = unread }, []);
        // "A 5 percent gull": the built-in gull, as it always was.
        bool panels = Panels.IsMatch(text) || used.Any(r => r.Name == Kind.Corner), straight = panels || Polyhedral.IsMatch(text) && !Gull.IsMatch(text) && !Smooth.IsMatch(text);
        if (problems.Count == 0 && !straight && gull && points is [{ Kind: WingHeightKind.Crest, Place: { Value: CrestPlace, Mm: false }, Height: { Value: CrestHeight, Mm: false } }] && used.All(r => !r.HasPlace)) return (unread.Length == 0 ? null : new() { Points = [], NotRead = unread }, []);
        if (panels && Smooth.IsMatch(text)) problems.Add("You ask for a smooth curve and for straight panels with corners. State one of them."); // COPY-3006
        foreach (var corner in corners.Where(c => !points.Any(p => p.Place == c.Length && p.FromTip == c.FromTip)))
            problems.Add($"You gave no height for the corner at {corner.Length.Plain}. State it, for example +2 %."); // COPY-3007
        if (!tip && points.Count > 0)
        {
            string none = aboutTips.Length > 0 ? "No height was read for the tip" : "You gave no height for the tip";
            var highest = points.MaxBy(p => p.Height.Value)!;
            if (points[^1].Height.Value > 0 && highest.Height.Value > 0)
            {
                points.Add(new(WingHeightKind.Tip, new(100, false), highest.Height with { Value = Math.Round(TipOverCrest * highest.Height.Value, 2) }));
                notes.Add($"{none}, so it stands {points[^1].Height.Plain[1..]} below the root, in the proportion of the built-in gull (crest 5 %, tip 8 % below)."); // COPY-3008
            }
            else
            {
                points.Add(new(WingHeightKind.Tip, new(100, false), new(0, points[^1].Height.Mm)));
                notes.Add($"{none}, so it is level with the root."); // COPY-3009
            }
        }
        if (gull && points is [{ Kind: WingHeightKind.Tip, Height: { Mm: false, Value: < CrestHeight } or { Value: <= 0 } }])
        {
            points.Insert(0, new(WingHeightKind.Crest, new(CrestPlace, false), new(CrestHeight, false)));
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"You gave no crest, so it is that of the built-in gull: {CrestHeight:0.#} % at {CrestPlace:0.#} %.")); // COPY-3010
        }
        points = [.. points.Where(p => p.Kind != WingHeightKind.Tip), .. points.Where(p => p.Kind == WingHeightKind.Tip)];
        var request = new WingHeightRequest { Points = points, Straight = straight, Notes = [.. notes.Distinct()], NotRead = unread };
        // A share is the same on every wing. Millimetres wait for the size of the wing.
        if (problems.Count == 0 && points.All(p => !p.Height.Mm && (!p.Place.Mm || p.Kind == WingHeightKind.Tip)))
            try { request.At(1); }
            catch (ContractError error) when (error.Code == WingHeightRequest.RefusalCode) { problems.Add(error.Reason!); }
        if (problems.Count > 0) request = request with { Problem = string.Join(" ", problems.Distinct()) };
        return (request, [.. SpansOf(own, used), .. Legend.Matches(own).Concat(Frame.Matches(own)).Select(m => (m.Index, m.Index + m.Length))]);
    }

    /// <summary>The stretches of text that a record was read from, without a number between that it did not take.</summary>
    private static IEnumerable<(int Start, int End)> SpansOf(string text, IEnumerable<Record> used)
    {
        foreach (var r in used)
        {
            var all = r.All.OrderBy(e => e.Start).ToList();
            for (int i = 0; i < all.Count; i++)
            {
                int start = all[i].Start, end = all[i].End;
                if (i > 0 && !text[all[i - 1].End..Math.Max(start, all[i - 1].End)].Any(char.IsDigit)) start = Math.Min(start, all[i - 1].End);
                else if (Loose.Match(text[..start]) is { Success: true } loose) start = loose.Index;
                yield return (start, end);
            }
        }
    }

    private static List<Event> EventsOf(string text, List<string> notes, List<string> problems, List<(int Start, int End, bool Tip)> spoken)
    {
        var events = new List<Event>();
        bool front = false;
        bool header = false, refused = false, elsewhere = false, list = false;
        bool millimetres = Regex.IsMatch(text, @"\bheights?\b[^.\n]*\bin\s+(?:mm|millimet)", Options), placesInMm = Regex.IsMatch(text, @"\bpositions?\b[^.\n]*\bin\s+(?:mm|millimet)", Options);
        int from = 0;
        string before = "\n";
        foreach (var cut in Separator.Matches(text).Select(m => (m.Index, m.Length, m.Value)).Append((Index: text.Length, Length: 0, Value: "\n")))
        {
            int at = from;
            string clause = text[from..cut.Index];
            from = cut.Index + cut.Length;
            if (before is "\n" or "." or ";" or "!" or "?")
            {
                string rest = text[at..];
                int stop = Separator.Matches(rest).FirstOrDefault(m => m.Value is "." or "!" or "?" or "\n")?.Index ?? -1;
                list = before == "\n" && ListLine.IsMatch(rest);
                // A line of a list belongs to what the lines above it speak of.
                front = (list || GoesOn.IsMatch(rest)) && header || ShapeNamed.IsMatch(stop < 0 ? rest : rest[..stop]);
                refused = Elsewhere.IsMatch(stop < 0 ? rest : rest[..stop]) || stop >= 0 && rest[stop] == '?' && Asking.IsMatch(rest);
                elsewhere = refused;
            }
            else if (before.Equals("but", StringComparison.OrdinalIgnoreCase) || before is "," && !elsewhere) refused = elsewhere = false;
            before = cut.Value;
            string body = Number.Replace(clause, m => new string(' ', m.Length));
            body = Regex.Replace(Blank(body, Reference), @"\b(?:half|semi)[\s-]*(?:wing\s*)?span\b|\balong\s+the\s+span\b|\bspanwise\b", m => new string(' ', m.Length), Options);
            var fronts = Front.Matches(clause).Concat(Name.Matches(body).Where(m => !m.Groups["root"].Success && !m.Groups["tip"].Success)).Select(m => (m.Index, End: m.Index + m.Length)).ToArray();
            var foreign = Foreign.Matches(body).Select(m => (m.Index, End: m.Index + m.Length)).ToArray();
            // Words of a tip, a crest or a trough. Whoever reads no height of them names them.
            if (!elsewhere && !Foreign.IsMatch(body) && !OtherOfTip.IsMatch(body) && Name.Matches(body).FirstOrDefault(m => !m.Groups["root"].Success && !m.Groups["corner"].Success) is { } about && Loose.Replace(body[..about.Index], "").Trim().Length + body[(about.Index + about.Length)..].Trim().Length > 0)
                spoken.Add((at, at + clause.Length, about.Groups["tip"].Success));
            if (Refused.IsMatch(clause)) refused = true;
            if (fronts.Length > 0 || foreign.Length > 0) front = fronts.Length > 0;
            if (!list && (fronts.Length > 0 || foreign.Length > 0 || front)) header = front && (foreign.Length == 0 || fronts.Any(f => !clause[f.Index..f.End].StartsWith("height", StringComparison.OrdinalIgnoreCase)));
            if (!front || refused) continue;

            static int Away((int Index, int End) word, int start, int end) => word.End <= start ? start - word.End : word.Index >= end ? word.Index - end : 0;
            bool Own(int start, int end) => foreign.Length == 0 || fronts.Length > 0 && fronts.Min(w => Away(w, start, end)) < foreign.Min(w => Away(w, start, end));
            var found = new List<Event>();
            int numberBefore = 0;
            var numbers = Number.Matches(clause).ToList();
            foreach (Match m in numbers)
            {
                int start = m.Index, end = m.Index + m.Length;
                string ahead = clause[..start], behind = clause[end..];
                var sign = m.Groups["sign"];
                bool signed = sign.Success && sign.Value != "±" && !(m.Groups["n"].Index > sign.Index + 1 && !Regex.IsMatch(ahead, @"(?:[:=(]|\b(?:at|to|of|by|is|tips?|crests?|troughs?))\s*$", Options));
                if (!signed) start = m.Groups["n"].Index;
                if (!Own(start, end)) { numberBefore = end; continue; }
                string since = clause[numberBefore..m.Index];
                numberBefore = end;
                bool mm = !m.Groups["pct"].Success;
                double value = double.Parse(m.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture) * (m.Groups["cm"].Success ? 10 : 1);
                if (m.Groups["whole"].Success) { notes.Add(string.Create(CultureInfo.InvariantCulture, $"{value:0.##} % of the whole span is read as {2 * value:0.##} % of the half span.")); value *= 2; } // COPY-3011
                if (m.Groups["span"].Success) notes.Add("You wrote % of the span. It is read as % of the half span, from the root to one tip."); // COPY-3012
                if (RangeBefore.Match(ahead) is { Success: true } range && double.Parse(range.Groups["a"].Value.Replace(',', '.'), CultureInfo.InvariantCulture) != 0 && !signed)
                {
                    problems.Add($"{range.Groups["a"].Value} to {m.Groups["n"].Value} {(mm ? "mm" : "%")} is a range. State one height for each place."); // COPY-3013
                    continue;
                }
                bool nearTip = FromTip.Match(behind) is { Success: true }, downBehind = DownBehind.IsMatch(behind), upBehind = UpBehind.IsMatch(behind);
                bool tipHere = Name.Matches(Blank(since, Reference)).LastOrDefault() is { } last && (last.Groups["tip"].Success || last.Groups["root"].Success);
                // "A gull wing 900 mm" is a span, and "a gull of 20 mm" a height.
                bool gullHere = !signed && (GullBefore.Match(ahead) is { Success: true } gullWord && (!mm || Regex.IsMatch(gullWord.Value, @"\b(?:of|by|high|height)\s*$", Options)) || GullBehind.IsMatch(behind)) && !(mm && value > 150);
                if (FlatTo.Match(ahead) is { Success: true } flat && !signed && events.Concat(found).LastOrDefault(e => e.Kind == Kind.Height) is { } held)
                {
                    found.Add(new(flat.Index, end, Kind.Place, new(value, mm)));
                    found.Add(held with { Start = end, End = end, Gull = false });
                    continue;
                }
                bool place = !signed && !gullHere && (nearTip || PlaceBehind.IsMatch(behind) || !downBehind && !upBehind && !HeightBefore.IsMatch(ahead) &&
                    (PlaceBefore.IsMatch(ahead) && !tipHere || Regex.IsMatch(behind, @"^\s*(?:[:=]|[+\-−]\s?\d|0\b)")));
                if (place)
                {
                    var tail = nearTip ? FromTip.Match(behind) : PlaceBehind.Match(behind);
                    int lead = PlaceBefore.Match(ahead) is { Success: true } word ? word.Index : start;
                    found.Add(new(lead, end + tail.Length, Kind.Place, new(value, mm), FromTip: nearTip));
                    continue;
                }
                if (AgainstAnother.IsMatch(behind)) { problems.Add($"{value.ToString("0.##", CultureInfo.InvariantCulture)} {(mm ? "mm" : "%")} is stated against another place. State every height against the root."); continue; } // COPY-3014
                int down = DownBefore.Matches(since).LastOrDefault()?.Index ?? -1, up = UpBefore.Matches(since).LastOrDefault()?.Index ?? -1;
                bool falls = !upBehind && down > up;
                if (!signed && !downBehind && falls && value != 0 && Regex.IsMatch(since, @"\bto\s*$", Options))
                {
                    problems.Add($"\"{since.Trim()} {value.ToString("0.##", CultureInfo.InvariantCulture)} {(mm ? "mm" : "%")}\" can be above or below the root. Write + or - before the number."); // COPY-3015
                    continue;
                }
                bool negative = signed && sign.Value is not "+" || downBehind || !signed && falls;
                var direction = downBehind ? DownBehind.Match(behind) : upBehind ? UpBehind.Match(behind) : Match.Empty;
                int close = end + direction.Length;
                if (direction.Length > 0 && Regex.Match(clause[close..], @"^\s*(?:than\s+)?(?:the\s+)?(?:root|cent(?:re|er)|middle)(?:\s+(?:chord|section))?\b", Options) is { Success: true } against) close += against.Length;
                found.Add(new(start, close, Kind.Height, new(negative ? -value : value, mm), signed || downBehind || upBehind || falls || up >= 0, gullHere));
            }
            string open = Number.Replace(clause, m => new string('%', m.Length));
            foreach (Match m in Bare.Matches(open))
            {
                bool zero = !m.Groups["sign"].Success;
                // A bare 0 is a height beside the root, a tip or a place, and nowhere else.
                if (zero && !Name.IsMatch(clause) && !Regex.IsMatch(open[..m.Index], @"[:=%]\s*$|^\s*$") || !Own(m.Index, m.Index + m.Length)) continue;
                double value = double.Parse(m.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                found.Add(new(m.Index, m.Index + m.Length, Kind.Height, new(m.Groups["sign"].Value is "" or "+" ? value : -value, millimetres), true));
            }
            if (found.Any(e => e.Kind == Kind.Height) || list)
                foreach (Match m in BarePlace.Matches(open)) found.Add(new(m.Index, m.Index + m.Length, Kind.Place, new(double.Parse(m.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture), placesInMm)));
            if (list && Regex.Match(open, @"^\s*[-*•–]?\s*(?<n>\d+(?:[.,]\d+)?)\s*[:=]") is { Success: true } first)
                found.Add(new(first.Groups["n"].Index, first.Groups["n"].Index + first.Groups["n"].Length, Kind.Place, new(double.Parse(first.Groups["n"].Value.Replace(',', '.'), CultureInfo.InvariantCulture), placesInMm)));
            foreach (Match m in Fraction.Matches(clause))
            {
                double Of(string name, double percent) => m.Groups[name].Success ? percent : 0;
                if (m.Groups["mid"].Success) notes.Add("Mid-span is read as 50 % of the half span, the middle of one half."); // COPY-3017
                found.Add(new(m.Index, m.Index + m.Length, Kind.Place, new(Math.Round(Of("half", 50) + Of("mid", 50) + Of("third", 100 / 3.0) + Of("thirds", 200 / 3.0) + Of("quarter", 25) + Of("quarters", 75), 2), false)));
            }
            foreach (Match m in Level.Matches(clause)) found.Add(new(m.Index, m.Index + m.Length, Kind.Height, new(0, false), true));
            string named = Blank(Blank(clause, Level), Reference);
            foreach (Match m in Name.Matches(Blank(named, Fraction)))
            {
                var kind = m.Groups["crest"].Success ? Kind.Crest : m.Groups["trough"].Success ? Kind.Trough : m.Groups["corner"].Success ? Kind.Corner : m.Groups["tip"].Success ? Kind.Tip : Kind.Root;
                if (!found.Any(e => m.Index >= e.Start && m.Index < e.End)) found.Add(new(m.Index, m.Index + m.Length, kind));
            }
            // "At the root" in the reference words is a place where the height of 0 stands beside it.
            foreach (Match m in Regex.Matches(named.Length == 0 ? "" : clause, @"\bat\s+the\s+root\b", Options)) if (!found.Any(e => m.Index < e.End && e.Start < m.Index + m.Length)) found.Add(new(m.Index, m.Index + m.Length, Kind.Root));
            events.AddRange(found.OrderBy(e => e.Start).Select(e => e with { Start = e.Start + at, End = e.End + at }));
        }
        return events;
    }

    private static List<Record> Records(string text, List<Event> events, bool gull, List<string> problems)
    {
        var records = new List<Record>();
        var now = new Record();
        void Flush()
        {
            if (now.All.Count > 0) records.Add(now);
            now = new();
        }
        for (int i = 0; i < events.Count; i++)
        {
            var e = events[i];
            string gap = i == 0 ? "" : text[Math.Min(events[i - 1].End, e.Start)..e.Start];
            // "Crests of 2 % at 30 % and 70 %": a number behind a place, joined to it and with no place of its own, is one more place.
            if (e is { Kind: Kind.Height, Signed: false } && i > 0 && events[i - 1].Kind == Kind.Place && !Beside(i, Kind.Place) &&
                Regex.IsMatch(gap, now.Height is null ? @"^\s*(?:and|&)\s*$" : @"^\s*(?:,|and|,\s*and|&)\s*$", Options)) e = e with { Kind = Kind.Place };
            // A sentence ends a height. So does a line.
            if (Regex.IsMatch(gap, @"[\n;!?]|\.(?!\d)")) Flush();
            switch (e.Kind)
            {
                case Kind.Crest or Kind.Trough or Kind.Corner:
                    // "+2 % at 50 %, the crest": the name stands behind, and no number follows it.
                    bool behind = now.Complete && now.Name is null && Regex.IsMatch(gap, @"^\s*[,(]?\s*(?:as\s+)?(?:the|an?|is)?\s*$", Options) && Regex.IsMatch(text[e.End..], @"^\s*(?:$|[,;.)\n]|and\b|then\b)", Options);
                    if (!behind && (now.Complete || now.Tip || now.Root || now.Name is not null && !(now.FromGull && e.Kind == Kind.Crest && !now.HasPlace))) Flush();
                    (now.Name, now.FromGull) = (e.Kind, false);
                    break;
                case Kind.Tip or Kind.Root:
                    if (now.HasPlace || now.Name is not null || now.Height is not null && Separator.IsMatch(gap)) Flush();
                    if (e.Kind == Kind.Tip) now.Tip = true; else now.Root = true;
                    break;
                case Kind.Place:
                    bool next = now.Places.Count > 0 && Regex.IsMatch(gap, @"^\s*(?:,|and|,\s*and|&)\s*(?:at\s+)?$", Options) && !(now.Height is not null && Beside(i, Kind.Height));
                    if (!next && (now.HasPlace || now.Complete)) Flush();
                    now.Places.Add(e);
                    break;
                default:
                    if (now.Height is not null) Flush();
                    (now.Height, now.Signed) = (e, e.Signed);
                    if (e.Gull) (now.Name, now.FromGull) = (Kind.Crest, true);
                    break;
            }
            now.All.Add(e);
        }
        Flush();
        // "A gull wing, 3 % high": a height without a name or a place is that of the crest.
        if (gull && !records.Any(r => r.Name == Kind.Crest) && records.FirstOrDefault(r => r is { Name: null, HasPlace: false, Signed: true, Height.Length.Value: > 0 }) is { } crest) crest.Name = Kind.Crest;
        bool others = records.Any(r => r.Complete && !r.Tip && !r.Root || r.Name == Kind.Crest && (r.Height is not null || r.HasPlace));
        // A tip of 30 mm without a word of height is a chord or a radius, unless other heights stand beside it.
        foreach (var r in records.Where(r => r is { Tip: true, Signed: false, Height.Length.Value: not 0 }).ToArray())
        {
            if (others && !r.Height!.Length.Mm) problems.Add($"The tip of {r.Height!.Length.Plain} can be above or below the root. Write + or - before the number."); // COPY-3016
            records.Remove(r);
        }
        return records;

        // "+2 % at 50 % and 75 % -1 %": the second place has a height of its own.
        bool Beside(int i, Kind kind) => i + 1 < events.Count && events[i + 1].Kind == kind && !Separator.IsMatch(text[Math.Min(events[i].End, events[i + 1].Start)..events[i + 1].Start]);
    }
}

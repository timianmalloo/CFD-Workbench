using System.Text.RegularExpressions;

namespace CfdWorkbench.Core.WingDesign;

/// <summary>Whether a person asks for a shape or refuses it. The one place for it: each shape gives its names and nothing else.</summary>
internal static partial class ShapeWish
{
    /// <summary>What turns a shape down when it stands before it in the same part of a sentence.</summary>
    [GeneratedRegex(@"\b(?:anything\s+but|nothing\s+like|(?:do|does|did)(?:\s+not|n['’]?t)\s+(?:\w+\s+)?(?:want|need|like|use|make|give|draw|take|try|choose)|(?:not|never)\s+(?:use|make|give|draw|take|try|choose)|no|not(?!\s+wait\b)|never(?!\s+had\b)|without|except|skip|drop|forget|done\s+with|avoid\w*|less(?:\s+of)?|instead\s+of|rather\s+than|opposed\s+to|hate[ds]?|dislike[ds]?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Refusal();

    /// <summary>What ends a refusal: a new request ("to avoid ventilation use a gull wing") or a new noun ("less drag and a gull wing").</summary>
    [GeneratedRegex(@"\b(?:use|want|make|give|draw|take|try|choose|prefer|but|(?:and|with)\s+(?:an?|the|my))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Request();

    /// <summary>What turns a shape down behind it: "is not what I want", "looks goofy", "? no".</summary>
    [GeneratedRegex(@"^[^.,;\n]{0,40}?(?:\b(?:is|was|are|were)(?:\s+not|n['’]?t)\s+(?:what|for\s+me|wanted|needed|my)\b|\blooks?\s+(?:\w+\s+)?(?:goofy|bad|wrong|ugly|silly|awful|terrible|stupid)\b|\bhate[ds]?\b|\bdislike[ds]?\b|\bno\s+thanks?\b|[?:]\s*no\b|\bmistake\b|\btoo\s+much\b|\bout\s+of\s+the\s+question\b)|^\s+on\s+my\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RefusalBehind();

    /// <summary>What makes the word the name of a product: "my board is called Gull".</summary>
    [GeneratedRegex(@"\b(?:called|named|nicknamed|name\s+is|brand\s+is|model\s+is)\s+(?:the\s+)?[""'“‘]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NameBefore();

    /// <summary>The same by a size behind it without a unit: "Gull 900". "A gull wing 900 mm wide" and "gull, 10 to 20 kn" are none.</summary>
    [GeneratedRegex(@"^[\s-]+\d{3,4}(?!\d|[.,]\d|\s*(?:%|percent\b|per\s+cent\b|[cm]?m[²2]?\b|sq|square|kn\b|kt|knots?\b|k?g\b|in\b|inch|to\s+\d|[-–]\s*\d))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NameBehind();

    /// <summary>True when one of the places that <paramref name="names"/> finds is asked for.</summary>
    internal static bool IsAskedFor(string words, Regex names) => AskedFor(words, names).Any();

    /// <summary>The names of a shape in these words that are asked for and not refused, as typed.</summary>
    internal static IEnumerable<string> AskedFor(string words, Regex names)
    {
        var said = names.Matches(words).Select(m => (m.Index, m.Value, Asked: Asks(words, m))).ToArray();
        // "Gull wing" and, in words that the person added later, "no gull": the later words count.
        int from = said.Where(s => s.Asked == false).Select(s => WingRequestReader.PartsOf(words).Last(p => p <= s.Index)).DefaultIfEmpty(0).Max();
        return said.Where(s => s.Asked == true && s.Index >= from).Select(s => s.Value);
    }

    /// <summary>True: asked for. False: refused. Null: the name of something else.</summary>
    private static bool? Asks(string words, Match m)
    {
        // "The trailing edge should not be straighter": the name itself holds the refusal.
        if (Refusal().IsMatch(m.Value)) return false;
        string before = words[..m.Index];
        if (NameBefore().IsMatch(before) || NameBehind().IsMatch(words[(m.Index + m.Length)..])) return null;
        before = before[(before.LastIndexOfAny(['.', ',', ';', ':', '!', '?', '\n']) + 1)..];
        if (Refusal().Matches(before).LastOrDefault() is { } refusal && !Request().IsMatch(before[(refusal.Index + refusal.Length)..])) return false;
        return !RefusalBehind().IsMatch(words[(m.Index + m.Length)..]);
    }
}

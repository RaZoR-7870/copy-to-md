using System.Text;
using System.Text.RegularExpressions;

namespace CopyToMd.Conversion;

/// <summary>Conservative, local repair of visual lines copied from documents.</summary>
internal static partial class LineBreakRepair
{
    // Common compound prefixes are not discretionary hyphens. A soft hyphen,
    // in contrast, explicitly marks a discretionary break.
    private static readonly HashSet<string> CompoundPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "all", "cross", "data", "deep", "end", "fine", "first", "full", "high", "in", "large",
        "long", "low", "mid", "multi", "non", "off", "on", "out", "pre", "post", "real",
        "self", "semi", "short", "single", "small", "state", "time", "two", "user", "well", "zero"
    };

    private static bool Han(char c) => c is >= '\u3400' and <= '\u9fff' or >= '\uf900' and <= '\ufaff';
    private static bool EastAsian(char c) => Han(c) || c is >= '\u3000' and <= '\u303f' or '，' or '；' or '：' or '！' or '？' or '（' or '）';

    internal static bool IsProse(string text) =>
        !Structure().IsMatch(text) && !text.Contains("://", StringComparison.Ordinal);

    internal static string CleanSpaces(string text)
    {
        if (text.Length < 3 || !text.Any(Han)) return text;
        return HanSpace().Replace(text, "");
    }

    // null keeps a paragraph boundary. Empty joins without adding a space.
    internal static string? Separator(string left, string right, bool soft, out bool removeHyphen)
    {
        removeHyphen = false;
        if (left.Length == 0 || right.Length == 0) return soft ? " " : null;
        var last = left[^1];
        var next = right[0];
        if (last is '-' or '\u00ad' or '\u2010' && char.IsAsciiLetterLower(next))
        {
            var start = left.Length - 1;
            while (start > 0 && char.IsAsciiLetter(left[start - 1])) start--;
            var word = left[start..^1];
            if (word.Length > 0 && (last == '\u00ad' || word.Any(char.IsLower)))
            {
                removeHyphen = last == '\u00ad' || (word.Length >= 3 &&
                    !CompoundPrefixes.Contains(word) && (start == 0 || left[start - 1] != '-'));
                return "";
            }
        }

        var cjk = EastAsian(last) || EastAsian(next);
        if (!soft)
        {
            if ("。！？；：.!?;:…".Contains(last)) return null;
            if (cjk)
            {
                if (left.Length < 8 && !"，、的了在与和是".Contains(last)) return null;
            }
            else
            {
                if (left.Length < 15 || !left.Contains(' ') || !char.IsAsciiLetterLower(next) ||
                    !(char.IsAsciiLetterOrDigit(last) || last is ',' or ')' or '"')) return null;
            }
        }

        return cjk || ",.;:!?)]".Contains(next) || last == '(' ? "" : " ";
    }

    internal static string Repair(string text)
    {
        if (!text.Contains('\n') && !text.Contains('\f') && !text.Any(Han)) return text;
        var lines = PageLines(text);
        var output = new StringBuilder(text.Length);
        string? close = null;
        string? previous = null;
        var first = true;
        foreach (var raw in lines)
        {
            var trimmed = raw.TrimStart();
            var literal = close != null;
            if (close != null)
            {
                if (trimmed.StartsWith(close, StringComparison.Ordinal)) close = null;
            }
            else if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                close = trimmed[..3];
                literal = true;
            }
            else if (trimmed.StartsWith("$$", StringComparison.Ordinal) || trimmed.StartsWith(@"\[", StringComparison.Ordinal))
            {
                var end = trimmed[0] == '$' ? "$$" : @"\]";
                if (!trimmed[2..].Contains(end, StringComparison.Ordinal)) close = end;
                literal = true;
            }

            var prose = !literal && raw.Length > 0 && !char.IsWhiteSpace(raw[0]) &&
                IsProse(raw);
            var line = prose ? CleanSpaces(raw) : raw;
            bool drop = false;
            var separator = previous != null && prose
                ? Separator(previous, line, false, out drop) : null;
            if (!first)
            {
                if (separator == null) output.Append('\n');
                else
                {
                    if (drop) output.Length--;
                    output.Append(separator);
                }
            }
            output.Append(line);
            first = false;
            previous = prose && !line.EndsWith(' ') ? line : null;
        }

        return output.ToString();
    }

    private static IEnumerable<string> PageLines(string text)
    {
        // Only strip repeated margins at actual page boundaries. A bare number
        // in a paragraph, dataset, or list isn't sufficient evidence of a page.
        if (!text.Contains('\f')) return text.Split('\n');
        var pages = text.Split('\f').Select(page => page.Trim('\n').Split('\n')).ToArray();
        if (pages.Any(page => page.Any(line => line.Contains("```") || line.Contains("~~~") || line.Contains("$$"))))
            return text.Split('\n');
        var margins = new Dictionary<(bool Top, string Label), int>();
        var edges = new List<(string[] Page, int Index, bool Top, string Label)>();
        foreach (var page in pages)
        {
            if (page.Length < 2) continue;
            foreach (var top in new[] { true, false })
            {
                var i = top ? 0 : page.Length - 1;
                if (PageNumber().IsMatch(page[i].Trim()))
                {
                    page[i] = "";
                    i += top ? 1 : -1;
                }
                var label = page[i].Trim();
                if (page.Length < 3 || label.Length is < 3 or > 100 || Structure().IsMatch(label) ||
                    "。！？.!?;；".Contains(label[^1])) continue;
                edges.Add((page, i, top, label));
                margins[(top, label)] = margins.GetValueOrDefault((top, label)) + 1;
            }
        }
        foreach (var edge in edges)
        {
            if (margins[(edge.Top, edge.Label)] >= 2 && edge.Page.Count(s => s.Length > 0) > 1)
                edge.Page[edge.Index] = "";
        }
        return pages.SelectMany(page => string.Join('\n', page).Trim('\n').Split('\n'));
    }

    [GeneratedRegex(@"(?<=[\u3400-\u9fff])[ \u00a0\u3000]+(?=[\u3400-\u9fff])")]
    private static partial Regex HanSpace();

    [GeneratedRegex(@"^(?:[•◦▪·∙#>+*~-]|[lmn]\s|\(?\d{1,9}[.)、]|[（(][一二三四五六七八九十\d]+[）)]|[一二三四五六七八九十]+、|(?:def|class|import|return|else|const|let|var)\b)|[\t|`$\\={}_<>]|[+*/^]\s|(?:if|while|for)\s*\(|;\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Structure();

    [GeneratedRegex(@"^(?:(?:page\s*|第\s*)?\d{1,5}(?:\s*(?:of|/)\s*\d{1,5}|\s*页)?|[-–—]\s*\d{1,5}\s*[-–—])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PageNumber();
}

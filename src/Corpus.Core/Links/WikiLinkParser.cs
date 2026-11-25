using System.Text.RegularExpressions;

namespace Corpus.Core.Links;

/// <summary>A wiki-style link as written in a note: [[target#anchor|label]].</summary>
public sealed record WikiLink(string Raw, string Target, string? Anchor, string? Label);

public static partial class WikiLinkParser
{
    /// <summary>
    /// Extracts wiki links from a markdown body (front matter already removed).
    /// Links inside fenced code blocks and inline code are ignored, as are
    /// same-note anchors like [[#heading]]. Results are in document order,
    /// with exact repeats removed.
    /// </summary>
    public static IReadOnlyList<WikiLink> Parse(string? markdownBody)
    {
        if (string.IsNullOrWhiteSpace(markdownBody))
            return [];

        var text = InlineCodeRegex().Replace(FencedCodeRegex().Replace(markdownBody, ""), "");

        var links = new List<WikiLink>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match match in WikiLinkRegex().Matches(text))
        {
            var target = match.Groups["target"].Value.Trim();
            if (target.Length == 0)
                continue;

            var raw = match.Value;
            if (!seen.Add(raw))
                continue;

            links.Add(new WikiLink(
                raw,
                target,
                NullIfEmpty(match.Groups["anchor"]),
                NullIfEmpty(match.Groups["label"])));
        }

        return links;
    }

    private static string? NullIfEmpty(Group group)
    {
        if (!group.Success)
            return null;

        var value = group.Value.Trim();
        return value.Length == 0 ? null : value;
    }

    [GeneratedRegex(@"\[\[(?<target>[^\[\]|#\r\n]*)(?:#(?<anchor>[^\[\]|\r\n]*))?(?:\|(?<label>[^\[\]\r\n]*))?\]\]")]
    private static partial Regex WikiLinkRegex();

    [GeneratedRegex(@"^[ \t]*(```|~~~)[^\n]*\n.*?^[ \t]*\1[ \t]*$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex FencedCodeRegex();

    [GeneratedRegex(@"`[^`\r\n]*`")]
    private static partial Regex InlineCodeRegex();
}

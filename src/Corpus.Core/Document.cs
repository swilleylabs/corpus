using System.Text.RegularExpressions;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Corpus.Core;

public class CorpusDocument(string filePath, CorpusDocumentContent content)
{
    public string FilePath { get; } = filePath;
    public string Id { get; } = content.FrontMatter?.PermanentId ?? "";
    public string Title { get; } = content.GetTitle();
    public CorpusDocumentContent Content => content;
}

public record CorpusDocumentContent
{
    public DocumentMeta? FrontMatter { get; }
    public string Value { get; }
    public string MarkdownBody { get; }

    public CorpusDocumentContent(string? markdown, IMarkdownParser markdownParser)
    {
        Value = markdown ?? string.Empty;
        if (string.IsNullOrWhiteSpace(Value))
        {
            FrontMatter = null;
            _html = string.Empty;
            MarkdownBody = string.Empty;
        }
        else
        {
            var parsed = markdownParser.Deserialize<DocumentMeta>(Value);
            FrontMatter = parsed.meta;
            _html = parsed.html;
            MarkdownBody = parsed.markdownBody;
        }
    }

    /// <summary>Whether the note has a level-1 heading; notes without one are titled "Untitled".</summary>
    public bool HasTitle => Regex.IsMatch(_html, @"<h1\b[^>]*>(.*?)<\/h1>");

    public string GetTitle()
    {
        string pattern = @"<h1\b[^>]*>(.*?)<\/h1>";

        Match match = Regex.Match(_html, pattern);
        if (match.Success)
        {
            return match.Groups[1].Value;
        }

        return "Untitled";
    }

    /// <summary>
    /// Section headings (levels 2-6) in document order. The level-1 heading is the
    /// title and is left out. Headings inside code blocks don't count.
    /// </summary>
    public IReadOnlyList<string> GetHeadings()
    {
        if (string.IsNullOrWhiteSpace(MarkdownBody))
            return [];

        return Markdig.Markdown.Parse(MarkdownBody)
            .Descendants<HeadingBlock>()
            .Where(h => h.Level >= 2 && h.Inline is not null)
            .Select(h => string.Concat(h.Inline!.Descendants<LeafInline>().Select(InlineText)).Trim())
            .Where(text => text.Length > 0)
            .ToList();

        static string InlineText(LeafInline inline) => inline switch
        {
            LiteralInline literal => literal.Content.ToString(),
            CodeInline code => code.Content,
            _ => ""
        };
    }

    public IReadOnlyCollection<string> GetOutgoingLinks() =>
        Links.WikiLinkParser.Parse(MarkdownBody)
            .Select(l => l.Target)
            .Distinct()
            .ToList();

    public string ToPlainText()
    {
        if (string.IsNullOrWhiteSpace(MarkdownBody))
            return string.Empty;

        var text = Regex.Replace(MarkdownBody, @"#{1,6}\s", "");
        return text.Trim();
    }

    public static List<string> GetTags(string? tags)
    {
        return string.IsNullOrEmpty(tags)
            ? []
            : tags.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.ToLowerInvariant())
                .Distinct()
                .ToList();
    }

    public string GetExcerpt()
    {
        var html = RemoveTitleFromHtml();
        var htmlStripped = Regex.Replace(html, "<.*?>", string.Empty);

        if (htmlStripped.Length >= 45)
        {
            return string.Concat(htmlStripped.AsSpan(0, 45), "...");
        }

        return htmlStripped;
    }

    public string ToRenderedContent()
    {
        var html = RemoveTitleFromHtml();
        return html;
    }

    public string ToSearchContent()
    {
        var html = RemoveTitleFromHtml();
        var htmlStripped = Regex.Replace(html, "<.*?>", string.Empty);
        return htmlStripped;
    }

    private readonly string _html;

    private static readonly Regex FirstH1Regex = new(@"<h1\b[^>]*>.*?</h1>", RegexOptions.Singleline);

    // Removes only the title heading element. Replacing the title text everywhere
    // would also delete every mention of the title from the body.
    private string RemoveTitleFromHtml() => FirstH1Regex.Replace(_html, string.Empty, 1);
}

public class DocumentMeta
{
    public string PermanentId { get; set; } = Guid.NewGuid().ToString();
    public string Type { get; init; } = "default";
    public List<string> Tags { get; set; } = [];
    // Other names [[links]] can use for this note. Null so it stays out of
    // front matter that Corpus writes unless the user adds it.
    public List<string>? Aliases { get; set; }
    public bool Pinned { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public Dictionary<string, object> Extra { get; set; } = new();
}
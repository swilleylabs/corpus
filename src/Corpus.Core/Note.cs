using System.Text.RegularExpressions;

namespace Corpus.Core;

public class Note(string filePath, NoteContent content)
{
    public string FilePath { get; } = filePath;
    public string Id { get; } = content.FrontMatter.PermanentId;
    public string Title { get; } = content.GetTitle();
    public NoteContent Content => content;
}

public record NoteContent
{
    public NoteMeta FrontMatter { get; }
    public string Value { get; }
    public string MarkdownBody { get; }

    public NoteContent(NoteMeta meta, string markdownBody, IMarkdownParser markdownParser)
    {
        FrontMatter = meta;
        Value = markdownParser.Serialize(meta, markdownBody);
        MarkdownBody = markdownBody;
    }

    public NoteContent(string? markdown, IMarkdownParser markdownParser)
    {
        Value = markdown ?? string.Empty;
        if (string.IsNullOrWhiteSpace(Value))
        {
            FrontMatter = new NoteMeta();
            _html = string.Empty;
            MarkdownBody = string.Empty;
        }
        else
        {
            var parsed = markdownParser.Deserialize<NoteMeta>(Value);
            FrontMatter = parsed.meta;
            _html = parsed.html;
            MarkdownBody = parsed.markdownBody;
        }
    }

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

    public IReadOnlyCollection<string> GetOutgoingLinks()
    {
        if (string.IsNullOrWhiteSpace(Value))
            return [];

        var regex = new Regex(@"\[\[([^|\]]+)(?:\|.*?)?\]\]");

        return regex.Matches(Value)
            .Select(m => m.Groups[1].Value.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct()
            .ToList();
    }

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

    private string RemoveTitleFromHtml()
    {
        string pattern = @"<h1\b[^>]*>(.*?)<\/h1>";
        string title = "";

        Match match = Regex.Match(_html, pattern);
        if (match.Success)
        {
            title = match.Groups[1].Value;
        }

        if (string.IsNullOrEmpty(title))
            return _html;

        return _html.Replace(title, "");
    }
}

public class NoteMeta
{
    public string PermanentId { get; set; } = Guid.NewGuid().ToString();
    public string Type { get; set; } = "note";
    public List<string> Tags { get; set; } = ["untagged"];
    public bool Pinned { get; set; } = false;
    public DateTime? CreatedAt { get; set; } = null;
    public Dictionary<string, object>? Extra { get; set; }
}
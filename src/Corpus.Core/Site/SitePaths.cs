namespace Corpus.Core.Site;

/// <summary>
/// Relative URLs between site pages and back to the notes' own files. Paths here are
/// relative to the site root (e.g. "notes/work/plan.html") or the corpus root, with '/'.
/// Every URL is relative, so the site works opened straight from disk.
/// </summary>
public static class SitePaths
{
    public const string NotesDir = "notes";
    public const string TagsDir = "tags";

    /// <summary>"work/Retry Policy.md" → "notes/work/Retry Policy.html".</summary>
    public static string NotePage(string notePath)
    {
        var withoutExtension = notePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? notePath[..^3] : notePath;
        return $"{NotesDir}/{withoutExtension}.html";
    }

    /// <summary>The URL from one site page to another.</summary>
    public static string Href(string fromPage, string toPage)
    {
        var fromDir = Segments(fromPage)[..^1];
        var to = Segments(toPage);

        var common = 0;
        while (common < fromDir.Length && common < to.Length - 1 &&
               string.Equals(fromDir[common], to[common], StringComparison.Ordinal))
        {
            common++;
        }

        var ups = Enumerable.Repeat("..", fromDir.Length - common);
        return string.Join('/', ups.Concat(to[common..].Select(Escape)));
    }

    /// <summary>The URL from a site page to a file in the corpus itself, e.g. an image next to a note.</summary>
    public static string HrefToCorpusFile(string fromPage, string corpusRelativePath)
    {
        // Up out of the page's folders, then out of site/ and .corpus/ to the corpus root.
        var ups = Enumerable.Repeat("..", Segments(fromPage).Length - 1 + 2);
        return string.Join('/', ups.Concat(Segments(corpusRelativePath).Select(Escape)));
    }

    /// <summary>The folder that relative links in a note resolve from, e.g. "work" for "work/plan.md".</summary>
    public static string NoteFolder(string notePath)
    {
        var slash = notePath.LastIndexOf('/');
        return slash < 0 ? "" : notePath[..slash];
    }

    /// <summary>Joins a folder and a relative path, resolving "." and "..". Leading ".." stay when the path leaves the corpus.</summary>
    public static string Combine(string folder, string relativePath)
    {
        var result = new List<string>();
        foreach (var segment in Segments(folder).Concat(Segments(relativePath)))
        {
            if (segment == ".")
                continue;
            if (segment == ".." && result.Count > 0 && result[^1] != "..")
                result.RemoveAt(result.Count - 1);
            else
                result.Add(segment);
        }

        return string.Join('/', result);
    }

    private static string[] Segments(string path) =>
        path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static string Escape(string segment) => segment == ".." ? segment : Uri.EscapeDataString(segment);
}

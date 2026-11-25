using System.ComponentModel;
using System.Text.RegularExpressions;
using Corpus.Core;
using Corpus.Core.Health;
using Corpus.Core.IO;
using Corpus.Core.Links;
using Corpus.Core.Search;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Corpus.Mcp;

/// <summary>
/// The corpus's MCP tools. Every tool only reads: nothing here writes to notes,
/// the index, or the cache. The index and graph are reloaded on every call so a
/// `corpus index` run shows up without restarting the server.
/// </summary>
[McpServerToolType]
public sealed partial class CorpusTools(
    CorpusPathFindResult corpus,
    ICorpusEngine engine,
    IFileSystem fileSystem,
    IMarkdownParser markdownParser)
{
    internal const int MaxNoteCharacters = 200_000;

    [McpServerTool(Name = "search", Title = "Search notes",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Keyword search over the notes in this corpus, ranked by relevance. " +
                 "Matching is on words, not meaning, so if results look thin, search again with synonyms " +
                 "or related terms. Supports quoted phrases, AND/OR, and capitalized field prefixes like Title:term or Tags:term. " +
                 "Ranking: score = textScore × linkBoost, where linkBoost = 1 + 0.3 × ln(1 + backlinkCount), " +
                 "so notes many others link to rank a little higher among similar text matches. " +
                 "Use read_note to open a match.")]
    public SearchResult Search(
        [Description("Words to search for.")] string query,
        [Description("Maximum matches to return, 1-50. Defaults to 10.")] int limit = 10)
    {
        query = query.Trim();
        if (query.Length == 0)
            throw new McpException("Query is empty.");

        var graph = LoadGraph();
        if (graph.Notes.Count == 0)
            return new SearchResult(query, 0, false, []);

        var hits = WithIndex(() => engine.Search(new SearchQuery(query), corpus.IndexDir.Path));
        var ranked = SearchRanker.Rank(hits, graph).Take(Math.Clamp(limit, 1, 50)).ToList();

        var matches = ranked.Select((r, i) => new SearchMatch(
            i + 1,
            LinkGraph.NormalizePath(r.Path),
            r.Hit.Title,
            Math.Round(r.Score, 4),
            Math.Round(r.TextScore, 4),
            Math.Round(r.LinkBoost, 4),
            FormatSnippet(r.Hit.Snippet),
            r.BacklinkCount)).ToList();

        return new SearchResult(query, matches.Count, ranked.Any(r => r.Hit.Fuzzy), matches);
    }

    [McpServerTool(Name = "related_notes", Title = "Related notes",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Finds notes whose wording is most similar to a note, whether or not they link to it. " +
                 "Useful for discovering connections the links don't show. Similarity is based on shared " +
                 "distinctive words, not meaning.")]
    public RelatedResult RelatedNotes(
        [Description("Path, filename, title, or alias of the note.")] string note,
        [Description("Maximum notes to return, 1-25. Defaults to 5.")] int limit = 5)
    {
        var graph = LoadGraph();
        var source = ResolveOrThrow(graph, note);

        var hits = WithIndex(() => engine.Related(source.Path, Math.Clamp(limit, 1, 25), corpus.IndexDir.Path));
        var related = hits.Select((hit, i) => new RelatedNote(
                i + 1,
                LinkGraph.NormalizePath(hit.Path),
                hit.Title,
                Math.Round(hit.Score, 4),
                CountBacklinkSources(graph, LinkGraph.NormalizePath(hit.Path))))
            .ToList();

        return new RelatedResult(Summarize(source), related.Count, related);
    }

    /// <summary>Turns an out-of-date index into a message the client can act on.</summary>
    private static T WithIndex<T>(Func<T> query)
    {
        try
        {
            return query();
        }
        catch (IndexOutOfDateException ex)
        {
            throw new McpException(ex.Message);
        }
    }

    [McpServerTool(Name = "read_note", Title = "Read a note",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Returns one note's metadata and its markdown (front matter removed). " +
                 "The note can be named by path (e.g. notes/event-sourcing.md), filename, title, or alias, " +
                 "the same way [[links]] name notes.")]
    public NoteContent ReadNote(
        [Description("Path, filename, title, or alias of the note.")] string note)
    {
        var graph = LoadGraph();
        var target = ResolveOrThrow(graph, note);
        var fullPath = GetFullPathInsideCorpus(target.Path);

        if (!fileSystem.FileExists(fullPath))
            throw new McpException($"{target.Path} is in the index but no longer exists on disk. Run `corpus index`.");

        var content = new CorpusDocumentContent(fileSystem.ReadAllText(fullPath), markdownParser);
        var meta = content.FrontMatter;
        var markdown = content.FrontMatter is null ? content.Value : content.MarkdownBody;
        var truncated = markdown.Length > MaxNoteCharacters;

        return new NoteContent(
            target.Path,
            target.Title,
            target.Id,
            meta?.Tags ?? [],
            target.Aliases,
            meta?.CreatedAt,
            graph.OutgoingLinks(target.Path).Count,
            CountBacklinkSources(graph, target.Path),
            truncated,
            truncated ? markdown[..MaxNoteCharacters] : markdown);
    }

    [McpServerTool(Name = "links", Title = "Outgoing links",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Lists the notes a note links to with [[wiki links]]. Links that match no note are " +
                 "reported as broken; links that match more than one note are reported as ambiguous " +
                 "with every candidate.")]
    public LinksResult Links(
        [Description("Path, filename, title, or alias of the note.")] string note)
    {
        var graph = LoadGraph();
        var source = ResolveOrThrow(graph, note);
        var outgoing = graph.OutgoingLinks(source.Path);

        var resolved = outgoing
            .Where(l => l.Status == LinkStatus.Resolved)
            .GroupBy(l => l.Target!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new LinkedNote(g.Key, TitleOf(graph, g.Key), g.Select(l => l.Raw).ToList()))
            .ToList();

        var unresolved = outgoing
            .Where(l => l.Status != LinkStatus.Resolved)
            .Select(l => new UnresolvedLink(l.Raw, l.Status.ToString().ToLowerInvariant(), l.Candidates))
            .ToList();

        return new LinksResult(Summarize(source), resolved, unresolved);
    }

    [McpServerTool(Name = "backlinks", Title = "Backlinks",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Lists the notes that link to a note, with the exact link text each one used. " +
                 "Notes with many backlinks tend to be central to the corpus.")]
    public BacklinksResult Backlinks(
        [Description("Path, filename, title, or alias of the note.")] string note)
    {
        var graph = LoadGraph();
        var target = ResolveOrThrow(graph, note);

        var sources = graph.Backlinks(target.Path)
            .GroupBy(l => l.Source, StringComparer.OrdinalIgnoreCase)
            .Select(g => new LinkedNote(g.Key, TitleOf(graph, g.Key), g.Select(l => l.Raw).ToList()))
            .ToList();

        return new BacklinksResult(Summarize(target), sources.Count, sources);
    }

    [McpServerTool(Name = "list_notes", Title = "List notes",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Lists notes in the corpus sorted by path, optionally limited to one folder. " +
                 "Use offset and limit to page through large corpora.")]
    public NoteList ListNotes(
        [Description("Only list notes under this folder, e.g. work/projects. Omit for all notes.")] string? folder = null,
        [Description("Number of notes to skip. Defaults to 0.")] int offset = 0,
        [Description("Maximum notes to return, 1-200. Defaults to 50.")] int limit = 50)
    {
        var graph = LoadGraph();
        IEnumerable<GraphNote> notes = graph.Notes;

        var prefix = LinkGraph.NormalizePath(folder ?? "").Trim('/');
        if (prefix.Length > 0)
            notes = notes.Where(n => n.Path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase));

        var filtered = notes.ToList();
        offset = Math.Max(0, offset);
        var page = filtered.Skip(offset).Take(Math.Clamp(limit, 1, 200)).Select(Summarize).ToList();

        return new NoteList(filtered.Count, offset, page);
    }

    internal const int InfoListLimit = 100;

    [McpServerTool(Name = "corpus_info", Title = "Corpus overview",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false,
        UseStructuredContent = true)]
    [Description("Overview of the corpus: its folder on disk, note and link counts, every broken or " +
                 "ambiguous link, notes with no links in or out (orphans), and which notes changed, were " +
                 "added, or were deleted since the last `corpus index`. Use it to check link health, to " +
                 "find where new notes belong, and to tell whether search results may be out of date.")]
    public CorpusInfo CorpusInfo()
    {
        LoadGraph(); // same "not indexed yet" error as the other tools
        var report = new CorpusHealth(fileSystem, engine, markdownParser).Inspect(corpus, readNotes: false);
        var problems = report.BrokenLinks.Concat(report.AmbiguousLinks)
            .OrderBy(l => l.Source, StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.Raw, StringComparer.Ordinal)
            .ToList();
        var index = report.Index;

        return new CorpusInfo(
            report.Root,
            report.Graph!.Notes.Count,
            report.ResolvedLinkCount,
            report.BrokenLinks.Count,
            report.AmbiguousLinks.Count,
            problems.Take(InfoListLimit)
                .Select(l => new LinkProblem(l.Source, l.Raw, l.Status.ToString().ToLowerInvariant(), l.Candidates))
                .ToList(),
            report.Orphans.Count,
            report.Orphans.Take(InfoListLimit).ToList(),
            new IndexStatus(
                index.IndexedAtUtc,
                index.UpToDate,
                index.Changed.Count,
                index.Changed.Take(InfoListLimit).ToList(),
                index.NotIndexed.Count,
                index.NotIndexed.Take(InfoListLimit).ToList(),
                index.MissingFromDisk.Count,
                index.MissingFromDisk.Take(InfoListLimit).ToList()),
            InfoListLimit);
    }

    private LinkGraph LoadGraph() =>
        new LinkGraphStore(fileSystem).Load(corpus.IndexDir.Path)
        ?? throw new McpException("This corpus has not been indexed yet. Run `corpus index` in the corpus folder.");

    private static GraphNote ResolveOrThrow(LinkGraph graph, string reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
            throw new McpException("Note is empty.");

        var resolution = graph.ResolveNote(reference);
        return resolution.Status switch
        {
            LinkStatus.Resolved => graph.FindNote(resolution.Path!)!,
            LinkStatus.Ambiguous => throw new McpException(
                $"\"{reference}\" matches more than one note: {string.Join(", ", resolution.Candidates)}. " +
                "Use one of these paths instead."),
            _ => throw new McpException($"No note found for \"{reference}\". Try search or list_notes.")
        };
    }

    /// <summary>
    /// Graph paths are already corpus-relative, but check anyway so a hand-edited
    /// graph.json can never make read_note open a file outside the corpus.
    /// </summary>
    private string GetFullPathInsideCorpus(string relativePath)
    {
        var root = Path.GetFullPath(corpus.Root);
        var fullPath = Path.GetFullPath(fileSystem.PathCombine(root, relativePath));
        var rootWithSeparator = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase) ||
            !fullPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException($"Refusing to read {relativePath}: it is not a note inside the corpus.");
        }

        return fullPath;
    }

    private static int CountBacklinkSources(LinkGraph graph, string path) =>
        graph.BacklinkCounts().GetValueOrDefault(LinkGraph.NormalizePath(path));

    private static string TitleOf(LinkGraph graph, string path) => graph.FindNote(path)?.Title ?? path;

    private static NoteSummary Summarize(GraphNote note) => new(note.Path, note.Title);

    internal static string FormatSnippet(string snippet)
    {
        if (string.IsNullOrWhiteSpace(snippet))
            return "";

        // The highlighter marks matched terms with <b>; markdown bold reads naturally to a model.
        var text = snippet.Replace("<b>", "**").Replace("</b>", "**");
        return WhitespaceRegex().Replace(text, " ").Trim();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}

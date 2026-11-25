using System.Text.RegularExpressions;
using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Core.Health;

/// <summary>How the last index compares with the notes on disk. Paths are corpus-relative with '/', sorted.</summary>
public sealed record IndexState(
    bool Exists,
    bool NeedsRebuild,
    DateTime? IndexedAtUtc,
    IReadOnlyList<string> Changed,
    IReadOnlyList<string> NotIndexed,
    IReadOnlyList<string> MissingFromDisk)
{
    public bool UpToDate =>
        Exists && !NeedsRebuild && Changed.Count == 0 && NotIndexed.Count == 0 && MissingFromDisk.Count == 0;
}

public sealed record TagCount(string Tag, int Count);

public sealed record LinkedNote(string Path, string Title, int BacklinkCount);

/// <summary>
/// Facts read from the note files themselves (current state), as opposed to the
/// link graph (state as of the last index).
/// </summary>
public sealed record NoteFacts(
    int WordCount,
    int FolderCount,
    IReadOnlyList<TagCount> Tags,
    IReadOnlyList<string> Untitled,
    IReadOnlyList<string> WithoutFrontMatter);

/// <summary>Everything `corpus doctor`, `corpus stats`, and the MCP corpus_info tool report on.</summary>
public sealed record HealthReport(
    string Root,
    IReadOnlyList<string> NotesOnDisk,
    IndexState Index,
    LinkGraph? Graph,
    IReadOnlyList<GraphLink> BrokenLinks,
    IReadOnlyList<GraphLink> AmbiguousLinks,
    IReadOnlyList<string> Orphans,
    IReadOnlyList<LinkedNote> MostLinked,
    NoteFacts? Notes)
{
    public int ResolvedLinkCount => (Graph?.Links.Count ?? 0) - BrokenLinks.Count - AmbiguousLinks.Count;
}

/// <summary>Inspects a corpus without changing anything.</summary>
public sealed partial class CorpusHealth(IFileSystem fileSystem, ICorpusEngine engine, IMarkdownParser markdownParser)
{
    public const int MostLinkedCount = 5;

    /// <param name="readNotes">
    /// Also read every note for word counts, tags, titles, and front matter. Index and
    /// link checks only need file names, times, and the link graph.
    /// </param>
    public HealthReport Inspect(CorpusPathFindResult corpus, bool readNotes)
    {
        var indexPath = corpus.IndexDir.Path;
        var store = new LinkGraphStore(fileSystem);
        var graph = store.Load(indexPath);

        var notesOnDisk = NoteFiles.Find(fileSystem, corpus.Root)
            .Select(LinkGraph.NormalizePath)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var index = GetIndexState(corpus, graph, notesOnDisk, store.GetPath(indexPath));

        var links = graph?.Links ?? [];
        var broken = links.Where(l => l.Status == LinkStatus.Broken).ToList();
        var ambiguous = links.Where(l => l.Status == LinkStatus.Ambiguous).ToList();

        return new HealthReport(
            Path.GetFullPath(corpus.Root),
            notesOnDisk,
            index,
            graph,
            broken,
            ambiguous,
            graph is null ? [] : Orphans(graph),
            graph is null ? [] : MostLinked(graph),
            readNotes ? ReadNoteFacts(corpus.Root, notesOnDisk) : null);
    }

    private IndexState GetIndexState(CorpusPathFindResult corpus, LinkGraph? graph, List<string> onDisk, string graphPath)
    {
        if (graph is null)
            return new IndexState(false, engine.NeedsRebuild(corpus.IndexDir.Path), null, [], onDisk, []);

        // The graph is written at the end of every pass, so its write time is when the index was last updated.
        var indexedAt = fileSystem.FileExists(graphPath) ? fileSystem.GetLastWriteTimeUtc(graphPath) : (DateTime?)null;

        var indexed = graph.Notes.Select(n => n.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var onDiskSet = onDisk.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var changed = indexedAt is null
            ? []
            : onDisk.Where(p => indexed.Contains(p) &&
                                fileSystem.GetLastWriteTimeUtc(fileSystem.PathCombine(corpus.Root, p)) > indexedAt)
                .ToList();

        return new IndexState(
            true,
            engine.NeedsRebuild(corpus.IndexDir.Path),
            indexedAt,
            changed,
            onDisk.Where(p => !indexed.Contains(p)).ToList(),
            graph.Notes.Select(n => n.Path).Where(p => !onDiskSet.Contains(p)).Order(StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>Notes with no resolved links in or out.</summary>
    private static List<string> Orphans(LinkGraph graph)
    {
        var linked = graph.Links
            .Where(l => l.Status == LinkStatus.Resolved)
            .SelectMany(l => new[] { l.Source, l.Target! })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return graph.Notes.Where(n => !linked.Contains(n.Path)).Select(n => n.Path).ToList();
    }

    private static List<LinkedNote> MostLinked(LinkGraph graph) =>
        graph.BacklinkCounts()
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(MostLinkedCount)
            .Select(kv => new LinkedNote(kv.Key, graph.FindNote(kv.Key)?.Title ?? kv.Key, kv.Value))
            .ToList();

    private NoteFacts ReadNoteFacts(string root, List<string> notes)
    {
        var words = 0;
        var tags = new Dictionary<string, int>(StringComparer.Ordinal);
        var untitled = new List<string>();
        var withoutFrontMatter = new List<string>();

        foreach (var path in notes)
        {
            var content = new CorpusDocumentContent(
                fileSystem.ReadAllText(fileSystem.PathCombine(root, path)), markdownParser);

            words += WordRegex().Count(content.MarkdownBody.Length > 0 ? content.ToSearchContent() : "")
                     + (content.HasTitle ? WordRegex().Count(content.GetTitle()) : 0);

            if (!content.HasTitle)
                untitled.Add(path);
            if (content.FrontMatter is null)
                withoutFrontMatter.Add(path);

            foreach (var tag in (content.FrontMatter?.Tags ?? [])
                     .Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct())
            {
                tags[tag] = tags.GetValueOrDefault(tag) + 1;
            }
        }

        var folders = notes
            .Select(p => p.Contains('/') ? p[..p.LastIndexOf('/')] : null)
            .Where(f => f is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        return new NoteFacts(
            words,
            folders,
            tags.OrderByDescending(t => t.Value).ThenBy(t => t.Key, StringComparer.Ordinal)
                .Select(t => new TagCount(t.Key, t.Value)).ToList(),
            untitled,
            withoutFrontMatter);
    }

    [GeneratedRegex(@"\w+(?:['’]\w+)*")]
    private static partial Regex WordRegex();
}

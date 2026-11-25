using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Core.Indexing;

/// <summary>What one indexing pass did. Paths are corpus-relative with '/', sorted.</summary>
public sealed record IndexResult(
    int NoteCount,
    IReadOnlyList<string> Indexed,
    IReadOnlyList<string> Removed,
    LinkGraph Graph)
{
    public bool ChangedAnything => Indexed.Count > 0 || Removed.Count > 0;
}

/// <summary>
/// One indexing pass over the corpus, shared by `corpus index` and `corpus watch` so
/// they always agree: index new and changed notes (unchanged ones are skipped by hash),
/// remove notes that are gone, and rebuild the link graph from every note.
/// </summary>
public sealed class CorpusIndexer(IFileSystem fileSystem, ICorpusEngine engine, IMarkdownParser markdownParser)
{
    /// <param name="force">Delete the index first and re-index every note.</param>
    /// <param name="writeFrontMatter">
    /// Add front matter to notes that have none, writing the file. `corpus watch` passes
    /// false so it never changes a file while you may be editing it.
    /// </param>
    public IndexResult Run(CorpusPathFindResult corpus, bool force, bool writeFrontMatter)
    {
        var indexPath = corpus.IndexDir.Path;
        if (force)
        {
            fileSystem.DeleteDirectory(indexPath, true);
            fileSystem.CreateDirectory(indexPath);
        }

        var notePaths = NoteFiles.Find(fileSystem, corpus.Root);
        var documents = new List<CorpusDocument>(notePaths.Count);
        var indexed = new List<string>();

        foreach (var relativePath in notePaths)
        {
            var fullPath = fileSystem.PathCombine(corpus.Root, relativePath);
            var markdown = fileSystem.ReadAllText(fullPath);

            var document = new CorpusDocument(relativePath, new CorpusDocumentContent(markdown, markdownParser));
            if (document.Content.FrontMatter is null && writeFrontMatter)
                document = AddFrontMatter(fullPath, relativePath, markdown);

            var hash = force ? string.Empty : fileSystem.GetSha256Hash(document.Content.Value);
            if (engine.Index(document, indexPath, hash))
                indexed.Add(LinkGraph.NormalizePath(relativePath));

            documents.Add(document);
        }

        // Every note on disk was passed above, including unchanged ones, so anything
        // else in the index was deleted or renamed since the last run.
        var removed = engine.RemoveMissing(notePaths, indexPath);

        // The graph is rebuilt from every note, not just changed ones:
        // a new note can fix links in notes that did not change.
        var graph = LinkGraphBuilder.Build(documents);
        new LinkGraphStore(fileSystem).Save(graph, indexPath);

        return new IndexResult(
            notePaths.Count,
            indexed.Order(StringComparer.Ordinal).ToList(),
            removed,
            graph);
    }

    // Writes front matter to the file on disk, but keeps the document keyed by
    // its corpus-relative path like every other indexed document.
    private CorpusDocument AddFrontMatter(string fullPath, string relativePath, string markdown)
    {
        var meta = new DocumentMeta
        {
            CreatedAt = fileSystem.GetCreationTime(fullPath)
        };
        var fullMarkdown = markdownParser.Serialize(meta, markdown);
        var document = new CorpusDocument(relativePath, new CorpusDocumentContent(fullMarkdown, markdownParser));

        fileSystem.WriteAllText(fullPath, document.Content.Value);
        return document;
    }
}

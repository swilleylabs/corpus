using Corpus.Core;
using Corpus.Core.IO;

namespace Corpus.Engine.Lucene.Tests;

/// <summary>
/// Exercises the real Lucene index on disk to guard incremental indexing:
/// unchanged files are skipped, changed files replace their entry, and no
/// file ever appears more than once in search results.
/// </summary>
public sealed class LuceneEngineIndexTests : IDisposable
{
    private readonly string _indexPath;
    private readonly FileSystem _fileSystem = new();
    private readonly MarkdownParser _markdownParser = new();
    private readonly LuceneEngine _sut;

    public LuceneEngineIndexTests()
    {
        _indexPath = Path.Combine(Path.GetTempPath(), "corpus-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_indexPath);
        _sut = new LuceneEngine(_fileSystem);
    }

    public void Dispose()
    {
        if (Directory.Exists(_indexPath))
            Directory.Delete(_indexPath, recursive: true);
    }

    [Fact]
    public void Index_WithHash_OnEmptyIndex_IndexesDocument()
    {
        var indexed = IndexIncremental("es.md", "# Event Sourcing\n\nStore events.");

        Assert.True(indexed);
        Assert.Single(Search("events"));
    }

    [Fact]
    public void Index_SameContentTwice_SkipsSecondRun()
    {
        const string markdown = "# Event Sourcing\n\nStore events.";
        IndexIncremental("es.md", markdown);

        var indexedAgain = IndexIncremental("es.md", markdown);

        Assert.False(indexedAgain);
        Assert.Single(Search("events"));
    }

    [Fact]
    public void Index_ChangedContent_ReplacesExistingEntry()
    {
        IndexIncremental("es.md", "# Event Sourcing\n\nStore events.");

        var indexedAgain = IndexIncremental("es.md", "# Event Sourcing\n\nStore events and snapshots.");

        Assert.True(indexedAgain);
        var hit = Assert.Single(Search("events"));
        Assert.Equal("es.md", hit.Path);
        Assert.Single(Search("snapshots"));
    }

    [Fact]
    public void Index_ForcedRepeatedly_DoesNotDuplicate()
    {
        const string markdown = "# Event Sourcing\n\nStore events.";

        Assert.True(IndexForced("es.md", markdown));
        Assert.True(IndexForced("es.md", markdown));

        Assert.Single(Search("events"));
    }

    [Fact]
    public void Index_UnchangedFile_SkippedAfterForcedIndex()
    {
        const string markdown = "# Event Sourcing\n\nStore events.";
        IndexForced("es.md", markdown);

        var indexedAgain = IndexIncremental("es.md", markdown);

        Assert.False(indexedAgain);
    }

    [Fact]
    public void Index_DifferentFiles_AreIndexedIndependently()
    {
        IndexIncremental("es.md", "# Event Sourcing\n\nStore events.");
        IndexIncremental("orleans.md", "# Orleans\n\nActors and event streams.");

        IndexIncremental("es.md", "# Event Sourcing\n\nStore events, revised.");

        var paths = Search("event OR events").Select(h => h.Path).OrderBy(p => p).ToList();
        Assert.Equal(["es.md", "orleans.md"], paths);
    }

    // Mirrors IndexCommand: incremental runs pass the content hash, --force passes "".
    private bool IndexIncremental(string path, string markdown)
    {
        var document = CreateDocument(path, markdown);
        return _sut.Index(document, _indexPath, _fileSystem.GetSha256Hash(document.Content.Value));
    }

    private bool IndexForced(string path, string markdown) =>
        _sut.Index(CreateDocument(path, markdown), _indexPath, string.Empty);

    private CorpusDocument CreateDocument(string path, string markdown) =>
        new(path, new CorpusDocumentContent(markdown, _markdownParser));

    private IReadOnlyList<SearchHit> Search(string query) =>
        _sut.Search(new SearchQuery(query), _indexPath);
}

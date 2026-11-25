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

    [Fact]
    public void RemoveMissing_RemovesDeletedNotes_KeepsExistingOnes()
    {
        IndexIncremental("orleans.md", "# Orleans\n\nVirtual actors.");
        IndexIncremental("kafka.md", "# Kafka\n\nA log of actors.");

        var removed = _sut.RemoveMissing(["kafka.md"], _indexPath);

        Assert.Equal(["orleans.md"], removed);
        Assert.Equal(["kafka.md"], Search("actors").Select(h => h.Path));
    }

    [Fact]
    public void RemoveMissing_AfterRename_LeavesOnlyTheNewPath()
    {
        IndexIncremental("work/old-plan.md", "# Plan\n\nActors everywhere.");
        IndexIncremental("work/plan.md", "# Plan\n\nActors everywhere.");

        Assert.Equal(["work/old-plan.md"], _sut.RemoveMissing(["work/plan.md"], _indexPath));
        Assert.Equal(["work/plan.md"], Search("actors").Select(h => h.Path));
    }

    [Fact]
    public void RemoveMissing_TreatsBackslashesAsSlashes()
    {
        IndexIncremental(@"work\plan.md", "# Plan\n\nActors.");

        Assert.Empty(_sut.RemoveMissing([@"work\plan.md"], _indexPath));
        Assert.Empty(_sut.RemoveMissing(["work/plan.md"], _indexPath));
        Assert.Single(Search("actors"));
    }

    [Fact]
    public void RemoveMissing_CaseOnlyRename_RemovesTheOldCasing()
    {
        IndexIncremental("Plan.md", "# Plan\n\nActors.");
        IndexIncremental("plan.md", "# Plan\n\nActors.");

        Assert.Equal(["Plan.md"], _sut.RemoveMissing(["plan.md"], _indexPath));
        Assert.Equal(["plan.md"], Search("actors").Select(h => h.Path));
    }

    [Fact]
    public void RemoveMissing_CleansUpAbsolutePathLeftovers()
    {
        // Notes made by `corpus new` before its path fix were indexed under absolute paths.
        var absolute = Path.Combine(Path.GetTempPath(), "notes", "Event Sourcing.md");
        IndexIncremental(absolute, "# Event Sourcing\n\nEvents.");
        IndexIncremental("Event Sourcing.md", "# Event Sourcing\n\nEvents.");
        Assert.Equal(2, Search("events").Count);

        Assert.Equal([SearchItem.NormalizePath(absolute)], _sut.RemoveMissing(["Event Sourcing.md"], _indexPath));
        Assert.Equal(["Event Sourcing.md"], Search("events").Select(h => h.Path));
    }

    [Fact]
    public void RemoveMissing_IsIdempotent_AndCanEmptyTheIndex()
    {
        IndexIncremental("a.md", "# A\n\nActors.");
        IndexIncremental("b.md", "# B\n\nActors.");

        Assert.Equal(["b.md"], _sut.RemoveMissing(["a.md"], _indexPath));
        Assert.Empty(_sut.RemoveMissing(["a.md"], _indexPath));
        Assert.Equal(["a.md"], _sut.RemoveMissing([], _indexPath));
        Assert.Empty(Search("actors"));
    }

    [Fact]
    public void RemoveMissing_RemovedNote_CanBeIndexedAgain()
    {
        const string markdown = "# A\n\nActors.";
        IndexIncremental("a.md", markdown);
        _sut.RemoveMissing([], _indexPath);

        // A restored file has the same hash as before; it must not be skipped as "unchanged".
        Assert.True(IndexIncremental("a.md", markdown));
        Assert.Single(Search("actors"));
    }

    [Fact]
    public void RemoveMissing_NoIndex_RemovesNothing()
    {
        Assert.Empty(_sut.RemoveMissing(["a.md"], _indexPath));
        Assert.Empty(_sut.RemoveMissing(["a.md"], Path.Combine(_indexPath, "does-not-exist")));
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

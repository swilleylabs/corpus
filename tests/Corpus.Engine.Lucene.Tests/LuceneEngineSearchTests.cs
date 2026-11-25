using Corpus.Core;
using Corpus.Core.IO;

namespace Corpus.Engine.Lucene.Tests;

/// <summary>Search quality, typo fallback, related notes, and index format checks against a real index.</summary>
public sealed class LuceneEngineSearchTests : IDisposable
{
    private readonly string _indexPath;
    private readonly FileSystem _fileSystem = new();
    private readonly MarkdownParser _markdownParser = new();
    private readonly LuceneEngine _sut;

    public LuceneEngineSearchTests()
    {
        _indexPath = Path.Combine(Path.GetTempPath(), "corpus-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_indexPath);
        _sut = new LuceneEngine(_fileSystem);

        Index("notes/event-sourcing.md",
            "---\ntags: [architecture, Event Sourcing]\n---\n# Event Sourcing\n\n" +
            "Store every change as an event and rebuild state by replaying.\n\n" +
            "## Snapshots\n\nSnapshotting avoids replaying the whole stream.\n");
        Index("notes/orleans.md",
            "# Orleans\n\nVirtual actors for distributed systems. Grains persist state.\n\n" +
            "## Streams\n\nOrleans streams deliver events to grains in order.\n");
        Index("notes/cqrs.md",
            "# CQRS\n\nSeparate the write model from read models. Often paired with event sourcing and projections.\n");
        Index("notes/kafka.md", "# Kafka\n\nA distributed log. Consumers replay events from an offset.\n");
        Index("notes/groceries.md", "# Groceries\n\nMilk, eggs, bread.\n");
    }

    public void Dispose()
    {
        if (Directory.Exists(_indexPath))
            Directory.Delete(_indexPath, recursive: true);
    }

    [Theory]
    [InlineData("events", "notes/cqrs.md")]           // CQRS only says "event"
    [InlineData("events", "notes/event-sourcing.md")]
    [InlineData("replaying", "notes/kafka.md")]       // Kafka only says "replay"
    [InlineData("snapshot", "notes/event-sourcing.md")] // heading says "Snapshots"
    public void Search_MatchesOtherFormsOfAWord(string query, string expectedPath)
    {
        Assert.Contains(expectedPath, Paths(query));
    }

    [Fact]
    public void Search_ExactWordsRankAboveStemOnlyMatches()
    {
        Index("a.md", "# A\n\nWe were replaying the log.");
        Index("b.md", "# B\n\nWe replay the log.");

        var hits = _sut.Search(new SearchQuery("replaying"), _indexPath)
            .Where(h => h.Path is "a.md" or "b.md")
            .ToList();

        Assert.Equal(["a.md", "b.md"], hits.OrderByDescending(h => h.Score).Select(h => h.Path));
    }

    [Fact]
    public void Search_HeadingsAreIndexed_ButNotHeadingsInCodeBlocks()
    {
        Index("code.md", "# Code\n\n```md\n## Zeppelin\n```\n");
        Index("real.md", "# Real\n\n## Zeppelin\n\nText.\n");

        var hits = _sut.Search(new SearchQuery("zeppelin"), _indexPath);

        // The code block's text is still in the body, but only the real heading gets the heading boost.
        Assert.Equal("real.md", hits.OrderByDescending(h => h.Score).First().Path);
    }

    [Fact]
    public void Search_MultiWordTagsMatchIgnoringCase()
    {
        Index("tagged.md", "---\ntags: [Domain Driven Design]\n---\n# Tagged\n\nNothing else here.");

        Assert.Contains("tagged.md", Paths("domain design"));
    }

    [Fact]
    public void Search_HighlightsStemmedMatchesInSnippet()
    {
        var hit = _sut.Search(new SearchQuery("events"), _indexPath).Single(h => h.Path == "notes/cqrs.md");

        Assert.Contains("<b>event</b>", hit.Snippet);
        Assert.False(hit.Fuzzy);
    }

    [Fact]
    public void Search_Typo_FallsBackToCloseMatchesAndSaysSo()
    {
        var hits = _sut.Search(new SearchQuery("orleens"), _indexPath);

        var hit = Assert.Single(hits);
        Assert.Equal("notes/orleans.md", hit.Path);
        Assert.True(hit.Fuzzy);
        Assert.Contains("<b>Orleans</b>", hit.Snippet);
    }

    [Fact]
    public void Search_NoFuzzyFallback_WhenAnythingMatchesExactly()
    {
        // "grains" matches Orleans exactly; "grans" would also fuzzy-match it, but must not add noise.
        var hits = _sut.Search(new SearchQuery("grains grans"), _indexPath);

        Assert.All(hits, h => Assert.False(h.Fuzzy));
    }

    [Fact]
    public void Search_ShortWordsAreNotFuzzy()
    {
        Assert.Empty(_sut.Search(new SearchQuery("lig"), _indexPath)); // not "log"
    }

    [Fact]
    public void Search_PathsUseForwardSlashes()
    {
        Index(@"win\style.md", "# Windows Style\n\nBackslash path.");

        Assert.Contains("win/style.md", Paths("backslash"));
    }

    [Fact]
    public void Related_FindsSimilarNotes_ExcludingItself()
    {
        var related = _sut.Related("notes/event-sourcing.md", 5, _indexPath).Select(h => h.Path).ToList();

        Assert.DoesNotContain("notes/event-sourcing.md", related);
        Assert.DoesNotContain("notes/groceries.md", related);
        Assert.Contains("notes/kafka.md", related);
    }

    [Fact]
    public void Related_HonorsLimitAndIsDeterministic()
    {
        var first = _sut.Related("notes/kafka.md", 2, _indexPath).Select(h => h.Path).ToList();
        var second = _sut.Related("notes/kafka.md", 2, _indexPath).Select(h => h.Path).ToList();

        Assert.Equal(2, first.Count);
        Assert.Equal(first, second);
    }

    [Fact]
    public void Related_UnknownNote_ReturnsNothing()
    {
        Assert.Empty(_sut.Related("nope.md", 5, _indexPath));
        Assert.Empty(_sut.Related("notes/groceries.md", 5, _indexPath));
    }

    [Fact]
    public void NeedsRebuild_FalseForNewAndCurrentIndexes()
    {
        var empty = Path.Combine(_indexPath, "empty");
        Directory.CreateDirectory(empty);

        Assert.False(_sut.NeedsRebuild(empty));
        Assert.False(_sut.NeedsRebuild(_indexPath));
        Assert.Empty(_sut.Search(new SearchQuery("anything"), empty));
    }

    [Theory]
    [InlineData(null)]            // index written before format markers existed
    [InlineData("corpus-lucene-1")]
    public void OldFormat_NeedsRebuild_AndSearchRefusesIt(string? marker)
    {
        var markerPath = Path.Combine(_indexPath, LuceneEngine.FormatFileName);
        if (marker is null)
            File.Delete(markerPath);
        else
            File.WriteAllText(markerPath, marker);

        Assert.True(_sut.NeedsRebuild(_indexPath));
        Assert.Throws<IndexOutOfDateException>(() => _sut.Search(new SearchQuery("events"), _indexPath));
        Assert.Throws<IndexOutOfDateException>(() => _sut.Related("notes/kafka.md", 5, _indexPath));
    }

    private List<string> Paths(string query) =>
        _sut.Search(new SearchQuery(query), _indexPath).Select(h => h.Path).ToList();

    private void Index(string path, string markdown)
    {
        var document = new CorpusDocument(path, new CorpusDocumentContent(markdown, _markdownParser));
        _sut.Index(document, _indexPath, string.Empty);
    }
}

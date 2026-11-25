using Corpus.Core.Search;
using ModelContextProtocol;

namespace Corpus.Mcp.Tests;

public sealed class CorpusToolsTests : IDisposable
{
    private readonly TestCorpus _corpus = TestCorpus.Sample();

    public void Dispose() => _corpus.Dispose();

    [Fact]
    public void Search_ReturnsRankedMatchesWithSnippetsAndBacklinkCounts()
    {
        var result = _corpus.Tools().Search("events");

        // Stemming also matches "[[event-sourcing...]]" in orleans.md, but the note
        // about event sourcing ranks first.
        var match = result.Matches[0];
        Assert.Equal(1, match.Rank);
        Assert.Equal("Event Sourcing.md", match.Path);
        Assert.Equal("Event Sourcing", match.Title);
        Assert.Contains("**events**", match.Snippet);
        Assert.Equal(2, match.BacklinkCount);
    }

    [Fact]
    public void Search_ScoreIsTextScoreTimesLinkBoost()
    {
        var match = _corpus.Tools().Search("events").Matches[0];

        Assert.Equal("Event Sourcing.md", match.Path);
        Assert.Equal(2, match.BacklinkCount);
        Assert.Equal(Math.Round(SearchRanker.LinkBoost(2), 4), match.LinkBoost);
        Assert.Equal(match.TextScore * match.LinkBoost, match.Score, precision: 3);
    }

    [Fact]
    public void Search_CentralNoteOutranksSimilarPassingMention()
    {
        using var corpus = new TestCorpus()
            .Write("read-models.md", "# Read Models\n\nProjections turn the event stream into read models that queries use.\n")
            .Write("meeting.md", "# Meeting 2024-03-12\n\nDiscussed projections for the budget and lunch plans.\n")
            .Write("cqrs.md", "# CQRS\n\nQueries hit [[read-models]].\n")
            .Write("orleans.md", "# Orleans\n\nGrains feed [[read-models]].\n")
            .Write("kafka.md", "# Kafka\n\nConsumers update [[read-models]].\n")
            .Write("reporting.md", "# Reporting\n\nDashboards read from [[read-models]].\n")
            .Write("event-sourcing.md", "# Event Sourcing\n\n[[read-models]] are derived.\n")
            .Index();

        var matches = corpus.Tools().Search("projections").Matches;

        Assert.Equal(["read-models.md", "meeting.md"], matches.Select(m => m.Path));
        // Text alone ranks the meeting note first; five linking notes move the hub ahead.
        Assert.True(matches[1].TextScore > matches[0].TextScore);
        Assert.Equal(5, matches[0].BacklinkCount);
    }

    [Fact]
    public void Search_HonorsLimit()
    {
        var result = _corpus.Tools().Search("index OR cqrs OR orleans", limit: 2);

        Assert.Equal(2, result.Count);
        Assert.Equal([1, 2], result.Matches.Select(m => m.Rank));
    }

    [Fact]
    public void Search_MatchesWordForms_AndIsNotFuzzy()
    {
        var result = _corpus.Tools().Search("event");

        Assert.False(result.Fuzzy);
        Assert.Contains(result.Matches, m => m.Path == "Event Sourcing.md");
    }

    [Fact]
    public void Search_Typo_ReturnsCloseMatchesFlaggedFuzzy()
    {
        var result = _corpus.Tools().Search("orleens");

        Assert.True(result.Fuzzy);
        Assert.Equal("orleans.md", Assert.Single(result.Matches).Path);
    }

    [Fact]
    public void Search_OldIndexFormat_TellsTheUserToReindex()
    {
        File.WriteAllText(Path.Combine(_corpus.Corpus.IndexDir.Path, "format.txt"), "corpus-lucene-1");

        var ex = Assert.Throws<McpException>(() => _corpus.Tools().Search("events"));
        Assert.Contains("corpus index", ex.Message);
        Assert.Throws<McpException>(() => _corpus.Tools().RelatedNotes("orleans"));
    }

    [Fact]
    public void RelatedNotes_ReturnsSimilarNotesWithBacklinkCounts()
    {
        var result = _corpus.Tools().RelatedNotes("Actors", limit: 3);

        Assert.Equal("orleans.md", result.Note.Path);
        Assert.DoesNotContain(result.Related, r => r.Path == "orleans.md");
        Assert.InRange(result.Count, 1, 3);
        Assert.Equal(Enumerable.Range(1, result.Count), result.Related.Select(r => r.Rank));
        var eventSourcing = Assert.Single(result.Related, r => r.Path == "Event Sourcing.md");
        Assert.Equal(2, eventSourcing.BacklinkCount);
    }

    [Fact]
    public void RelatedNotes_UnknownNote_IsAnError()
    {
        Assert.Throws<McpException>(() => _corpus.Tools().RelatedNotes("nope"));
    }

    [Fact]
    public void Search_EmptyQuery_IsAnError()
    {
        var ex = Assert.Throws<McpException>(() => _corpus.Tools().Search("  "));
        Assert.Equal("Query is empty.", ex.Message);
    }

    [Fact]
    public void Tools_BeforeIndexing_TellTheUserToIndex()
    {
        using var unindexed = new TestCorpus().Write("a.md", "# A");

        var ex = Assert.Throws<McpException>(() => unindexed.Tools().Search("a"));
        Assert.Contains("corpus index", ex.Message);
    }

    [Fact]
    public void ReadNote_ByAlias_ReturnsMetadataAndBodyWithoutFrontMatter()
    {
        var note = _corpus.Tools().ReadNote("actors");

        Assert.Equal("orleans.md", note.Path);
        Assert.Equal("Orleans", note.Title);
        Assert.Equal(["dotnet", "actors"], note.Tags);
        Assert.Equal(["Actors"], note.Aliases);
        Assert.StartsWith("# Orleans", note.Markdown);
        Assert.DoesNotContain("aliases:", note.Markdown);
        Assert.Equal(2, note.OutgoingLinkCount);
        Assert.Equal(1, note.BacklinkCount);
        Assert.False(note.Truncated);
    }

    [Fact]
    public void ReadNote_ByPathWithBackslashes()
    {
        Assert.Equal("work/cqrs.md", _corpus.Tools().ReadNote(@"work\cqrs.md").Path);
    }

    [Fact]
    public void ReadNote_Ambiguous_ListsCandidates()
    {
        var ex = Assert.Throws<McpException>(() => _corpus.Tools().ReadNote("index"));

        Assert.Contains("home/index.md", ex.Message);
        Assert.Contains("work/index.md", ex.Message);
    }

    [Fact]
    public void ReadNote_CannotReachFilesOutsideTheCorpus()
    {
        File.WriteAllText(Path.Combine(_corpus.Root, "..", "secret.md"), "# Secret");

        Assert.Throws<McpException>(() => _corpus.Tools().ReadNote("../secret.md"));
        Assert.Throws<McpException>(() => _corpus.Tools().ReadNote("/etc/passwd"));
    }

    [Fact]
    public void ReadNote_RefusesTamperedGraphPaths()
    {
        File.WriteAllText(Path.Combine(_corpus.Root, "..", "secret.md"), "# Secret");
        File.WriteAllText(_corpus.GraphPath,
            "{\"version\":1,\"notes\":[{\"path\":\"../secret.md\",\"title\":\"Secret\",\"id\":null,\"aliases\":[]}],\"links\":[]}");

        var ex = Assert.Throws<McpException>(() => _corpus.Tools().ReadNote("../secret.md"));
        Assert.Contains("not a note inside the corpus", ex.Message);
    }

    [Fact]
    public void ReadNote_DeletedSinceIndexing_SaysToReindex()
    {
        File.Delete(Path.Combine(_corpus.Root, "orleans.md"));

        var ex = Assert.Throws<McpException>(() => _corpus.Tools().ReadNote("orleans"));
        Assert.Contains("corpus index", ex.Message);
    }

    [Fact]
    public void ReadNote_TruncatesVeryLargeNotes()
    {
        _corpus.Write("big.md", "# Big\n\n" + new string('x', CorpusTools.MaxNoteCharacters + 10)).Index();

        var note = _corpus.Tools().ReadNote("big");

        Assert.True(note.Truncated);
        Assert.Equal(CorpusTools.MaxNoteCharacters, note.Markdown.Length);
    }

    [Fact]
    public void Links_ReportsResolvedBrokenAndAmbiguous()
    {
        var result = _corpus.Tools().Links("cqrs");

        Assert.Equal("work/cqrs.md", result.Note.Path);
        Assert.Equal(["Event Sourcing.md", "orleans.md"], result.Resolved.Select(n => n.Path));
        var ambiguous = Assert.Single(result.Unresolved);
        Assert.Equal("[[index]]", ambiguous.Link);
        Assert.Equal("ambiguous", ambiguous.Status);
        Assert.Equal(["home/index.md", "work/index.md"], ambiguous.Candidates);

        var broken = Assert.Single(_corpus.Tools().Links("orleans").Unresolved);
        Assert.Equal("broken", broken.Status);
    }

    [Fact]
    public void Backlinks_OneEntryPerSource_WithLinkText()
    {
        var result = _corpus.Tools().Backlinks("event-sourcing");

        Assert.Equal(2, result.Count);
        Assert.Equal(["orleans.md", "work/cqrs.md"], result.Sources.Select(s => s.Path));
        Assert.Equal(["[[event-sourcing#replay]]"], result.Sources[0].Links);
        Assert.Equal(["[[Event Sourcing|ES]]"], result.Sources[1].Links);
    }

    [Fact]
    public void ListNotes_FiltersByFolderAndPages()
    {
        var tools = _corpus.Tools();

        var all = tools.ListNotes();
        Assert.Equal(5, all.Total);
        Assert.Equal("Event Sourcing.md", all.Notes[0].Path);

        var work = tools.ListNotes(folder: "work/");
        Assert.Equal(["work/cqrs.md", "work/index.md"], work.Notes.Select(n => n.Path));

        var page = tools.ListNotes(offset: 3, limit: 1);
        Assert.Equal(5, page.Total);
        Assert.Equal(3, page.Offset);
        Assert.Single(page.Notes);
    }

    [Fact]
    public void CorpusInfo_ReportsCountsProblemsAndOrphans()
    {
        var info = _corpus.Tools().CorpusInfo();

        Assert.Equal(Path.GetFullPath(_corpus.Root), info.Root);
        Assert.Equal(5, info.NoteCount);
        Assert.Equal(4, info.ResolvedLinks);
        Assert.Equal(1, info.BrokenLinks);
        Assert.Equal(1, info.AmbiguousLinks);
        Assert.Equal(
            [("orleans.md", "[[missing]]", "broken"), ("work/cqrs.md", "[[index]]", "ambiguous")],
            info.LinkProblems.Select(p => (p.Source, p.Link, p.Status)).Order());
        // The two index notes are only reachable through an ambiguous link, so nothing links to them.
        Assert.Equal(["home/index.md", "work/index.md"], info.Orphans);
        Assert.Equal(2, info.OrphanCount);
    }

    [Fact]
    public void CorpusInfo_FreshIndex_IsUpToDate()
    {
        var index = _corpus.Tools().CorpusInfo().Index;

        Assert.True(index.UpToDate);
        Assert.NotNull(index.IndexedAtUtc);
        Assert.Equal(0, index.ChangedCount + index.NotIndexedCount + index.MissingFromDiskCount);
    }

    [Fact]
    public void CorpusInfo_ReportsChangedNewAndDeletedNotesSinceIndex()
    {
        var graphTime = File.GetLastWriteTimeUtc(_corpus.GraphPath);
        _corpus.Write("work/cqrs.md", "# CQRS\n\nEdited after indexing.");
        File.SetLastWriteTimeUtc(Path.Combine(_corpus.Root, "work", "cqrs.md"), graphTime.AddMinutes(1));
        _corpus.Write("new-note.md", "# New");
        File.Delete(Path.Combine(_corpus.Root, "home", "index.md"));

        var index = _corpus.Tools().CorpusInfo().Index;

        Assert.False(index.UpToDate);
        Assert.Equal(["work/cqrs.md"], index.Changed);
        Assert.Equal(["new-note.md"], index.NotIndexed);
        Assert.Equal(["home/index.md"], index.MissingFromDisk);
    }

    [Fact]
    public void CorpusInfo_CapsListsButNotCounts()
    {
        for (var i = 0; i < CorpusTools.InfoListLimit + 5; i++)
            _corpus.Write($"bulk/note-{i:D3}.md", $"# Bulk {i}\n\n[[nowhere-{i}]]");
        _corpus.Index();

        var info = _corpus.Tools().CorpusInfo();

        Assert.Equal(CorpusTools.InfoListLimit + 6, info.BrokenLinks);
        Assert.Equal(CorpusTools.InfoListLimit, info.LinkProblems.Count);
        Assert.Equal(CorpusTools.InfoListLimit, info.ListLimit);
    }

    [Fact]
    public void Tools_PickUpReindexWithoutRestart()
    {
        var tools = _corpus.Tools();
        Assert.Single(tools.Links("orleans").Unresolved);

        _corpus.Write("missing.md", "# Missing").Index();

        Assert.Empty(tools.Links("orleans").Unresolved);
    }

    [Theory]
    [InlineData("a <b>term</b>\n\n  more", "a **term** more")]
    [InlineData("", "")]
    public void FormatSnippet(string input, string expected)
    {
        Assert.Equal(expected, CorpusTools.FormatSnippet(input));
    }
}

using Corpus.Core.Links;
using Corpus.Core.Search;

namespace Corpus.Core.Tests;

public class SearchRankerTests
{
    private static readonly MarkdownParser Parser = new();

    private static CorpusDocument Doc(string path, string markdown) =>
        new(path, new CorpusDocumentContent(markdown, Parser));

    private static SearchHit Hit(string path, float score, bool fuzzy = false) =>
        new(path, path, "", score, fuzzy);

    /// <summary>read-models.md is linked from five notes; meeting.md from none.</summary>
    private static LinkGraph HubGraph() => LinkGraphBuilder.Build(
    [
        Doc("read-models.md", "# Read Models"),
        Doc("meeting.md", "# Meeting"),
        Doc("cqrs.md", "# CQRS\n\n[[read-models]]"),
        Doc("orleans.md", "# Orleans\n\n[[read-models]]"),
        Doc("kafka.md", "# Kafka\n\n[[read-models]]"),
        Doc("reporting.md", "# Reporting\n\n[[read-models]]"),
        Doc("event-sourcing.md", "# Event Sourcing\n\n[[read-models]]")
    ]);

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(1, 1.2079)]
    [InlineData(5, 1.5375)]
    [InlineData(10, 1.7194)]
    [InlineData(30, 2.0302)]
    [InlineData(100, 2.3845)]
    public void LinkBoost_GrowsLogarithmically(int backlinks, double expected)
    {
        Assert.Equal(expected, SearchRanker.LinkBoost(backlinks), precision: 4);
    }

    [Fact]
    public void Rank_CentralNoteOvertakesSimilarPassingMention()
    {
        // Same single mention of the query word; the gap comes from note length alone.
        var ranked = SearchRanker.Rank([Hit("meeting.md", 0.13f), Hit("read-models.md", 0.09f)], HubGraph());

        Assert.Equal(["read-models.md", "meeting.md"], ranked.Select(r => r.Path));
        Assert.Equal(5, ranked[0].BacklinkCount);
        Assert.Equal(0.09 * SearchRanker.LinkBoost(5), ranked[0].Score, precision: 6);
    }

    [Fact]
    public void Rank_StrongTextMatchStaysAheadOfHeavilyLinkedNote()
    {
        // A title match typically scores many times a body-only mention.
        var docs = new List<CorpusDocument> { Doc("hub.md", "# Hub"), Doc("title-match.md", "# Title Match") };
        for (var i = 0; i < 100; i++)
            docs.Add(Doc($"n{i}.md", $"# N{i}\n\n[[hub]]"));

        var ranked = SearchRanker.Rank([Hit("hub.md", 0.08f), Hit("title-match.md", 1.89f)], LinkGraphBuilder.Build(docs));

        Assert.Equal("title-match.md", ranked[0].Path);
        Assert.Equal(100, ranked[1].BacklinkCount);
    }

    [Fact]
    public void Rank_CountsLinkingNotes_NotLinks()
    {
        var graph = LinkGraphBuilder.Build(
        [
            Doc("target.md", "# Target"),
            Doc("a.md", "# A\n\n[[target]] [[target#x]] [[Target|again]]"),
            Doc("b.md", "# B\n\n[[target]]"),
            Doc("c.md", "# C\n\n[[missing]] [[target-typo]]")
        ]);

        var ranked = Assert.Single(SearchRanker.Rank([Hit("target.md", 1f)], graph));

        Assert.Equal(2, ranked.BacklinkCount);
    }

    [Fact]
    public void Rank_IgnoresBrokenAndAmbiguousLinks()
    {
        var graph = LinkGraphBuilder.Build(
        [
            Doc("work/index.md", "# Work"),
            Doc("home/index.md", "# Home"),
            Doc("a.md", "# A\n\n[[index]]")
        ]);

        Assert.All(SearchRanker.Rank([Hit("work/index.md", 1f), Hit("home/index.md", 1f)], graph),
            r => Assert.Equal(0, r.BacklinkCount));
    }

    [Fact]
    public void Rank_WithoutGraph_IsTextOnly()
    {
        var ranked = SearchRanker.Rank([Hit("meeting.md", 0.13f), Hit("read-models.md", 0.09f)], graph: null);

        Assert.Equal(["meeting.md", "read-models.md"], ranked.Select(r => r.Path));
        Assert.All(ranked, r => Assert.Equal(1.0, r.LinkBoost));
    }

    [Fact]
    public void Rank_KeepsEveryHit_AndBreaksTiesByPath()
    {
        var hits = new[] { Hit("b.md", 0.5f), Hit("A.md", 0.5f), Hit("c.md", 0.1f, fuzzy: true) };

        var ranked = SearchRanker.Rank(hits, LinkGraphBuilder.Build([]));

        Assert.Equal(["A.md", "b.md", "c.md"], ranked.Select(r => r.Path));
        Assert.True(ranked[2].Hit.Fuzzy);
    }

    [Fact]
    public void Rank_MatchesBackslashPathsToGraph()
    {
        var ranked = Assert.Single(SearchRanker.Rank([Hit(@"read-models.md", 1f)], HubGraph()));
        Assert.Equal(5, ranked.BacklinkCount);

        var graph = LinkGraphBuilder.Build([Doc("notes/t.md", "# T"), Doc("a.md", "# A\n\n[[notes/t]]")]);
        Assert.Equal(1, Assert.Single(SearchRanker.Rank([Hit(@"notes\t.md", 1f)], graph)).BacklinkCount);
    }

    [Fact]
    public void Explain_ShowsTheCalculation()
    {
        var ranked = SearchRanker.Rank([Hit("read-models.md", 0.09f)], HubGraph())[0];

        Assert.Equal("text 0.09 × links 1.54 (5 backlinks) = 0.14", ranked.Explain());
        Assert.Equal("text 1.00 × links 1.00 (0 backlinks) = 1.00",
            SearchRanker.Rank([Hit("x.md", 1f)], null)[0].Explain());
    }
}

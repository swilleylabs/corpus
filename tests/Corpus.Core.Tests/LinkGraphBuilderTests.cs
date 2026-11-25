using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Core.Tests;

public class LinkGraphBuilderTests
{
    private static readonly MarkdownParser Parser = new();

    private static CorpusDocument Doc(string path, string markdown) =>
        new(path, new CorpusDocumentContent(markdown, Parser));

    [Fact]
    public void Build_ResolvesLinksAndBacklinks()
    {
        var graph = LinkGraphBuilder.Build(
        [
            Doc("es.md", "# Event Sourcing\n\nSee [[orleans#streams]]."),
            Doc("orleans.md", "# Orleans\n\nBuilt on [[event-sourcing]]."),
            Doc("cqrs.md", "# CQRS\n\nPairs with [[Event Sourcing]].")
        ]);

        Assert.Equal(["cqrs.md", "orleans.md"], graph.Backlinks("es.md").Select(l => l.Source));
        var outgoing = Assert.Single(graph.OutgoingLinks("es.md"));
        Assert.Equal(LinkStatus.Resolved, outgoing.Status);
        Assert.Equal("orleans.md", outgoing.Target);
        Assert.Equal("streams", outgoing.Anchor);
    }

    [Fact]
    public void Build_RecordsBrokenAndAmbiguousLinks()
    {
        var graph = LinkGraphBuilder.Build(
        [
            Doc("a.md", "# A\n\n[[missing]] and [[index]]"),
            Doc("work/index.md", "# Work"),
            Doc("home/index.md", "# Home")
        ]);

        var links = graph.OutgoingLinks("a.md");
        var ambiguous = Assert.Single(links, l => l.Status == LinkStatus.Ambiguous);
        Assert.Equal(["home/index.md", "work/index.md"], ambiguous.Candidates);
        var broken = Assert.Single(links, l => l.Status == LinkStatus.Broken);
        Assert.Equal("[[missing]]", broken.Raw);
        Assert.Null(broken.Target);
    }

    [Fact]
    public void Build_SkipsSelfLinks()
    {
        var graph = LinkGraphBuilder.Build([Doc("a.md", "# A\n\nSee [[a]] above.")]);

        Assert.Empty(graph.Links);
    }

    [Fact]
    public void Build_NewNoteFixesBrokenLinkInUnchangedNote()
    {
        var unchanged = Doc("a.md", "# A\n\n[[b]]");

        var before = LinkGraphBuilder.Build([unchanged]);
        var after = LinkGraphBuilder.Build([unchanged, Doc("b.md", "# B")]);

        Assert.Equal(LinkStatus.Broken, Assert.Single(before.Links).Status);
        Assert.Equal("a.md", Assert.Single(after.Backlinks("b.md")).Source);
    }

    [Fact]
    public void Build_UsesAliasesFromFrontMatter()
    {
        var graph = LinkGraphBuilder.Build(
        [
            Doc("es.md", "---\naliases:\n  - ES\n---\n# Event Sourcing"),
            Doc("a.md", "# A\n\n[[es]] and [[ES]]")
        ]);

        Assert.Equal(["ES"], graph.FindNote("es.md")!.Aliases);
        Assert.All(graph.OutgoingLinks("a.md"), l => Assert.Equal("es.md", l.Target));
    }

    [Fact]
    public void Build_NormalizesPathsAndIsDeterministic()
    {
        CorpusDocument[] docs =
        [
            Doc(@"notes\b.md", "# B\n\n[[a]] [[zzz]] [[c]]"),
            Doc("c.md", "# C\n\n[[a]]"),
            Doc("a.md", "# A\n\n[[c]]")
        ];

        var graph = LinkGraphBuilder.Build(docs);
        var reversed = LinkGraphBuilder.Build(docs.Reverse());

        Assert.Equal(["a.md", "c.md", "notes/b.md"], graph.Notes.Select(n => n.Path));
        Assert.Equal(graph.Links, reversed.Links, new GraphLinkComparer());
        Assert.Equal(["a.md", "c.md", "notes/b.md", "notes/b.md", "notes/b.md"], graph.Links.Select(l => l.Source));
        Assert.NotNull(graph.FindNote(@"notes\b.md"));
    }

    [Fact]
    public void ResolveNote_ExactPathFirst_ThenLinkRules()
    {
        var graph = LinkGraphBuilder.Build(
        [
            Doc("work/index.md", "# Work"),
            Doc("home/index.md", "# Home"),
            Doc("es.md", "---\naliases: [ES]\n---\n# Event Sourcing")
        ]);

        Assert.Equal("work/index.md", graph.ResolveNote(@"work\index.md").Path);
        Assert.Equal("es.md", graph.ResolveNote("Event Sourcing").Path);
        Assert.Equal(LinkStatus.Ambiguous, graph.ResolveNote("index").Status);
        Assert.Equal(LinkStatus.Broken, graph.ResolveNote("../../etc/passwd").Status);
    }

    [Fact]
    public void Store_RoundTripsGraph()
    {
        var dir = Path.Combine(Path.GetTempPath(), "corpus-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new LinkGraphStore(new FileSystem());
            var graph = LinkGraphBuilder.Build(
            [
                Doc("a.md", "# A\n\n[[b#x|label]] [[missing]] [[index]]"),
                Doc("b.md", "---\naliases: [Bee]\n---\n# B"),
                Doc("work/index.md", "# W"),
                Doc("home/index.md", "# H")
            ]);

            store.Save(graph, dir);
            var loaded = store.Load(dir);

            Assert.NotNull(loaded);
            Assert.Equal(graph.Notes.Select(n => (n.Path, n.Title, n.Id, string.Join(",", n.Aliases))),
                loaded.Notes.Select(n => (n.Path, n.Title, n.Id, string.Join(",", n.Aliases))));
            Assert.Equal(graph.Links, loaded.Links, new GraphLinkComparer());
            Assert.Contains("\"status\": \"Ambiguous\"", File.ReadAllText(store.GetPath(dir)));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Store_Load_ReturnsNull_WhenMissingOrWrongVersion()
    {
        var dir = Path.Combine(Path.GetTempPath(), "corpus-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new LinkGraphStore(new FileSystem());
            Assert.Null(store.Load(dir));

            File.WriteAllText(store.GetPath(dir), "{\"version\": 999, \"notes\": [], \"links\": []}");
            Assert.Null(store.Load(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // Records compare lists by reference, so compare GraphLinks field by field.
    private sealed class GraphLinkComparer : IEqualityComparer<GraphLink>
    {
        public bool Equals(GraphLink? x, GraphLink? y) =>
            x is not null && y is not null &&
            x.Source == y.Source && x.Raw == y.Raw && x.Status == y.Status &&
            x.Target == y.Target && x.Anchor == y.Anchor && x.Candidates.SequenceEqual(y.Candidates);

        public int GetHashCode(GraphLink obj) => HashCode.Combine(obj.Source, obj.Raw);
    }
}

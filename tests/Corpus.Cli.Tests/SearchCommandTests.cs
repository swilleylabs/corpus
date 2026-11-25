using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.IO;
using Corpus.Core.Links;
using NSubstitute;

namespace Corpus.Cli.Tests;

public class SearchCommandTests
{
    private static readonly string Root = Path.GetFullPath("corpus-root");
    private static readonly string IndexPath = Path.Combine(Root, Constants.CorpusDirName, Constants.IndexDirName);
    private static readonly string CachePath = Path.Combine(Root, Constants.CorpusDirName, Constants.CacheDirName);

    [Fact]
    public void Execute_FuzzyResults_AreLabeledAsCloseMatches()
    {
        var (console, fileSystem, engine) = Create();
        engine.Search(Arg.Any<SearchQuery>(), IndexPath)
            .Returns([new SearchHit("orleans.md", "Orleans", "<b>Orleans</b> streams", 0.5f, Fuzzy: true)]);

        var result = new SearchCommand(console, fileSystem, engine).Execute(["search", "orleens"]);

        Assert.Equal(0, result);
        console.Received(1).WriteLine(Arg.Is<string>(m => m.StartsWith("No exact matches")));
        console.Received(1).WriteLine("    [Orleans] streams");
    }

    [Fact]
    public void Execute_ExactResults_HaveNoCloseMatchLabel()
    {
        var (console, fileSystem, engine) = Create();
        engine.Search(Arg.Any<SearchQuery>(), IndexPath)
            .Returns([new SearchHit("orleans.md", "Orleans", "text", 1f)]);

        new SearchCommand(console, fileSystem, engine).Execute(["search", "orleans"]);

        console.DidNotReceive().WriteLine(Arg.Is<string>(m => m.StartsWith("No exact matches")));
        fileSystem.Received(1).WriteAllLines(
            Path.Combine(CachePath, Constants.LastSearchFileName),
            Arg.Is<IEnumerable<string>>(paths => paths.SequenceEqual(new[] { "orleans.md" })));
    }

    [Fact]
    public void Execute_RanksLinkedNotesHigher_AndShowsBacklinkCounts()
    {
        var (console, fileSystem, engine) = Create();
        ServeGraph(fileSystem,
            ("read-models.md", "# Read Models"),
            ("meeting.md", "# Meeting"),
            ("a.md", "# A\n\n[[read-models]]"),
            ("b.md", "# B\n\n[[read-models]]"),
            ("c.md", "# C\n\n[[read-models]]"));
        engine.Search(Arg.Any<SearchQuery>(), IndexPath).Returns(
        [
            new SearchHit("meeting.md", "Meeting", "", 0.13f),
            new SearchHit("read-models.md", "Read Models", "", 0.10f)
        ]);

        new SearchCommand(console, fileSystem, engine).Execute(["search", "projections"]);

        Received.InOrder(() =>
        {
            console.WriteLine("[1] Read Models  (0.14 · 3 backlinks)");
            console.WriteLine("[2] Meeting  (0.13)");
        });
        console.DidNotReceive().WriteLine(Arg.Is<string>(m => m.Contains("text ")));
    }

    [Fact]
    public void Execute_Explain_PrintsTheScoreBreakdown_AndIsNotPartOfTheQuery()
    {
        var (console, fileSystem, engine) = Create();
        ServeGraph(fileSystem, ("target.md", "# Target"), ("a.md", "# A\n\n[[target]]"));
        engine.Search(new SearchQuery("projections"), IndexPath)
            .Returns([new SearchHit("target.md", "Target", "", 0.5f)]);

        var result = new SearchCommand(console, fileSystem, engine).Execute(["search", "--explain", "projections"]);

        Assert.Equal(0, result);
        engine.Received(1).Search(new SearchQuery("projections"), IndexPath);
        console.Received(1).WriteLine("[1] Target  (0.60 · 1 backlink)");
        console.Received(1).WriteLine("    text 0.50 × links 1.21 (1 backlink) = 0.60");
    }

    [Fact]
    public void Execute_WithoutGraph_RanksByTextOnly()
    {
        var (console, fileSystem, engine) = Create();
        engine.Search(Arg.Any<SearchQuery>(), IndexPath).Returns(
        [
            new SearchHit("b.md", "B", "", 0.10f),
            new SearchHit("a.md", "A", "", 0.13f)
        ]);

        new SearchCommand(console, fileSystem, engine).Execute(["search", "x"]);

        Received.InOrder(() =>
        {
            console.WriteLine("[1] A  (0.13)");
            console.WriteLine("[2] B  (0.10)");
        });
    }

    [Fact]
    public void Execute_OldIndexFormat_ReturnsSixWithReindexHint()
    {
        var (console, fileSystem, engine) = Create();
        engine.Search(Arg.Any<SearchQuery>(), IndexPath).Returns(_ => throw new IndexOutOfDateException());

        var result = new SearchCommand(console, fileSystem, engine).Execute(["search", "events"]);

        Assert.Equal(6, result);
        console.Received(1).WriteLineError(Arg.Is<string>(m => m.Contains("Run `corpus index`")));
    }

    /// <summary>Builds a real link graph and makes the substitute file system return it.</summary>
    private static void ServeGraph(IFileSystem fileSystem, params (string Path, string Markdown)[] notes)
    {
        var parser = new MarkdownParser();
        var graph = LinkGraphBuilder.Build(
            notes.Select(n => new CorpusDocument(n.Path, new CorpusDocumentContent(n.Markdown, parser))));

        var capture = Substitute.For<IFileSystem>();
        capture.PathCombine(Arg.Any<string[]>()).Returns(call => Path.Combine(call.ArgAt<string[]>(0)));
        string? json = null;
        capture.When(x => x.WriteAllTextAtomic(Arg.Any<string>(), Arg.Any<string>())).Do(call => json = call.ArgAt<string>(1));
        new LinkGraphStore(capture).Save(graph, IndexPath);

        var graphPath = Path.Combine(IndexPath, Constants.GraphFileName);
        fileSystem.FileExists(graphPath).Returns(true);
        fileSystem.ReadAllText(graphPath).Returns(json!);
    }

    private static (IConsole, IFileSystem, ICorpusEngine) Create()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = Substitute.For<IFileSystem>();
        var engine = Substitute.For<ICorpusEngine>();

        fileSystem.GetCurrentDirectory().Returns(Root);
        fileSystem.FindCorpusRoot(Root).Returns(new CorpusPathFindResult
        {
            Root = Root,
            CorpusDir = new CorpusDirectory { Exists = true, Path = Path.Combine(Root, Constants.CorpusDirName) },
            IndexDir = new CorpusDirectory { Exists = true, Path = IndexPath },
            CacheDir = new CorpusDirectory { Exists = true, Path = CachePath }
        });
        fileSystem.DirectoryExists(IndexPath).Returns(true);
        fileSystem.PathCombine(Arg.Any<string[]>()).Returns(call => Path.Combine(call.ArgAt<string[]>(0)));

        return (console, fileSystem, engine);
    }
}

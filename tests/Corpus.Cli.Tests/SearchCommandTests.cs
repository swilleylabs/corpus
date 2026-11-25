using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.IO;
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
    public void Execute_OldIndexFormat_ReturnsSixWithReindexHint()
    {
        var (console, fileSystem, engine) = Create();
        engine.Search(Arg.Any<SearchQuery>(), IndexPath).Returns(_ => throw new IndexOutOfDateException());

        var result = new SearchCommand(console, fileSystem, engine).Execute(["search", "events"]);

        Assert.Equal(6, result);
        console.Received(1).WriteLineError(Arg.Is<string>(m => m.Contains("Run `corpus index`")));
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

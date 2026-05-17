using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.IO;
using NSubstitute;

namespace Corpus.Cli.Tests;

public class IndexCommandTests
{
    [Theory]
    [InlineData("index")]
    [InlineData("INDEX")]
    [InlineData("Index")]
    public void Use_ReturnsTrue_ForIndexCommand(string command)
    {
        var sut = CreateCommand();

        Assert.True(sut.Use(command));
    }

    [Fact]
    public void Use_ReturnsFalse_ForOtherCommands()
    {
        var sut = CreateCommand();

        Assert.False(sut.Use("search"));
    }

    [Fact]
    public void Execute_ReturnsThree_WhenCorpusRootCannotBeFound()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        fileSystem.FindCorpusRoot(TestPaths.Root).Returns((CorpusPathFindResult?)null);
        var sut = CreateCommand(console, fileSystem, engine);

        var result = sut.Execute(["index"]);

        Assert.Equal(3, result);
        console.Received(1).WriteLineError("No .corpus directory found. Run `corpus init` first.");
        engine.DidNotReceive().Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>());
        fileSystem.DidNotReceive().DeleteDirectory(Arg.Any<string>(), Arg.Any<bool>());
        fileSystem.DidNotReceive().CreateDirectory(Arg.Any<string>());
    }

    [Fact]
    public void Execute_RebuildsIndexAndIndexesMarkdownFiles()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        var indexedDocuments = new List<CorpusDocument>();
        var indexPaths = new List<string>();
        var sut = CreateCommand(console, fileSystem, engine);

        var firstFile = Path.Combine(TestPaths.Root, "one.md");
        var secondFile = Path.Combine(TestPaths.Root, "notes", "two.md");
        var corpusFile = Path.Combine(TestPaths.Root, Constants.CorpusDirName, "ignored.md");
        var gitFile = Path.Combine(TestPaths.Root, ".git", "ignored.md");

        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories)
            .Returns([firstFile, secondFile, corpusFile, gitFile]);
        fileSystem.ReadAllText(firstFile).Returns("# One");
        fileSystem.ReadAllText(secondFile).Returns("# Two");

        engine.When(x => x.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()))
            .Do(call =>
            {
                indexedDocuments.Add(call.ArgAt<CorpusDocument>(0));
                indexPaths.Add(call.ArgAt<string>(1));
            });

        var result = sut.Execute(["index"]);

        Assert.Equal(0, result);
        fileSystem.Received(1).DeleteDirectory(TestPaths.IndexPath, true);
        fileSystem.Received(1).CreateDirectory(TestPaths.IndexPath);
        Assert.Equal(["one.md", Path.Combine("notes", "two.md")], indexedDocuments.Select(d => d.FilePath));
        Assert.All(indexPaths, indexPath => Assert.Equal(TestPaths.IndexPath, indexPath));
        console.Received(1).WriteLine($"  files: 2");
        console.Received(1).WriteLine($"  index: {TestPaths.IndexPath}");
        console.Received(1).WriteLineSuccess(Arg.Is<string>(message => message.StartsWith("Indexed corpus in", StringComparison.Ordinal)));
    }

    [Fact]
    public void Execute_ReturnsFive_WhenUnauthorizedAccessOccurs()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        fileSystem
            .When(x => x.DeleteDirectory(TestPaths.IndexPath, true))
            .Do(_ => throw new UnauthorizedAccessException("locked"));
        var sut = CreateCommand(console, fileSystem);

        var result = sut.Execute(["index"]);

        Assert.Equal(5, result);
        console.Received(1).WriteLineError("Permission denied: locked");
    }

    [Fact]
    public void Execute_ReturnsOne_WhenUnexpectedErrorOccurs()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        fileSystem
            .When(x => x.DeleteDirectory(TestPaths.IndexPath, true))
            .Do(_ => throw new InvalidOperationException("boom"));
        var sut = CreateCommand(console, fileSystem);

        var result = sut.Execute(["index"]);

        Assert.Equal(1, result);
        console.Received(1).WriteLineError("Index failed: boom");
    }

    private static IndexCommand CreateCommand(
        IConsole? console = null,
        IFileSystem? fileSystem = null,
        ICorpusEngine? engine = null)
    {
        return new IndexCommand(
            console ?? Substitute.For<IConsole>(),
            fileSystem ?? CreateFileSystem(),
            engine ?? Substitute.For<ICorpusEngine>(),
            new MarkdownParser());
    }

    private static IFileSystem CreateFileSystem()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        var findResult = new CorpusPathFindResult
        {
            Root = TestPaths.Root,
            CorpusDir = new CorpusDirectory
            {
                Exists = true,
                Path = TestPaths.CorpusPath
            },
            IndexDir = new CorpusDirectory
            {
                Exists = true,
                Path = TestPaths.IndexPath
            },
            CacheDir = new CorpusDirectory
            {
                Exists = true,
                Path = TestPaths.CachePath
            }
        };

        fileSystem.GetCurrentDirectory().Returns(TestPaths.Root);
        fileSystem.FindCorpusRoot(TestPaths.Root).Returns(findResult);
        fileSystem.PathCombine(Arg.Any<string[]>())
            .Returns(call => Path.Combine(call.ArgAt<string[]>(0)));
        fileSystem.GetRelativePath(Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => Path.GetRelativePath(call.ArgAt<string>(0), call.ArgAt<string>(1)));

        return fileSystem;
    }

    private static class TestPaths
    {
        public static readonly string Root = Path.GetFullPath("corpus-root");
        public static readonly string CorpusPath = Path.Combine(Root, Constants.CorpusDirName);
        public static readonly string IndexPath = Path.Combine(CorpusPath, Constants.IndexDirName);
        public static readonly string CachePath = Path.Combine(CorpusPath, Constants.CacheDirName);
    }
}

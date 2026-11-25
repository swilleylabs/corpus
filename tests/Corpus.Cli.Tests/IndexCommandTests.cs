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
        engine.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        var sut = CreateCommand(console, fileSystem, engine);

        var firstFile = Path.Combine(TestPaths.Root, "one.md");
        var secondFile = Path.Combine(TestPaths.Root, "notes", "two.md");
        var corpusFile = Path.Combine(TestPaths.Root, Constants.CorpusDirName, "ignored.md");
        var gitFile = Path.Combine(TestPaths.Root, ".git", "ignored.md");

        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories)
            .Returns([firstFile, secondFile, corpusFile, gitFile]);
        fileSystem.ReadAllText(firstFile).Returns("---\ncreatedAt: 2024-01-01\n---\n# One");
        fileSystem.ReadAllText(secondFile).Returns("---\ncreatedAt: 2024-01-02\n---\n# Two");

        engine.When(x => x.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()))
            .Do(call =>
            {
                indexedDocuments.Add(call.ArgAt<CorpusDocument>(0));
                indexPaths.Add(call.ArgAt<string>(1));
            });

        var result = sut.Execute(["index", "--force"]);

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
    public void Execute_UpdatesDocumentsWithoutFrontMatter()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        engine.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        var sut = CreateCommand(console, fileSystem, engine);

        var fileWithoutFrontMatter = Path.Combine(TestPaths.Root, "no-frontmatter.md");
        var creationTime = new DateTime(2024, 1, 1, 12, 0, 0);

        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories)
            .Returns([fileWithoutFrontMatter]);
        fileSystem.ReadAllText(fileWithoutFrontMatter).Returns("# No Front Matter");
        fileSystem.GetCreationTime(fileWithoutFrontMatter).Returns(creationTime);

        var result = sut.Execute(["index", "--force"]);

        Assert.Equal(0, result);
        fileSystem.Received(1).WriteAllText(
            fileWithoutFrontMatter,
            Arg.Is<string>(content => content.Contains("---") && content.Contains("createdAt:")));
    }

    [Fact]
    public void Execute_IndexesDocumentsWithoutFrontMatter_UnderRelativePath()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        var indexedDocuments = new List<CorpusDocument>();
        engine.When(x => x.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()))
            .Do(call => indexedDocuments.Add(call.ArgAt<CorpusDocument>(0)));
        var sut = CreateCommand(console, fileSystem, engine);

        var fileWithoutFrontMatter = Path.Combine(TestPaths.Root, "notes", "no-frontmatter.md");
        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories)
            .Returns([fileWithoutFrontMatter]);
        fileSystem.ReadAllText(fileWithoutFrontMatter).Returns("# No Front Matter");

        sut.Execute(["index"]);

        var document = Assert.Single(indexedDocuments);
        Assert.Equal(Path.Combine("notes", "no-frontmatter.md"), document.FilePath);
    }

    [Fact]
    public void Execute_SavesLinkGraphFromAllDocuments_IncludingSkippedOnes()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        // The engine skips every file as unchanged; the graph must still cover all of them.
        engine.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var sut = CreateCommand(console, fileSystem, engine);

        var a = Path.Combine(TestPaths.Root, "a.md");
        var b = Path.Combine(TestPaths.Root, "b.md");
        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories).Returns([a, b]);
        fileSystem.ReadAllText(a).Returns("---\ncreatedAt: 2024-01-01\n---\n# A\n\n[[b]] [[missing]]");
        fileSystem.ReadAllText(b).Returns("---\ncreatedAt: 2024-01-01\n---\n# B");
        var graphPath = Path.Combine(TestPaths.IndexPath, Constants.GraphFileName);
        string? savedGraph = null;
        fileSystem.When(x => x.WriteAllTextAtomic(graphPath, Arg.Any<string>()))
            .Do(call => savedGraph = call.ArgAt<string>(1));

        var result = sut.Execute(["index"]);

        Assert.Equal(0, result);
        Assert.NotNull(savedGraph);
        Assert.Contains("\"target\": \"b.md\"", savedGraph);
        console.Received(1).WriteLine("  files: 0");
        console.Received(1).WriteLine("  links: 1 resolved, 1 broken, 0 ambiguous");
        console.Received(1).WriteLineWarning("a.md: [[missing]] not found");
    }

    [Fact]
    public void Execute_RebuildsAutomatically_WhenIndexFormatIsOld()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        engine.NeedsRebuild(TestPaths.IndexPath).Returns(true);
        var hashes = new List<string>();
        engine.When(x => x.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()))
            .Do(call => hashes.Add(call.ArgAt<string>(2)));
        var file = Path.Combine(TestPaths.Root, "a.md");
        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories).Returns([file]);
        fileSystem.ReadAllText(file).Returns("---\ncreatedAt: 2024-01-01\n---\n# A");
        var sut = CreateCommand(console, fileSystem, engine);

        var result = sut.Execute(["index"]);

        Assert.Equal(0, result);
        console.Received(1).WriteLineInfo(Arg.Is<string>(m => m.Contains("older version")));
        fileSystem.Received(1).DeleteDirectory(TestPaths.IndexPath, true);
        Assert.Equal([""], hashes); // forced: every file re-indexed
    }

    [Fact]
    public void Execute_RemovesDeletedNotes_PassingEveryNoteOnDisk()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        // Both files are unchanged and skipped; they must still count as existing.
        engine.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        engine.RemoveMissing(Arg.Any<IEnumerable<string>>(), TestPaths.IndexPath).Returns(["gone.md", "old.md"]);
        var a = Path.Combine(TestPaths.Root, "a.md");
        var b = Path.Combine(TestPaths.Root, "notes", "b.md");
        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories).Returns([a, b]);
        fileSystem.ReadAllText(Arg.Any<string>()).Returns("---\ncreatedAt: 2024-01-01\n---\n# Note");
        var sut = CreateCommand(console, fileSystem, engine);

        var result = sut.Execute(["index"]);

        Assert.Equal(0, result);
        engine.Received(1).RemoveMissing(
            Arg.Is<IEnumerable<string>>(paths => paths.SequenceEqual(new[] { "a.md", Path.Combine("notes", "b.md") })),
            TestPaths.IndexPath);
        console.Received(1).WriteLine("  removed: 2");
    }

    [Fact]
    public void Execute_NothingRemoved_PrintsNoRemovedLine()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories).Returns([]);
        var sut = CreateCommand(console, fileSystem, engine);

        sut.Execute(["index"]);

        engine.Received(1).RemoveMissing(Arg.Any<IEnumerable<string>>(), TestPaths.IndexPath);
        console.DidNotReceive().WriteLine(Arg.Is<string>(m => m.StartsWith("  removed:")));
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

        var result = sut.Execute(["index", "--force"]);

        Assert.Equal(5, result);
        console.Received(1).WriteLineError("Permission denied: locked");
    }

    [Fact]
    public void Execute_WithForceFlag_DeletesAndRebuildsIndex()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        engine.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        var sut = CreateCommand(console, fileSystem, engine);

        var firstFile = Path.Combine(TestPaths.Root, "one.md");
        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories)
            .Returns([firstFile]);
        fileSystem.ReadAllText(firstFile).Returns("---\ncreatedAt: 2024-01-01\n---\n# One");

        var result = sut.Execute(["index", "--force"]);

        Assert.Equal(0, result);
        fileSystem.Received(1).DeleteDirectory(TestPaths.IndexPath, true);
        fileSystem.Received(1).CreateDirectory(TestPaths.IndexPath);
        engine.Received(1).Index(
            Arg.Any<CorpusDocument>(),
            TestPaths.IndexPath,
            string.Empty); // Empty hash when force flag is used
    }

    [Fact]
    public void Execute_WithoutForceFlag_DoesNotDeleteIndex()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = CreateFileSystem();
        var engine = Substitute.For<ICorpusEngine>();
        engine.Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        var sut = CreateCommand(console, fileSystem, engine);

        var firstFile = Path.Combine(TestPaths.Root, "one.md");
        fileSystem.EnumerateFiles(TestPaths.Root, "*.md", SearchOption.AllDirectories)
            .Returns([firstFile]);
        fileSystem.ReadAllText(firstFile).Returns("---\ncreatedAt: 2024-01-01\n---\n# One");
        fileSystem.GetSha256Hash(Arg.Any<string>()).Returns("abc123hash");

        var result = sut.Execute(["index"]);

        Assert.Equal(0, result);
        fileSystem.DidNotReceive().DeleteDirectory(Arg.Any<string>(), Arg.Any<bool>());
        fileSystem.DidNotReceive().CreateDirectory(Arg.Any<string>());
        engine.Received(1).Index(
            Arg.Any<CorpusDocument>(),
            TestPaths.IndexPath,
            Arg.Is<string>(hash => !string.IsNullOrEmpty(hash))); // Hash is provided when force flag is not used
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

        var result = sut.Execute(["index", "--force"]);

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

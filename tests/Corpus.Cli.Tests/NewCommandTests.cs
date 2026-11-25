using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.IO;
using NSubstitute;

namespace Corpus.Cli.Tests;

public class NewCommandTests
{
    private static readonly string Root = Path.GetFullPath("corpus-root");
    private static readonly string IndexPath = Path.Combine(Root, Constants.CorpusDirName, Constants.IndexDirName);

    [Fact]
    public void Execute_IndexesNewNoteUnderItsRelativePath()
    {
        var (console, fileSystem, engine) = Create(currentDirectory: Root);
        CorpusDocument? indexed = null;
        engine.When(x => x.Index(Arg.Any<CorpusDocument>(), IndexPath, ""))
            .Do(call => indexed = call.ArgAt<CorpusDocument>(0));

        var result = new NewCommand(console, fileSystem, engine, new MarkdownParser()).Execute(["new", "Event Sourcing"]);

        Assert.Equal(0, result);
        Assert.NotNull(indexed);
        Assert.Equal("Event Sourcing.md", indexed.FilePath);
        Assert.Equal("Event Sourcing", indexed.Title);
        fileSystem.Received(1).WriteAllText(Path.Combine(Root, "Event Sourcing.md"), Arg.Any<string>());
        console.Received(1).WriteLine("Created Event Sourcing.md");
    }

    [Fact]
    public void Execute_InSubfolder_IndexesPathRelativeToCorpusRoot()
    {
        var subfolder = Path.Combine(Root, "work");
        var (console, fileSystem, engine) = Create(currentDirectory: subfolder);
        CorpusDocument? indexed = null;
        engine.When(x => x.Index(Arg.Any<CorpusDocument>(), IndexPath, ""))
            .Do(call => indexed = call.ArgAt<CorpusDocument>(0));

        new NewCommand(console, fileSystem, engine, new MarkdownParser()).Execute(["new", "Retry Policy"]);

        Assert.Equal(Path.Combine("work", "Retry Policy.md"), indexed!.FilePath);
        fileSystem.Received(1).WriteAllText(Path.Combine(subfolder, "Retry Policy.md"), Arg.Any<string>());
    }

    [Fact]
    public void Execute_NameTaken_AddsANumber()
    {
        var (console, fileSystem, engine) = Create(currentDirectory: Root);
        fileSystem.FileExists(Path.Combine(Root, "Notes.md")).Returns(true);

        new NewCommand(console, fileSystem, engine, new MarkdownParser()).Execute(["new", "Notes"]);

        engine.Received(1).Index(Arg.Is<CorpusDocument>(d => d.FilePath == "Notes (1).md"), IndexPath, "");
    }

    [Fact]
    public void Execute_OldIndexFormat_CreatesTheNoteAndSaysItIsNotSearchableYet()
    {
        var (console, fileSystem, engine) = Create(currentDirectory: Root);
        engine.Index(Arg.Any<CorpusDocument>(), IndexPath, "").Returns(_ => throw new IndexOutOfDateException());

        var result = new NewCommand(console, fileSystem, engine, new MarkdownParser()).Execute(["new", "Notes"]);

        Assert.Equal(0, result);
        fileSystem.Received(1).WriteAllText(Path.Combine(Root, "Notes.md"), Arg.Any<string>());
        console.Received(1).WriteLine("Created Notes.md");
        console.Received(1).WriteLineWarning(Arg.Is<string>(m => m.Contains("isn't searchable yet") && m.Contains("`corpus index`")));
    }

    private static (IConsole, IFileSystem, ICorpusEngine) Create(string currentDirectory)
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = Substitute.For<IFileSystem>();
        var engine = Substitute.For<ICorpusEngine>();

        fileSystem.GetCurrentDirectory().Returns(currentDirectory);
        fileSystem.FindCorpusRoot(currentDirectory).Returns(new CorpusPathFindResult
        {
            Root = Root,
            CorpusDir = new CorpusDirectory { Exists = true, Path = Path.Combine(Root, Constants.CorpusDirName) },
            IndexDir = new CorpusDirectory { Exists = true, Path = IndexPath },
            CacheDir = new CorpusDirectory { Exists = true, Path = Path.Combine(Root, Constants.CorpusDirName, Constants.CacheDirName) }
        });
        fileSystem.PathCombine(Arg.Any<string[]>()).Returns(call => Path.Combine(call.ArgAt<string[]>(0)));
        fileSystem.GetRelativePath(Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => Path.GetRelativePath(call.ArgAt<string>(0), call.ArgAt<string>(1)));

        return (console, fileSystem, engine);
    }
}

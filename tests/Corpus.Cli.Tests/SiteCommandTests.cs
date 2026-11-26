using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.Indexing;
using Corpus.Core.IO;
using Corpus.Engine.Lucene;
using NSubstitute;

namespace Corpus.Cli.Tests;

public sealed class SiteCommandTests : IDisposable
{
    private readonly string _container = Path.Combine(Path.GetTempPath(), "corpus-site-command-tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly FileSystem _realFileSystem = new();
    private readonly IFileSystem _fileSystem;
    private readonly LuceneEngine _engine;
    private readonly MarkdownParser _parser = new();
    private readonly IConsole _console = Substitute.For<IConsole>();
    private readonly List<string> _opened = [];

    public SiteCommandTests()
    {
        _root = Path.Combine(_container, "notes");
        new CorpusInitializer().Initialize(Path.Combine(_root, Constants.CorpusDirName));
        _fileSystem = new FileSystemInCorpus(_realFileSystem, _root);
        _engine = new LuceneEngine(_fileSystem);
        File.WriteAllText(Path.Combine(_root, "a.md"), "---\ntags: [x]\n---\n# A\n\n[[b]]");
        File.WriteAllText(Path.Combine(_root, "b.md"), "# B");
    }

    public void Dispose()
    {
        if (Directory.Exists(_container))
            Directory.Delete(_container, recursive: true);
    }

    [Fact]
    public void WritesTheSite_AndPrintsWhereToOpenIt()
    {
        Index();

        var result = Sut().Execute(["site"]);

        Assert.Equal(0, result);
        var indexPage = Path.Combine(_root, Constants.CorpusDirName, "site", "index.html");
        Assert.True(File.Exists(indexPage));
        _console.Received(1).WriteLineSuccess("Wrote 2 note pages and 1 tag page");
        _console.Received(1).WriteLine($"  open: {new Uri(indexPage).AbsoluteUri}");
        _console.DidNotReceive().WriteLineWarning(Arg.Any<string>());
        Assert.Empty(_opened);
    }

    [Fact]
    public void Open_OpensTheIndexPage()
    {
        Index();

        Assert.Equal(0, Sut().Execute(["site", "--open"]));
        Assert.Equal([Path.Combine(_root, Constants.CorpusDirName, "site", "index.html")], _opened);
    }

    [Fact]
    public void NotIndexed_ReturnsSix()
    {
        Assert.Equal(6, Sut().Execute(["site"]));
        _console.Received(1).WriteLineError(Arg.Is<string>(m => m.Contains("Run `corpus index`")));
        Assert.False(Directory.Exists(Path.Combine(_root, Constants.CorpusDirName, "site")));
    }

    [Fact]
    public void OldIndexFormat_ReturnsSix()
    {
        Index();
        File.WriteAllText(Path.Combine(_root, Constants.CorpusDirName, Constants.IndexDirName, "format.txt"), "corpus-lucene-1");

        Assert.Equal(6, Sut().Execute(["site"]));
        _console.Received(1).WriteLineError(Arg.Is<string>(m => m.Contains("older version")));
    }

    [Fact]
    public void StaleIndex_StillWritesTheSite_AndWarns()
    {
        Index();
        File.WriteAllText(Path.Combine(_root, "new.md"), "# New");

        Assert.Equal(0, Sut().Execute(["site"]));
        _console.Received(1).WriteLineWarning(Arg.Is<string>(m => m.Contains("out of date") && m.Contains("corpus index")));
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("--open", "extra")]
    public void UnknownOptions_ReturnTwo(params string[] options)
    {
        Assert.Equal(2, Sut().Execute(["site", .. options]));
        _console.Received(1).WriteLineError("Usage: corpus site [--open]");
    }

    private SiteCommand Sut() => new(_console, _fileSystem, _engine, _parser, path => _opened.Add(path));

    private void Index() =>
        new CorpusIndexer(_realFileSystem, _engine, _parser)
            .Run(_realFileSystem.FindCorpusRoot(_root)!, force: false, writeFrontMatter: false);
}

using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.Indexing;
using Corpus.Core.IO;
using Corpus.Engine.Lucene;
using NSubstitute;

namespace Corpus.Cli.Tests;

/// <summary>`corpus doctor` and `corpus stats` against a real temporary corpus and index.</summary>
public sealed class DoctorAndStatsCommandTests : IDisposable
{
    private readonly string _container = Path.Combine(Path.GetTempPath(), "corpus-doctor-tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly FileSystem _realFileSystem = new();
    private readonly IFileSystem _fileSystem;
    private readonly LuceneEngine _engine;
    private readonly MarkdownParser _parser = new();
    private readonly IConsole _console = Substitute.For<IConsole>();
    private readonly List<string> _output = [];

    public DoctorAndStatsCommandTests()
    {
        _root = Path.Combine(_container, "notes");
        new CorpusInitializer().Initialize(Path.Combine(_root, Constants.CorpusDirName));
        File.WriteAllText(Path.Combine(_root, Constants.CorpusDirName, Constants.ConfigFileName), "default_editor = \"code\"\n");

        // The real file system, except that the current directory is the test corpus.
        _fileSystem = new FileSystemInCorpus(_realFileSystem, _root);
        _engine = new LuceneEngine(_fileSystem);

        _console.When(c => c.WriteLine(Arg.Any<string>())).Do(c => _output.Add(c.Arg<string>()));
        _console.When(c => c.WriteLineSuccess(Arg.Any<string>())).Do(c => _output.Add("✓ " + c.Arg<string>()));
        _console.When(c => c.WriteLineWarning(Arg.Any<string>())).Do(c => _output.Add("Warning: " + c.Arg<string>()));
        _console.When(c => c.WriteLineInfo(Arg.Any<string>())).Do(c => _output.Add("Info: " + c.Arg<string>()));
        _console.When(c => c.WriteLineError(Arg.Any<string>())).Do(c => _output.Add("Error: " + c.Arg<string>()));
    }

    public void Dispose()
    {
        if (Directory.Exists(_container))
            Directory.Delete(_container, recursive: true);
    }

    [Fact]
    public void Doctor_HealthyCorpus_ReturnsZero()
    {
        Write("a.md", "---\ntags: []\n---\n# A\n\n[[b]]");
        Write("b.md", "---\ntags: []\n---\n# B\n\n[[a]]");
        Index();

        var result = Doctor(editorFound: true);

        Assert.Equal(0, result);
        Assert.Contains(_output, l => l.StartsWith("✓ Search index is up to date"));
        Assert.Contains("✓ No broken links", _output);
        Assert.Contains("✓ No ambiguous links", _output);
        Assert.Contains("✓ Every note has a # title", _output);
        Assert.Contains("✓ Editor `code` found (used by `corpus open`)", _output);
        Assert.Contains("✓ No problems found.", _output);
        Assert.DoesNotContain(_output, l => l.StartsWith("Warning:") || l.StartsWith("Error:"));
    }

    [Fact]
    public void Doctor_NeverIndexed_IsAnError()
    {
        Write("a.md", "# A");

        var result = Doctor(editorFound: true);

        Assert.Equal(1, result);
        Assert.Contains(_output, l => l.StartsWith("Error: This corpus hasn't been indexed yet") && l.Contains("`corpus index`"));
        Assert.DoesNotContain(_output, l => l.Contains("broken link"));
        Assert.Contains("1 problem found.", _output);
    }

    [Fact]
    public void Doctor_ListsEachProblemWithItsFix()
    {
        Write("a.md", "---\ntags: []\n---\n# A\n\n[[missing]] [[index]]");
        Write(Path.Combine("work", "index.md"), "---\ntags: []\n---\n# Work");
        Write(Path.Combine("home", "index.md"), "---\ntags: []\n---\n# Home");
        Write("scratch.md", "---\ntags: []\n---\nno heading");
        Index();

        var result = Doctor(editorFound: false);

        Assert.Equal(1, result);
        Assert.Contains("Warning: 1 broken link. Fix the link or create the missing note.", _output);
        Assert.Contains("    a.md: [[missing]]", _output);
        Assert.Contains(_output, l => l.StartsWith("Warning: 1 ambiguous link") && l.Contains("[[work/index]]"));
        Assert.Contains("    a.md: [[index]] matches home/index.md, work/index.md", _output);
        Assert.Contains("Warning: 1 note has no # title and shows as \"Untitled\". Add a heading on the first line.", _output);
        Assert.Contains("    scratch.md", _output);
        Assert.Contains(_output, l => l.StartsWith("Warning: Editor `code` wasn't found on your PATH"));
        Assert.Contains(_output, l => l.StartsWith("Info: 4 notes have no links in or out"));
        Assert.Contains("4 problems found.", _output);
    }

    [Fact]
    public void Doctor_StaleIndex_AndMissingFrontMatter()
    {
        Write("a.md", "---\ntags: []\n---\n# A");
        Index();
        Write("late.md", "# Late");

        var result = Doctor(editorFound: true);

        Assert.Equal(1, result);
        Assert.Contains(_output, l => l.StartsWith("Warning: 1 note changed since the last index") && l.Contains("corpus watch"));
        Assert.Contains("    late.md (not indexed)", _output);
        Assert.Contains("Info: 1 note has no front matter yet; the next `corpus index` adds it.", _output);
    }

    [Fact]
    public void Doctor_InfoOnly_StillReturnsZero()
    {
        Write("lonely.md", "---\ntags: []\n---\n# Lonely");
        Index();

        Assert.Equal(0, Doctor(editorFound: true));
        Assert.Contains(_output, l => l.StartsWith("Info: 1 note has no links in or out"));
    }

    [Fact]
    public void Doctor_MissingEditorSetting_IsAWarning()
    {
        File.WriteAllText(Path.Combine(_root, Constants.CorpusDirName, Constants.ConfigFileName), "# nothing here\n");
        Index();

        Assert.Equal(1, Doctor(editorFound: true));
        Assert.Contains(_output, l => l.StartsWith("Warning: No default_editor in .corpus/config.toml"));
    }

    [Fact]
    public void Doctor_ShowsAtMostTenItems()
    {
        Write("a.md", "---\ntags: []\n---\n# A\n\n" + string.Join(" ", Enumerable.Range(0, 13).Select(i => $"[[gone-{i:D2}]]")));
        Index();

        Doctor(editorFound: true);

        Assert.Equal(10, _output.Count(l => l.StartsWith("    a.md: [[gone-")));
        Assert.Contains("    ...and 3 more", _output);
    }

    [Fact]
    public void Doctor_NeverModifiesNotes()
    {
        var path = Write("late.md", "# Late");
        Index();
        var before = File.GetLastWriteTimeUtc(path);

        Doctor(editorFound: true);
        Stats();

        Assert.Equal("# Late", File.ReadAllText(path));
        Assert.Equal(before, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Stats_SummarizesTheCorpus()
    {
        Write("read-models.md", "---\ntags: [architecture, Event Sourcing]\n---\n# Read Models\n\nProjections build read models.");
        Write("cqrs.md", "---\ntags: [architecture]\n---\n# CQRS\n\nQueries hit [[read-models]].");
        Write(Path.Combine("work", "kafka.md"), "---\ntags: []\n---\n# Kafka\n\nConsumers update [[read-models]] and [[missing]].");
        Write(Path.Combine("work", "lonely.md"), "---\ntags: []\n---\n# Lonely");
        Index();

        var result = Stats();

        Assert.Equal(0, result);
        Assert.Contains($"Corpus: {Path.GetFullPath(_root)}", _output);
        // Titles plus bodies: 2+4, 1+4, 1+6, 1. "read-models" counts as two words.
        Assert.Contains("  notes:        4 (19 words) in 1 folder", _output);
        Assert.Contains("  tags:         2 · architecture (2), event sourcing (1)", _output);
        Assert.Contains("  links:        2 resolved, 1 broken, 0 ambiguous", _output);
        Assert.Contains("  orphans:      1", _output);
        Assert.Contains("  most linked:  Read Models (2)", _output);
        Assert.Contains(_output, l => l.StartsWith("  index:        up to date, last indexed "));
    }

    [Fact]
    public void Stats_BeforeIndexing_ShowsNotesAndSaysToIndex()
    {
        Write("a.md", "# A\n\nOne two three.");

        Assert.Equal(0, Stats());
        Assert.Contains("  notes:        1 (4 words)", _output);
        Assert.Contains("  tags:         none", _output);
        Assert.DoesNotContain(_output, l => l.StartsWith("  links:"));
        Assert.Contains("  index:        not indexed yet. Run `corpus index`", _output);
    }

    [Theory]
    [InlineData("doctor")]
    [InlineData("stats")]
    public void ExtraArguments_ReturnTwo(string command)
    {
        ICommand sut = command == "doctor"
            ? new DoctorCommand(_console, _fileSystem, _engine, _parser, _ => true)
            : new StatsCommand(_console, _fileSystem, _engine, _parser);

        Assert.Equal(2, sut.Execute([command, "--json"]));
        Assert.Contains($"Error: Usage: corpus {command}", _output);
    }

    private int Doctor(bool editorFound) =>
        new DoctorCommand(_console, _fileSystem, _engine, _parser, _ => editorFound).Execute(["doctor"]);

    private int Stats() => new StatsCommand(_console, _fileSystem, _engine, _parser).Execute(["stats"]);

    private void Index()
    {
        new CorpusIndexer(_realFileSystem, _engine, _parser)
            .Run(_realFileSystem.FindCorpusRoot(_root)!, force: false, writeFrontMatter: false);
    }

    private string Write(string relativePath, string markdown)
    {
        var fullPath = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, markdown);
        return fullPath;
    }
}

/// <summary>The real file system, with the current directory pinned to a test corpus.</summary>
internal sealed class FileSystemInCorpus(IFileSystem inner, string root) : IFileSystem
{
    public string GetCurrentDirectory() => root;

    public CorpusPathFindResult? FindCorpusRoot(string startPath) => inner.FindCorpusRoot(startPath);
    public bool DirectoryExists(string path) => inner.DirectoryExists(path);
    public bool FileExists(string path) => inner.FileExists(path);
    public string ReadAllText(string filePath) => inner.ReadAllText(filePath);
    public string[] ReadAllLines(string filePath) => inner.ReadAllLines(filePath);
    public void WriteAllText(string filePath, string content) => inner.WriteAllText(filePath, content);
    public void WriteAllTextAtomic(string filePath, string content) => inner.WriteAllTextAtomic(filePath, content);
    public void WriteAllLines(string filePath, IEnumerable<string> contents) => inner.WriteAllLines(filePath, contents);
    public void DeleteFile(string filePath) => inner.DeleteFile(filePath);
    public void CreateDirectory(string path) => inner.CreateDirectory(path);
    public void DeleteDirectory(string path, bool recursive) => inner.DeleteDirectory(path, recursive);
    public IEnumerable<string> EnumerateFiles(string path, string pattern, SearchOption option) => inner.EnumerateFiles(path, pattern, option);
    public string PathCombine(params string[] paths) => inner.PathCombine(paths);
    public string GetRelativePath(string relativeTo, string path) => inner.GetRelativePath(relativeTo, path);
    public DateTime GetCreationTime(string filePath) => inner.GetCreationTime(filePath);
    public DateTime GetLastWriteTimeUtc(string filePath) => inner.GetLastWriteTimeUtc(filePath);
    public string GetSha256Hash(string content) => inner.GetSha256Hash(content);
}

using System.Diagnostics;
using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.Indexing;
using Corpus.Core.IO;
using Corpus.Core.Links;
using Corpus.Engine.Lucene;
using NSubstitute;

namespace Corpus.Cli.Tests;

public class WatchCommandTests
{
    private static readonly char Sep = Path.DirectorySeparatorChar;

    [Theory]
    [InlineData("notes/a.md", true)]
    [InlineData("notes/A.MD", true)]
    [InlineData("notes/projects", true)]        // folder: renames and deletes raise no .md events
    [InlineData("notes/a.md.swp", false)]
    [InlineData("notes/.a.md~", false)]
    [InlineData("notes/.corpus/index/graph.json", false)]
    [InlineData("notes/.corpus/index/_0.cfs", false)]
    [InlineData("notes/.git/HEAD", false)]
    [InlineData("notes/.git/objects", false)]
    public void IsRelevant(string path, bool expected)
    {
        var fullPath = Path.Combine(Path.GetTempPath(), path.Replace('/', Sep));

        Assert.Equal(expected, WatchCommand.IsRelevant(fullPath));
    }

    [Fact]
    public void DescribeChanges_NamesUpToThreeNotes()
    {
        var graph = LinkGraphBuilder.Build([]);

        Assert.Equal("indexed a.md · removed b.md",
            WatchCommand.DescribeChanges(new IndexResult(1, ["a.md"], ["b.md"], graph)));
        Assert.Equal("indexed a.md, b.md, c.md",
            WatchCommand.DescribeChanges(new IndexResult(3, ["a.md", "b.md", "c.md"], [], graph)));
        Assert.Equal("indexed 4 notes",
            WatchCommand.DescribeChanges(new IndexResult(4, ["a.md", "b.md", "c.md", "d.md"], [], graph)));
        Assert.Equal("no note changes", WatchCommand.DescribeChanges(new IndexResult(0, [], [], graph)));
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("--limit")]
    [InlineData("--limit", "0")]
    [InlineData("--limit", "x")]
    public void Execute_BadArguments_ReturnsTwo(params string[] options)
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.GetCurrentDirectory().Returns("/notes");
        fileSystem.FindCorpusRoot("/notes").Returns(Corpus("/notes"));

        var result = new WatchCommand(console, fileSystem, Substitute.For<ICorpusEngine>(), new MarkdownParser())
            .Execute(["watch", .. options]);

        Assert.Equal(2, result);
        console.Received().WriteLineError("Usage: corpus watch [--site] [--limit <n>]");
    }

    [Fact]
    public void Execute_OldIndexFormat_ReturnsSixWithoutWatching()
    {
        var console = Substitute.For<IConsole>();
        var fileSystem = Substitute.For<IFileSystem>();
        var engine = Substitute.For<ICorpusEngine>();
        fileSystem.GetCurrentDirectory().Returns("/notes");
        fileSystem.FindCorpusRoot("/notes").Returns(Corpus("/notes"));
        engine.NeedsRebuild(Arg.Any<string>()).Returns(true);

        var result = new WatchCommand(console, fileSystem, engine, new MarkdownParser()).Execute(["watch"]);

        Assert.Equal(6, result);
        console.Received(1).WriteLineError(Arg.Is<string>(m => m.Contains("Run `corpus index`")));
        engine.DidNotReceive().Index(Arg.Any<CorpusDocument>(), Arg.Any<string>(), Arg.Any<string>());
    }

    /// <summary>
    /// Runs the real `corpus watch` process and checks that note changes reach the
    /// index on their own, without ever adding front matter to the notes.
    /// </summary>
    [Fact]
    public async Task Watch_KeepsTheIndexCurrent_WithoutModifyingNotes()
    {
        var container = Path.Combine(Path.GetTempPath(), "corpus-watch-tests", Guid.NewGuid().ToString("N"));
        var root = Path.Combine(container, "notes");
        new CorpusInitializer().Initialize(Path.Combine(root, Constants.CorpusDirName));
        File.WriteAllText(Path.Combine(root, "kafka.md"), "# Kafka\n\nA log of events.\n");

        var indexPath = Path.Combine(root, Constants.CorpusDirName, Constants.IndexDirName);
        var engine = new LuceneEngine(new FileSystem());
        List<string> Search(string query) =>
            engine.Search(new SearchQuery(query), indexPath).Select(h => h.Path).Order().ToList();

        using var watch = Process.Start(new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "corpus.dll"), "watch"])
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        })!;
        watch.OutputDataReceived += (_, _) => { };
        watch.ErrorDataReceived += (_, _) => { };
        watch.BeginOutputReadLine();
        watch.BeginErrorReadLine();

        try
        {
            await Eventually("initial pass", () => Search("kafka").SequenceEqual(["kafka.md"]));

            var orleans = Path.Combine(root, "work", "orleans.md");
            Directory.CreateDirectory(Path.GetDirectoryName(orleans)!);
            File.WriteAllText(orleans, "# Orleans\n\nVirtual actors. See [[kafka]].\n");
            await Eventually("new note", () => Search("actors").SequenceEqual(["work/orleans.md"]));

            File.AppendAllText(orleans, "\nGrains persist snapshots.\n");
            await Eventually("edit", () => Search("snapshots").SequenceEqual(["work/orleans.md"]));
            Assert.False(File.ReadAllText(orleans).StartsWith("---"), "watch must not add front matter");

            var graph = new LinkGraphStore(new FileSystem());
            await Eventually("link graph", () => graph.Load(indexPath)?.Backlinks("kafka.md").Count == 1);

            File.Delete(orleans);
            await Eventually("delete", () => Search("actors").Count == 0);
            await Eventually("link graph after delete", () => graph.Load(indexPath)?.Backlinks("kafka.md").Count == 0);
        }
        finally
        {
            watch.Kill(entireProcessTree: true);
            await watch.WaitForExitAsync();
            Directory.Delete(container, recursive: true);
        }
    }

    /// <summary>
    /// Runs the real `corpus watch --site` process and checks that the web pages follow
    /// note changes: new notes get a page, links point at them, deleted notes lose theirs.
    /// </summary>
    [Fact]
    public async Task WatchSite_KeepsTheWebPagesCurrent()
    {
        var container = Path.Combine(Path.GetTempPath(), "corpus-watch-tests", Guid.NewGuid().ToString("N"));
        var root = Path.Combine(container, "notes");
        new CorpusInitializer().Initialize(Path.Combine(root, Constants.CorpusDirName));
        var kafka = Path.Combine(root, "kafka.md");
        File.WriteAllText(kafka, "# Kafka\n\nA log of events.\n");

        var site = Path.Combine(root, Constants.CorpusDirName, "site");
        string? Page(string relative)
        {
            var path = Path.Combine(site, relative);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        using var watch = Process.Start(new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "corpus.dll"), "watch", "--site"])
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        })!;
        watch.OutputDataReceived += (_, _) => { };
        watch.ErrorDataReceived += (_, _) => { };
        watch.BeginOutputReadLine();
        watch.BeginErrorReadLine();

        try
        {
            await Eventually("initial site", () => Page("notes/kafka.html")?.Contains("A log of events.") == true);

            var orleans = Path.Combine(root, "orleans.md");
            File.WriteAllText(orleans, "# Orleans\n\nVirtual actors. See [[kafka]].\n");
            await Eventually("new note page", () =>
                Page("notes/orleans.html")?.Contains("<a class=\"wikilink\" href=\"kafka.html\">kafka</a>") == true);
            await Eventually("backlink on the linked page", () => Page("notes/kafka.html")?.Contains("<a href=\"orleans.html\">Orleans</a>") == true);

            File.Delete(orleans);
            await Eventually("deleted note's page removed", () => Page("notes/orleans.html") is null);
            Assert.False(File.ReadAllText(kafka).StartsWith("---"), "watch must not add front matter");
        }
        finally
        {
            watch.Kill(entireProcessTree: true);
            await watch.WaitForExitAsync();
            Directory.Delete(container, recursive: true);
        }
    }

    private static async Task Eventually(string what, Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < TimeSpan.FromSeconds(30))
        {
            try
            {
                if (condition())
                    return;
            }
            catch (IOException)
            {
                // The index can be mid-write; try again.
            }

            await Task.Delay(200);
        }

        Assert.Fail($"Timed out waiting for: {what}");
    }

    private static CorpusPathFindResult Corpus(string root) => new()
    {
        Root = root,
        CorpusDir = new CorpusDirectory { Exists = true, Path = Path.Combine(root, Constants.CorpusDirName) },
        IndexDir = new CorpusDirectory { Exists = true, Path = Path.Combine(root, Constants.CorpusDirName, Constants.IndexDirName) },
        CacheDir = new CorpusDirectory { Exists = true, Path = Path.Combine(root, Constants.CorpusDirName, Constants.CacheDirName) }
    };
}

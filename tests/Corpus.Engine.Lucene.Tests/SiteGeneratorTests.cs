using Corpus.Core;
using Corpus.Core.Health;
using Corpus.Core.Indexing;
using Corpus.Core.IO;
using Corpus.Core.Site;

namespace Corpus.Engine.Lucene.Tests;

/// <summary>`corpus site` output on a real corpus and index.</summary>
public sealed class SiteGeneratorTests : IDisposable
{
    private readonly string _container = Path.Combine(Path.GetTempPath(), "corpus-site-tests", Guid.NewGuid().ToString("N"));
    private readonly FileSystem _fileSystem = new();
    private readonly MarkdownParser _parser = new();
    private readonly LuceneEngine _engine;
    private readonly CorpusPathFindResult _corpus;

    public SiteGeneratorTests()
    {
        var root = Path.Combine(_container, "notes");
        new CorpusInitializer().Initialize(Path.Combine(root, Constants.CorpusDirName));
        _corpus = _fileSystem.FindCorpusRoot(root)!;
        _engine = new LuceneEngine(_fileSystem);

        Write("architecture/Event Sourcing.md",
            "---\ntags: [Architecture, Event Sourcing]\naliases: [ES]\n---\n# Event Sourcing\n\n" +
            "Replay the stream. Read models come from [[read-models|projections]]; snapshots are [[#Snapshots|below]].\n\n" +
            "![diagram](img/stream.svg)\n\n## Snapshots\n\nSee [the CQRS note](cqrs.md#top) and [site](https://example.com).\n\n" +
            "```\n[[not-a-link]]\n```\n\n<mark>raw html</mark>\n");
        Write("architecture/cqrs.md",
            "---\ntags: [architecture]\n---\n# CQRS\n\nUses [[read-models]], [[ES|event sourcing]], [[Event Sourcing#snapshots]], " +
            "[[Event Sourcing#nope]], [[index]], and [[missing-note]].\n");
        Write("architecture/read-models.md", "# Read Models\n\nBuilt from [[Event Sourcing]] events.\n");
        Write("work/index.md", "# Work Index\n");
        Write("home/index.md", "# Home Index\n");
        Write("scratch.md", "no heading\n");
        Index();
    }

    public void Dispose()
    {
        if (Directory.Exists(_container))
            Directory.Delete(_container, recursive: true);
    }

    [Fact]
    public void WritesAPagePerNote_PlusIndexTagsHealthAndStyles()
    {
        var result = Generate();

        Assert.Equal(6, result.NotePageCount);
        Assert.Equal(2, result.TagPageCount);
        Assert.Equal(
        [
            "health.html", "index.html",
            "notes/architecture/Event Sourcing.html", "notes/architecture/cqrs.html", "notes/architecture/read-models.html",
            "notes/home/index.html", "notes/scratch.html", "notes/work/index.html",
            "style.css", "tags/architecture.html", "tags/event-sourcing.html", "tags/index.html"
        ], SiteFiles());
        Assert.Equal(Path.Combine(SiteDir, "index.html"), result.IndexPage);
    }

    [Fact]
    public void WikiLinks_ResolveToRelativePagesAndHeadingIds()
    {
        Generate();
        var cqrs = Page("notes/architecture/cqrs.html");

        Assert.Contains("<a class=\"wikilink\" href=\"read-models.html\">read-models</a>", cqrs);
        Assert.Contains("<a class=\"wikilink\" href=\"Event%20Sourcing.html\">event sourcing</a>", cqrs);
        Assert.Contains("<a class=\"wikilink\" href=\"Event%20Sourcing.html#snapshots\">Event Sourcing › snapshots</a>", cqrs);
        Assert.Contains("<a class=\"wikilink missing-heading\" href=\"Event%20Sourcing.html\" title=\"No heading &quot;nope&quot; in Event Sourcing\">", cqrs);
        Assert.Contains("<span class=\"wikilink ambiguous\" title=\"Matches more than one note: home/index.md, work/index.md\">index</span>", cqrs);
        Assert.Contains("<span class=\"wikilink broken\" title=\"No note matches &quot;missing-note&quot;\">missing-note</span>", cqrs);

        var es = Page("notes/architecture/Event Sourcing.html");
        Assert.Contains("<a class=\"wikilink\" href=\"read-models.html\">projections</a>", es);
        Assert.Contains("<a class=\"wikilink\" href=\"#snapshots\">below</a>", es);
        Assert.Contains("<h2 id=\"snapshots\">", es);
    }

    [Fact]
    public void Markdown_RendersFaithfully_CodeStaysText()
    {
        Generate();
        var es = Page("notes/architecture/Event Sourcing.html");

        Assert.Contains("[[not-a-link]]", es);
        Assert.DoesNotContain("not-a-link.html", es);
        Assert.Contains("<mark>raw html</mark>", es); // personal site: notes render as written
        Assert.DoesNotContain("aliases:", es);         // front matter isn't shown
    }

    [Fact]
    public void OrdinaryLinks_PointAtNotePagesOrBackAtCorpusFiles()
    {
        Generate();
        var es = Page("notes/architecture/Event Sourcing.html");

        Assert.Contains("<a href=\"cqrs.html#top\">the CQRS note</a>", es);
        Assert.Contains("<img src=\"../../../../architecture/img/stream.svg\" alt=\"diagram\" />", es);
        Assert.Contains("<a href=\"https://example.com\">site</a>", es);
        // The image URL really leads to the corpus file.
        var imageFromPage = Path.GetFullPath(Path.Combine(SiteDir, "notes", "architecture", "../../../../architecture/img/stream.svg"));
        Assert.Equal(Path.Combine(_corpus.Root, "architecture", "img", "stream.svg"), imageFromPage);
    }

    [Fact]
    public void NotePage_ShowsBacklinksRelatedTagsAndSource()
    {
        Generate();
        var es = Page("notes/architecture/Event Sourcing.html");
        var aside = es[es.IndexOf("<aside", StringComparison.Ordinal)..];

        Assert.Contains("<a href=\"cqrs.html\">CQRS</a> <code>[[ES|event sourcing]]</code> <code>[[Event Sourcing#nope]]</code> <code>[[Event Sourcing#snapshots]]</code>", aside);
        Assert.Contains("<a href=\"read-models.html\">Read Models</a> <code>[[Event Sourcing]]</code>", aside);
        Assert.Contains("<h2>Related</h2>", aside);
        Assert.Contains("<a class=\"tag\" href=\"../../tags/architecture.html\">architecture</a>", aside);
        Assert.Contains("<a href=\"../../../../architecture/Event%20Sourcing.md\">architecture/Event Sourcing.md</a>", aside);
        Assert.Contains("<title>Event Sourcing · Corpus</title>", es);
        Assert.Contains("<link rel=\"stylesheet\" href=\"../../style.css\">", es);
    }

    [Fact]
    public void UntitledNote_IsNamedByPath()
    {
        Generate();

        Assert.Contains("<h1 class=\"untitled\">scratch.md</h1>", Page("notes/scratch.html"));
        Assert.Contains(">scratch.md</a>", Page("health.html"));
    }

    [Fact]
    public void IndexTagsAndHealthPages_ListTheRightNotes()
    {
        Generate();

        var index = Page("index.html");
        Assert.Contains("6 notes", index);
        Assert.Contains("<h3 class=\"folder\">architecture/</h3>", index);
        Assert.Contains("<a href=\"notes/architecture/Event%20Sourcing.html\">Event Sourcing</a>", index);
        Assert.Contains("2 link problems", index);

        var tag = Page("tags/architecture.html");
        Assert.Contains("2 notes", tag);
        Assert.Contains("<a href=\"../notes/architecture/cqrs.html\">CQRS</a>", tag);

        var health = Page("health.html");
        Assert.Contains("The index is up to date.", health);
        Assert.Contains("<code>[[missing-note]]</code>", health);
        Assert.Contains("<code>[[index]]</code> matches", health);
    }

    [Fact]
    public void Regenerating_RemovesPagesForDeletedNotes_AndIsDeterministic()
    {
        Generate();
        var first = SiteFiles().ToDictionary(f => f, Page);

        Generate();
        Assert.Equal(first, SiteFiles().ToDictionary(f => f, Page));

        File.Delete(Path.Combine(_corpus.Root, "scratch.md"));
        Index();
        Generate();
        Assert.DoesNotContain("notes/scratch.html", SiteFiles());
    }

    [Fact]
    public void Regenerating_UpdatesInPlace_RemovingStaleFilesAndEmptyFolders()
    {
        Generate();
        var stray = Path.Combine(SiteDir, "notes", "old", "deep", "gone.html");
        Directory.CreateDirectory(Path.GetDirectoryName(stray)!);
        File.WriteAllText(stray, "stale");
        var cqrsPage = Path.Combine(SiteDir, "notes", "architecture", "cqrs.html");
        var marker = Path.Combine(SiteDir, "notes", "architecture");

        File.Delete(Path.Combine(_corpus.Root, "work", "index.md"));
        Index();
        Generate();

        Assert.False(Directory.Exists(Path.Combine(SiteDir, "notes", "old")));
        Assert.False(Directory.Exists(Path.Combine(SiteDir, "notes", "work")));
        Assert.True(Directory.Exists(marker));
        Assert.True(File.Exists(cqrsPage));
        Assert.DoesNotContain(SiteFiles(), f => f.EndsWith(".tmp", StringComparison.Ordinal));
    }

    [Fact]
    public void NoteRenamedOnlyInCase_GetsAPageWithItsNewName()
    {
        Generate();
        var oldPath = Path.Combine(_corpus.Root, "scratch.md");
        var temp = Path.Combine(_corpus.Root, "temp.md");
        File.Move(oldPath, temp); // two steps, so case-insensitive file systems rename too
        File.Move(temp, Path.Combine(_corpus.Root, "Scratch.md"));
        Index();

        Generate();

        Assert.Contains("notes/Scratch.html", SiteFiles());
        Assert.DoesNotContain("notes/scratch.html", SiteFiles());
    }

    [Fact]
    public void NoteDeletedAfterIndexing_HasNoPage_AndLinksToItAreMarked()
    {
        File.Delete(Path.Combine(_corpus.Root, "architecture", "read-models.md"));

        var result = Generate();

        Assert.Equal(["architecture/read-models.md"], result.MissingNotes);
        Assert.DoesNotContain("notes/architecture/read-models.html", SiteFiles());
        Assert.Contains("read-models.md was deleted since the last `corpus index`", Page("notes/architecture/cqrs.html"));
    }

    [Fact]
    public void LeavesNotesUntouched()
    {
        var path = Path.Combine(_corpus.Root, "scratch.md");
        var before = (File.ReadAllText(path), File.GetLastWriteTimeUtc(path));

        Generate();

        Assert.Equal(before, (File.ReadAllText(path), File.GetLastWriteTimeUtc(path)));
    }

    private string SiteDir => SiteGenerator.OutputPath(_fileSystem, _corpus);

    private SiteResult Generate()
    {
        var health = new CorpusHealth(_fileSystem, _engine, _parser).Inspect(_corpus, readNotes: true);
        return new SiteGenerator(_fileSystem, _engine, _parser).Generate(_corpus, health.Graph!, health);
    }

    private List<string> SiteFiles() =>
        Directory.GetFiles(SiteDir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(SiteDir, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    private string Page(string relativePath) => File.ReadAllText(Path.Combine(SiteDir, relativePath));

    private void Index() =>
        new CorpusIndexer(_fileSystem, _engine, _parser).Run(_corpus, force: false, writeFrontMatter: false);

    private void Write(string relativePath, string markdown)
    {
        var fullPath = Path.Combine(_corpus.Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, markdown);
    }
}

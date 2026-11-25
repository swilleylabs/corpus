using Corpus.Core;
using Corpus.Core.Health;
using Corpus.Core.Indexing;
using Corpus.Core.IO;

namespace Corpus.Engine.Lucene.Tests;

/// <summary>The checks behind `corpus doctor`, `corpus stats`, and corpus_info, on a real corpus and index.</summary>
public sealed class CorpusHealthTests : IDisposable
{
    private readonly string _container = Path.Combine(Path.GetTempPath(), "corpus-health-tests", Guid.NewGuid().ToString("N"));
    private readonly FileSystem _fileSystem = new();
    private readonly MarkdownParser _parser = new();
    private readonly LuceneEngine _engine;
    private readonly CorpusPathFindResult _corpus;

    public CorpusHealthTests()
    {
        var root = Path.Combine(_container, "notes");
        new CorpusInitializer().Initialize(Path.Combine(root, Constants.CorpusDirName));
        _corpus = _fileSystem.FindCorpusRoot(root)!;
        _engine = new LuceneEngine(_fileSystem);
    }

    public void Dispose()
    {
        if (Directory.Exists(_container))
            Directory.Delete(_container, recursive: true);
    }

    [Fact]
    public void NotIndexed_ReportsNoGraph_AndEveryNoteAsNotIndexed()
    {
        Write("a.md", "# A");

        var report = Inspect();

        Assert.False(report.Index.Exists);
        Assert.False(report.Index.UpToDate);
        Assert.Equal(["a.md"], report.Index.NotIndexed);
        Assert.Null(report.Graph);
        Assert.Empty(report.Orphans);
        Assert.Equal(["a.md"], report.NotesOnDisk);
    }

    [Fact]
    public void HealthyCorpus_HasNothingToReport()
    {
        Write("a.md", "---\ntags: []\n---\n# A\n\n[[b]]");
        Write("b.md", "---\ntags: []\n---\n# B\n\n[[a]]");
        Index();

        var report = Inspect();

        Assert.True(report.Index.UpToDate);
        Assert.NotNull(report.Index.IndexedAtUtc);
        Assert.Empty(report.BrokenLinks);
        Assert.Empty(report.AmbiguousLinks);
        Assert.Empty(report.Orphans);
        Assert.Empty(report.Notes!.Untitled);
        Assert.Empty(report.Notes.WithoutFrontMatter);
        Assert.Equal(2, report.ResolvedLinkCount);
    }

    [Fact]
    public void ReportsLinkProblemsAndOrphans()
    {
        Write("a.md", "# A\n\n[[missing]] [[index]] [[b]]");
        Write("b.md", "# B");
        Write(Path.Combine("work", "index.md"), "# Work");
        Write(Path.Combine("home", "index.md"), "# Home");
        Write("lonely.md", "# Lonely");
        Index();

        var report = Inspect();

        Assert.Equal("[[missing]]", Assert.Single(report.BrokenLinks).Raw);
        Assert.Equal(["home/index.md", "work/index.md"], Assert.Single(report.AmbiguousLinks).Candidates);
        Assert.Equal(1, report.ResolvedLinkCount);
        Assert.Equal(["home/index.md", "lonely.md", "work/index.md"], report.Orphans);
    }

    [Fact]
    public void ReportsChangedNewAndDeletedNotes()
    {
        Write("a.md", "# A");
        var deleted = Write("deleted.md", "# Deleted");
        Index();
        var graphTime = File.GetLastWriteTimeUtc(Path.Combine(_corpus.IndexDir.Path, Constants.GraphFileName));
        File.SetLastWriteTimeUtc(Write("a.md", "# A\n\nEdited."), graphTime.AddMinutes(1));
        Write("new.md", "# New");
        File.Delete(deleted);

        var index = Inspect().Index;

        Assert.False(index.UpToDate);
        Assert.Equal(["a.md"], index.Changed);
        Assert.Equal(["new.md"], index.NotIndexed);
        Assert.Equal(["deleted.md"], index.MissingFromDisk);
    }

    [Fact]
    public void OldIndexFormat_NeedsRebuild_IsNotUpToDate()
    {
        Write("a.md", "# A");
        Index();
        File.WriteAllText(Path.Combine(_corpus.IndexDir.Path, "format.txt"), "corpus-lucene-1");

        var index = Inspect().Index;

        Assert.True(index.NeedsRebuild);
        Assert.False(index.UpToDate);
    }

    [Fact]
    public void MostLinked_CountsLinkingNotes_TopFive()
    {
        Write("hub.md", "# Hub");
        Write("second.md", "# Second");
        for (var i = 0; i < 6; i++)
            Write($"n{i}.md", $"# N{i}\n\n[[hub]] [[hub#x]]" + (i < 2 ? " [[second]]" : ""));
        Index();

        var mostLinked = Inspect().MostLinked;

        Assert.Equal(("hub.md", "Hub", 6), (mostLinked[0].Path, mostLinked[0].Title, mostLinked[0].BacklinkCount));
        Assert.Equal(("second.md", 2), (mostLinked[1].Path, mostLinked[1].BacklinkCount));
        Assert.Equal(2, mostLinked.Count);
    }

    [Fact]
    public void NoteFacts_WordsFoldersTagsTitlesAndFrontMatter()
    {
        Write("a.md", "---\ntags: [Architecture, dotnet]\n---\n# Event Sourcing\n\nStore every change.");
        Write(Path.Combine("work", "b.md"), "---\ntags: [architecture]\n---\n# B\n\nOne two.");
        Write(Path.Combine("work", "deep", "c.md"), "no heading here");

        var notes = Inspect().Notes!;

        Assert.Equal(2 + 3 + 1 + 2 + 3, notes.WordCount);
        Assert.Equal(2, notes.FolderCount); // work, work/deep
        Assert.Equal([("architecture", 2), ("dotnet", 1)], notes.Tags.Select(t => (t.Tag, t.Count)));
        Assert.Equal(["work/deep/c.md"], notes.Untitled);
        Assert.Equal(["work/deep/c.md"], notes.WithoutFrontMatter);
    }

    [Fact]
    public void WithoutReadingNotes_SkipsNoteFacts()
    {
        Write("a.md", "# A");
        Index();

        Assert.Null(new CorpusHealth(_fileSystem, _engine, _parser).Inspect(_corpus, readNotes: false).Notes);
    }

    private HealthReport Inspect() => new CorpusHealth(_fileSystem, _engine, _parser).Inspect(_corpus, readNotes: true);

    private void Index() =>
        new CorpusIndexer(_fileSystem, _engine, _parser).Run(_corpus, force: false, writeFrontMatter: false);

    private string Write(string relativePath, string markdown)
    {
        var fullPath = Path.Combine(_corpus.Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, markdown);
        return fullPath;
    }
}

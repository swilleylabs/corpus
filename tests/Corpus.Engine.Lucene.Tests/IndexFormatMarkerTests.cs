using Corpus.Core;
using Corpus.Core.IO;
using Lucene.Net.Index;
using Lucene.Net.Store;

namespace Corpus.Engine.Lucene.Tests;

/// <summary>
/// An index that exists must always have its format marker, or a reader that looks at
/// the wrong moment takes a brand-new index for an old format (seen on CI under `watch`).
/// </summary>
public sealed class IndexFormatMarkerTests : IDisposable
{
    private readonly string _indexPath = Path.Combine(Path.GetTempPath(), "corpus-marker-tests", Guid.NewGuid().ToString("N"), "index");
    private readonly MarkdownParser _parser = new();

    public void Dispose()
    {
        var container = Path.GetDirectoryName(_indexPath)!;
        if (System.IO.Directory.Exists(container))
            System.IO.Directory.Delete(container, recursive: true);
    }

    [Fact]
    public void FirstIndex_WritesTheMarkerBeforeTheIndexExists()
    {
        var spy = new MarkerSpyFileSystem(_indexPath);
        var engine = new LuceneEngine(spy);

        engine.Index(Doc("a.md", "# A"), _indexPath, "");

        Assert.Equal([false], spy.IndexExistedAtMarkerWrites);
        Assert.False(engine.NeedsRebuild(_indexPath));
    }

    [Fact]
    public void LaterIndexing_DoesNotRewriteTheMarker()
    {
        var spy = new MarkerSpyFileSystem(_indexPath);
        var engine = new LuceneEngine(spy);

        engine.Index(Doc("a.md", "# A"), _indexPath, "");
        engine.Index(Doc("b.md", "# B"), _indexPath, "");

        Assert.Single(spy.IndexExistedAtMarkerWrites);
    }

    [Fact]
    public void IndexingIntoAnOldFormatIndex_IsRefused_AndKeepsTheOldMarker()
    {
        var engine = new LuceneEngine(new FileSystem());
        engine.Index(Doc("a.md", "# A"), _indexPath, "");
        var markerPath = Path.Combine(_indexPath, LuceneEngine.FormatFileName);
        File.WriteAllText(markerPath, "corpus-lucene-1");

        Assert.Throws<IndexOutOfDateException>(() => engine.Index(Doc("b.md", "# B"), _indexPath, ""));

        Assert.Equal("corpus-lucene-1", File.ReadAllText(markerPath));
        Assert.True(engine.NeedsRebuild(_indexPath));
    }

    [Fact]
    public void IndexingIntoAMissingFolder_CreatesIt()
    {
        var engine = new LuceneEngine(new FileSystem());

        Assert.True(engine.Index(Doc("a.md", "# A\n\nActors."), _indexPath, ""));
        Assert.Single(engine.Search(new SearchQuery("actors"), _indexPath));
    }

    private CorpusDocument Doc(string path, string markdown) => new(path, new CorpusDocumentContent(markdown, _parser));

    /// <summary>The real file system, recording whether the Lucene index existed each time the marker was written.</summary>
    private sealed class MarkerSpyFileSystem(string indexPath) : IFileSystem
    {
        private readonly FileSystem _inner = new();

        public List<bool> IndexExistedAtMarkerWrites { get; } = [];

        public void WriteAllTextAtomic(string filePath, string content)
        {
            if (Path.GetFileName(filePath) == LuceneEngine.FormatFileName)
            {
                using var dir = FSDirectory.Open(indexPath);
                IndexExistedAtMarkerWrites.Add(DirectoryReader.IndexExists(dir));
            }

            _inner.WriteAllTextAtomic(filePath, content);
        }

        public CorpusPathFindResult? FindCorpusRoot(string startPath) => _inner.FindCorpusRoot(startPath);
        public string GetCurrentDirectory() => _inner.GetCurrentDirectory();
        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);
        public bool FileExists(string path) => _inner.FileExists(path);
        public string ReadAllText(string filePath) => _inner.ReadAllText(filePath);
        public string[] ReadAllLines(string filePath) => _inner.ReadAllLines(filePath);
        public void WriteAllText(string filePath, string content) => _inner.WriteAllText(filePath, content);
        public void WriteAllLines(string filePath, IEnumerable<string> contents) => _inner.WriteAllLines(filePath, contents);
        public void DeleteFile(string filePath) => _inner.DeleteFile(filePath);
        public void CreateDirectory(string path) => _inner.CreateDirectory(path);
        public void DeleteDirectory(string path, bool recursive) => _inner.DeleteDirectory(path, recursive);
        public IEnumerable<string> EnumerateFiles(string path, string pattern, SearchOption option) => _inner.EnumerateFiles(path, pattern, option);
        public string PathCombine(params string[] paths) => _inner.PathCombine(paths);
        public string GetRelativePath(string relativeTo, string path) => _inner.GetRelativePath(relativeTo, path);
        public DateTime GetCreationTime(string filePath) => _inner.GetCreationTime(filePath);
        public DateTime GetLastWriteTimeUtc(string filePath) => _inner.GetLastWriteTimeUtc(filePath);
        public string GetSha256Hash(string content) => _inner.GetSha256Hash(content);
    }
}

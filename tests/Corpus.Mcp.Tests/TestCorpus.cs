using Corpus.Core;
using Corpus.Core.IO;
using Corpus.Core.Links;
using Corpus.Engine.Lucene;

namespace Corpus.Mcp.Tests;

/// <summary>A real corpus in a temp folder, indexed the same way `corpus index` does it.</summary>
public sealed class TestCorpus : IDisposable
{
    private readonly MarkdownParser _parser = new();

    // The corpus sits one level inside its own folder so tests can put files
    // just outside the corpus root and still have Dispose clean them up.
    private readonly string _container = Path.Combine(Path.GetTempPath(), "corpus-mcp-tests", Guid.NewGuid().ToString("N"));

    public TestCorpus()
    {
        Root = Path.Combine(_container, "notes");
        new CorpusInitializer().Initialize(Path.Combine(Root, Constants.CorpusDirName));
        Corpus = FileSystem.FindCorpusRoot(Root)!;
    }

    public string Root { get; }
    public FileSystem FileSystem { get; } = new();
    public CorpusPathFindResult Corpus { get; }
    public string GraphPath => Path.Combine(Corpus.IndexDir.Path, Constants.GraphFileName);

    public TestCorpus Write(string relativePath, string markdown)
    {
        var fullPath = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, markdown);
        return this;
    }

    public TestCorpus Index()
    {
        var engine = new LuceneEngine(FileSystem);
        var documents = Directory.EnumerateFiles(Root, "*.md", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}{Constants.CorpusDirName}{Path.DirectorySeparatorChar}"))
            .Select(f => new CorpusDocument(
                Path.GetRelativePath(Root, f),
                new CorpusDocumentContent(File.ReadAllText(f), _parser)))
            .ToList();

        foreach (var document in documents)
            engine.Index(document, Corpus.IndexDir.Path, FileSystem.GetSha256Hash(document.Content.Value));

        new LinkGraphStore(FileSystem).Save(LinkGraphBuilder.Build(documents), Corpus.IndexDir.Path);
        return this;
    }

    public CorpusTools Tools() => new(Corpus, new LuceneEngine(FileSystem), FileSystem, _parser);

    /// <summary>Sample notes: links, an alias, tags, a folder, a broken and an ambiguous link.</summary>
    public static TestCorpus Sample() => new TestCorpus()
        .Write("Event Sourcing.md", "# Event Sourcing\n\nStore events, not state. See [[cqrs]].\n")
        .Write("orleans.md", "---\naliases: [Actors]\ntags: [dotnet, actors]\n---\n# Orleans\n\nVirtual actors on [[event-sourcing#replay]] and [[missing]].\n")
        .Write("work/cqrs.md", "# CQRS\n\nPairs with [[Event Sourcing|ES]], [[actors]] and [[index]].\n")
        .Write("work/index.md", "# Work Index\n")
        .Write("home/index.md", "# Home Index\n")
        .Index();

    public void Dispose()
    {
        if (Directory.Exists(_container))
            Directory.Delete(_container, recursive: true);
    }
}

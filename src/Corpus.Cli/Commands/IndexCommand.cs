using System.Diagnostics;
using Corpus.Core;
using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Cli.Commands;

public class IndexCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusEngine engine,
    IMarkdownParser markdownParser) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("index", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        try
        {
            var findResult = fileSystem.FindCorpusRoot(fileSystem.GetCurrentDirectory());
            if (findResult is null)
            {
                console.WriteLineError("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }
            
            console.WriteLine($"Rebuilding corpus in {findResult.Root}");
            var stopwatch = Stopwatch.StartNew();
            
            var force = args.Last().EndsWith("--force");
            if (!force && engine.NeedsRebuild(findResult.IndexDir.Path))
            {
                console.WriteLineInfo("The search index was built by an older version of Corpus. Rebuilding it.");
                force = true;
            }

            if (force)
            {
                fileSystem.DeleteDirectory(findResult.IndexDir.Path, true);
                fileSystem.CreateDirectory(findResult.IndexDir.Path);   
            }

            var markdownFiles = NoteFiles.Find(fileSystem, findResult.Root);
            var indexedFileCount = 0;
            var allDocuments = new List<CorpusDocument>(markdownFiles.Count);

            foreach (var filePath in markdownFiles)
            {
                var fullPath = fileSystem.PathCombine(findResult.Root, filePath);
                var markdown = fileSystem.ReadAllText(fullPath);
                
                var content = new CorpusDocumentContent(markdown, markdownParser);
                var document = new CorpusDocument(filePath, content);
                if (document.Content.FrontMatter is null)
                {
                    document = UpdateDocument(fullPath, filePath, markdown);
                }

                var hash = force 
                    ? string.Empty 
                    : fileSystem.GetSha256Hash(document.Content.Value);
                
                var indexed = engine.Index(document, findResult.IndexDir.Path, hash);
                if (indexed)
                    indexedFileCount++;

                allDocuments.Add(document);
            }

            // Every note on disk was passed above, including unchanged ones, so anything
            // else in the index was deleted or renamed since the last run.
            var removedFileCount = engine.RemoveMissing(markdownFiles, findResult.IndexDir.Path);

            // The graph is rebuilt from every note, not just changed ones:
            // a new note can fix links in notes that did not change.
            var graph = LinkGraphBuilder.Build(allDocuments);
            new LinkGraphStore(fileSystem).Save(graph, findResult.IndexDir.Path);

            console.WriteLineSuccess($"Indexed corpus in {stopwatch.ElapsedMilliseconds}ms");
            console.WriteLine($"  files: {indexedFileCount}");
            if (removedFileCount > 0)
                console.WriteLine($"  removed: {removedFileCount}");
            console.WriteLine($"  index: {findResult.IndexDir.Path}");
            ReportLinks(graph);

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Index failed: {ex.Message}");
            return 1;
        }
    }

    private void ReportLinks(LinkGraph graph)
    {
        var problems = graph.Links.Where(l => l.Status != LinkStatus.Resolved).ToList();
        var resolved = graph.Links.Count - problems.Count;
        var broken = problems.Count(l => l.Status == LinkStatus.Broken);
        var ambiguous = problems.Count - broken;

        console.WriteLine($"  links: {resolved} resolved, {broken} broken, {ambiguous} ambiguous");

        const int maxShown = 10;
        foreach (var link in problems.Take(maxShown))
        {
            console.WriteLineWarning(link.Status == LinkStatus.Broken
                ? $"{link.Source}: {link.Raw} not found"
                : $"{link.Source}: {link.Raw} is ambiguous ({string.Join(", ", link.Candidates)})");
        }

        if (problems.Count > maxShown)
            console.WriteLine($"  ...and {problems.Count - maxShown} more. Run `corpus links <note>` for details.");
    }

    // Writes front matter to the file on disk, but keeps the document keyed by
    // its corpus-relative path like every other indexed document.
    private CorpusDocument UpdateDocument(string fullPath, string relativePath, string markdown)
    {
        var meta = new DocumentMeta
        {
            CreatedAt = fileSystem.GetCreationTime(fullPath)
        };
        var fullMarkdown = markdownParser.Serialize(meta, markdown);
        var document = new CorpusDocument(relativePath, new CorpusDocumentContent(fullMarkdown, markdownParser));

        fileSystem.WriteAllText(fullPath, document.Content.Value);
        return document;
    }
}

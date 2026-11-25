using System.Diagnostics;
using Corpus.Core;
using Corpus.Core.IO;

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
            if (force)
            {
                fileSystem.DeleteDirectory(findResult.IndexDir.Path, true);
                fileSystem.CreateDirectory(findResult.IndexDir.Path);   
            }

            var markdownFiles = FindMarkdownFiles(findResult.Root);
            var indexedFileCount = 0;
            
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
            }

            console.WriteLineSuccess($"Indexed corpus in {stopwatch.ElapsedMilliseconds}ms");
            console.WriteLine($"  files: {indexedFileCount}");
            console.WriteLine($"  index: {findResult.IndexDir.Path}");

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

    private List<string> FindMarkdownFiles(string root)
    {
        var results = new List<string>();

        foreach (var file in fileSystem.EnumerateFiles(root, "*.md", SearchOption.AllDirectories))
        {
            if (IsIgnored(file))
                continue;

            // Store paths relative to corpus root
            results.Add(fileSystem.GetRelativePath(root, file));
        }

        return results;
    }

    private static bool IsIgnored(string path)
    {
        // Very explicit ignores
        return path.Contains($"{Path.DirectorySeparatorChar}.corpus{Path.DirectorySeparatorChar}")
            || path.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}");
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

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

            // idempotent - improve later
            console.WriteLine($"Rebuilding corpus in {findResult.Root}");

            var stopwatch = Stopwatch.StartNew();
            fileSystem.DeleteDirectory(findResult.IndexDir.Path, true);
            fileSystem.CreateDirectory(findResult.IndexDir.Path);

            var markdownFiles = FindMarkdownFiles(findResult.Root);
            foreach (var filePath in markdownFiles)
            {
                var fullPath = fileSystem.PathCombine(findResult.Root, filePath);
                var markdown = fileSystem.ReadAllText(fullPath);
                var content = new CorpusDocumentContent(markdown, markdownParser);
                var document = new CorpusDocument(filePath, content);
                engine.Index(document, findResult.IndexDir.Path);
            }

            console.WriteLineSuccess($"Indexed corpus in {stopwatch.ElapsedMilliseconds}ms");
            console.WriteLine($"  files: {markdownFiles.Count}");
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
}

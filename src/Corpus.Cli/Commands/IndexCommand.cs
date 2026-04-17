using System.Diagnostics;
using Corpus.Core;

namespace Corpus.Cli.Commands;

public class IndexCommand(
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
            var findResult = CorpusPathFinder.FindCorpusRoot(Directory.GetCurrentDirectory());
            if (findResult is null)
            {
                Console.Error.WriteLine("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }

            // idempotent - improve later
            Console.WriteLine($"Rebuilding corpus in {findResult.Root}");

            var stopwatch = Stopwatch.StartNew();
            Directory.Delete(findResult.IndexDir.Path, true);
            Directory.CreateDirectory(findResult.IndexDir.Path);

            var markdownFiles = FindMarkdownFiles(findResult.Root);
            foreach (var filePath in markdownFiles)
            {
                var fullPath = Path.Combine(findResult.Root, filePath);
                var markdown = File.ReadAllText(fullPath);
                var content = new CorpusDocumentContent(markdown, markdownParser);
                var document = new CorpusDocument(filePath, content);
                engine.Index(document, findResult.IndexDir.Path);
            }

            Console.WriteLine($"Indexed corpus in {stopwatch.ElapsedMilliseconds}ms");
            Console.WriteLine($"  files: {markdownFiles.Count}");
            Console.WriteLine($"  index: {findResult.IndexDir.Path}");

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            Console.Error.WriteLine($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Index failed: {ex.Message}");
            return 1;
        }
    }

    private static List<string> FindMarkdownFiles(string root)
    {
        var results = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories))
        {
            if (IsIgnored(file))
                continue;

            // Store paths relative to corpus root
            results.Add(Path.GetRelativePath(root, file));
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

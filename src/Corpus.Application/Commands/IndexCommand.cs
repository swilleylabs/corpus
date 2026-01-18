using Corpus.Core;

namespace Corpus.Application.Commands;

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
            var root = Directory.GetCurrentDirectory();
            var corpusDir = Path.Combine(root, Constants.CorpusDirName);

            if (!Directory.Exists(corpusDir))
            {
                Console.Error.WriteLine("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }

            var indexDir = Path.Combine(corpusDir, Constants.IndexDirName);
            // idempotent - improve later
            Directory.Delete(indexDir, true);
            Directory.CreateDirectory(indexDir);
            
            var markdownFiles = FindMarkdownFiles(root);
            foreach (var filePath in markdownFiles)
            {
                var markdown = File.ReadAllText(filePath);
                var content = new CorpusDocumentContent(markdown, markdownParser);
                var document = new CorpusDocument(filePath, content);
                engine.Index(document, indexDir);
            }

            Console.WriteLine("Indexed corpus");
            Console.WriteLine($"  files: {markdownFiles.Count}");
            Console.WriteLine($"  index: {indexDir}");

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
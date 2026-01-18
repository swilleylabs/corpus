using Corpus.Core;

namespace Corpus.Application.Commands;

public class SearchCommand(ICorpusEngine engine) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("search", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Missing query.");
            Console.Error.WriteLine("Usage: corpus search \"query\"");
            return 2;
        }

        var query = string.Join(" ", args).Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            Console.Error.WriteLine("Query is empty.");
            return 2;
        }

        try
        {
            var root = Directory.GetCurrentDirectory();
            var corpusDir = Path.Combine(root, Constants.CorpusDirName);

            if (!Directory.Exists(corpusDir))
            {
                Console.Error.WriteLine("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }

            var indexDirPath = Path.Combine(corpusDir, Constants.IndexDirName);
            if (!Directory.Exists(indexDirPath))
            {
                Console.Error.WriteLine("No index found. Run `corpus index` first.");
                return 6;
            }

            var results = engine.Search(new SearchQuery(query), indexDirPath);
            if (results.Count == 0)
            {
                Console.WriteLine("No matches.");
                return 0;
            }

            // Sort by match count desc, then by path asc for determinism
            var ordered = results
                .OrderByDescending(r => r.Score)
                .ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                var r = ordered[i];
                Console.WriteLine($"[{i + 1}] {r.Path} (score: {r.Score})");
            }
            
            var lastSearchPath = Path.Combine(corpusDir, Constants.CacheDirName, "last_search.txt");
            File.WriteAllLines(lastSearchPath, ordered.Select(r => r.Path));

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            Console.Error.WriteLine($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Search failed: {ex.Message}");
            return 1;
        }
    }
}
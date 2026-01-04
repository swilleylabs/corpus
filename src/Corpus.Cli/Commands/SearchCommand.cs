namespace Corpus.Cli.Commands;

public class SearchCommand : ICommand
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

            var indexFilePath = Path.Combine(corpusDir, Constants.IndexDirName, Constants.IndexFileName);
            if (!File.Exists(indexFilePath))
            {
                Console.Error.WriteLine("No index found. Run `corpus index` first.");
                return 6;
            }

            var files = File.ReadAllLines(indexFilePath)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => l.Trim())
                .ToList();

            var results = new List<SearchHitV0>();
            foreach (var relPath in files)
            {
                var fullPath = Path.Combine(root, relPath);

                if (!File.Exists(fullPath))
                    continue; // file moved/deleted since last index

                // Read file (simple and safe). Later we can stream, limit size, etc.
                var content = File.ReadAllText(fullPath);

                var matchCount = CountOccurrences(content, query, StringComparison.OrdinalIgnoreCase);
                if (matchCount <= 0)
                    continue;

                results.Add(new SearchHitV0(relPath, matchCount));
            }

            if (results.Count == 0)
            {
                Console.WriteLine("No matches.");
                return 0;
            }

            // Sort by match count desc, then by path asc for determinism
            var ordered = results
                .OrderByDescending(r => r.MatchCount)
                .ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();

            for (int i = 0; i < ordered.Count; i++)
            {
                var r = ordered[i];
                Console.WriteLine($"[{i + 1}] {r.Path} (matches: {r.MatchCount})");
            }
            
            var lastSearchPath = Path.Combine(corpusDir, Constants.IndexDirName, "last_search.txt");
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
    
    private sealed record SearchHitV0(string Path, int MatchCount);

    private static int CountOccurrences(string haystack, string needle, StringComparison comparison)
    {
        if (needle.Length == 0) return 0;

        int count = 0;
        int index = 0;

        while (true)
        {
            index = haystack.IndexOf(needle, index, comparison);
            if (index < 0) break;

            count++;
            index += needle.Length;
        }

        return count;
    }
}
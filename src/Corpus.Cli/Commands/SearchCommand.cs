using Corpus.Core;
using Corpus.Core.IO;
using Corpus.Core.Links;
using Corpus.Core.Search;

namespace Corpus.Cli.Commands;

public class SearchCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusEngine engine) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("search", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        if (args.Length == 0)
        {
            console.WriteLineError("Missing query.");
            console.WriteLineError("Usage: corpus search \"query\" [--explain]");
            return 2;
        }

        var queryArgs = args.Skip(1).ToList();
        var explain = queryArgs.RemoveAll(a => a == "--explain") > 0;
        var query = string.Join(" ", queryArgs).Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            console.WriteLineError("Query is empty.");
            return 2;
        }

        try
        {
            var findResult = fileSystem.FindCorpusRoot(fileSystem.GetCurrentDirectory());
            if (findResult is null)
            {
                console.WriteLineError("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }

            if (!fileSystem.DirectoryExists(findResult.IndexDir.Path))
            {
                console.WriteLineError($"No index found. Run `corpus index` first.");
                return 6;
            }

            var results = engine.Search(new SearchQuery(query), findResult.IndexDir.Path);
            if (results.Count == 0)
            {
                console.WriteLine("No matches.");
                return 0;
            }

            // Text relevance boosted by backlinks; a missing or old graph means text-only ranking.
            var graph = new LinkGraphStore(fileSystem).Load(findResult.IndexDir.Path);
            var ordered = SearchRanker.Rank(results, graph).Take(5).ToList();

            if (ordered.Any(r => r.Hit.Fuzzy))
            {
                console.WriteLine("No exact matches — showing close matches (allowing for typos):");
                console.WriteLine("");
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                var r = ordered[i];
                var backlinks = r.BacklinkCount switch
                {
                    0 => "",
                    1 => " · 1 backlink",
                    var n => $" · {n} backlinks"
                };

                console.WriteLine($"[{i + 1}] {r.Hit.Title}  ({r.Score:F2}{backlinks})");
                console.WriteLine($"    {r.Path}");
                if (explain)
                    console.WriteLine($"    {r.Explain()}");
                console.WriteLine($"    {FormatSnippetForConsole(r.Hit.Snippet)}");
                console.WriteLine("");
            }

            console.WriteLine($"─── {ordered.Count} result(s) — use `corpus open <n>` to open ───");


            var lastSearchPath = fileSystem.PathCombine(findResult.CacheDir.Path, Constants.LastSearchFileName);
            fileSystem.WriteAllLines(lastSearchPath, ordered.Select(r => r.Path));

            return 0;
        }
        catch (IndexOutOfDateException ex)
        {
            console.WriteLineError(ex.Message);
            return 6;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Search failed: {ex.Message}");
            return 1;
        }
    }

    private static string FormatSnippetForConsole(string snippet)
    {
        if (string.IsNullOrWhiteSpace(snippet)) return "(no preview)";

        // Convert HTML highlight tags to plain markers for CLI
        snippet = snippet.Replace("<b>", "[").Replace("</b>", "]");

        // Collapse newlines/tabs/multiple spaces
        snippet = System.Text.RegularExpressions.Regex.Replace(snippet, @"\s+", " ").Trim();

        // Keep it short for readability
        const int max = 140;
        return snippet.Length > max ? snippet[..max] + "..." : snippet;
    }
}

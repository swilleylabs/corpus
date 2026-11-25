using System.Diagnostics;
using Corpus.Core;
using Corpus.Core.Indexing;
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
            if (!force && engine.NeedsRebuild(findResult.IndexDir.Path))
            {
                console.WriteLineInfo("The search index was built by an older version of Corpus. Rebuilding it.");
                force = true;
            }

            var result = new CorpusIndexer(fileSystem, engine, markdownParser)
                .Run(findResult, force, writeFrontMatter: true);

            console.WriteLineSuccess($"Indexed corpus in {stopwatch.ElapsedMilliseconds}ms");
            console.WriteLine($"  files: {result.Indexed.Count}");
            if (result.Removed.Count > 0)
                console.WriteLine($"  removed: {result.Removed.Count}");
            console.WriteLine($"  index: {findResult.IndexDir.Path}");
            console.WriteLine($"  {LinkProblemReport.Summary(result.Graph)}");
            LinkProblemReport.WriteWarnings(console, LinkProblemReport.Problems(result.Graph));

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
}

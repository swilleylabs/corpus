using Corpus.Core;
using Corpus.Core.IO;

namespace Corpus.Cli.Commands;

/// <summary>corpus related &lt;note&gt;: notes whose text is most similar to a note.</summary>
public class RelatedCommand(IConsole console, IFileSystem fileSystem, ICorpusEngine engine) : ICommand
{
    private const string Usage = "Usage: corpus related <note | n>";
    private const int MaxResults = 5;

    public bool Use(string command)
    {
        return command.Equals("related", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        try
        {
            var support = new LinkGraphCommandSupport(console, fileSystem);
            var exitCode = support.TryLoad(args, Usage, out var context);
            if (exitCode != 0)
                return exitCode;

            var (corpus, _, note) = context!;
            var related = engine.Related(note.Path, MaxResults, corpus.IndexDir.Path);

            console.WriteLine($"Related to {LinkGraphCommandSupport.Describe(note)}: {related.Count}");
            if (related.Count == 0)
                return 0;

            console.WriteLine("");
            for (var i = 0; i < related.Count; i++)
            {
                var hit = related[i];
                console.WriteLine($"[{i + 1}] {hit.Title}  ({hit.Score:F2})");
                console.WriteLine($"    {hit.Path}");
                console.WriteLine("");
            }

            console.WriteLine($"─── {related.Count} result(s) — use `corpus open <n>` to open ───");
            support.SaveResults(corpus, related.Select(h => h.Path).ToList());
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
            console.WriteLineError($"Related failed: {ex.Message}");
            return 1;
        }
    }
}

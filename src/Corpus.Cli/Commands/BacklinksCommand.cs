using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Cli.Commands;

/// <summary>corpus backlinks &lt;note&gt;: notes that link to a note.</summary>
public class BacklinksCommand(IConsole console, IFileSystem fileSystem) : ICommand
{
    private const string Usage = "Usage: corpus backlinks <note | n>";

    public bool Use(string command)
    {
        return command.Equals("backlinks", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        try
        {
            var support = new LinkGraphCommandSupport(console, fileSystem);
            var exitCode = support.TryLoad(args, Usage, out var context);
            if (exitCode != 0)
                return exitCode;

            var (corpus, graph, note) = context!;

            // One entry per linking note, even if it links here more than once.
            var sources = graph.Backlinks(note.Path)
                .GroupBy(l => l.Source, StringComparer.OrdinalIgnoreCase)
                .Select(g => (Note: graph.FindNote(g.Key), Path: g.Key, Raw: g.Select(l => l.Raw).ToList()))
                .ToList();

            console.WriteLine($"Backlinks to {LinkGraphCommandSupport.Describe(note)}: {sources.Count}");
            if (sources.Count == 0)
                return 0;

            console.WriteLine("");
            for (var i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                console.WriteLine($"[{i + 1}] {source.Note?.Title ?? source.Path}");
                console.WriteLine($"    {source.Path}");
                console.WriteLine($"    {string.Join("  ", source.Raw)}");
                console.WriteLine("");
            }

            console.WriteLine($"─── {sources.Count} result(s) — use `corpus open <n>` to open ───");
            support.SaveResults(corpus, sources.Select(s => s.Path).ToList());
            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Backlinks failed: {ex.Message}");
            return 1;
        }
    }
}

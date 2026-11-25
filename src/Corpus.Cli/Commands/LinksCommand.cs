using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Cli.Commands;

/// <summary>corpus links &lt;note&gt;: a note's outgoing links, with broken and ambiguous ones flagged.</summary>
public class LinksCommand(IConsole console, IFileSystem fileSystem) : ICommand
{
    private const string Usage = "Usage: corpus links <note | n>";

    public bool Use(string command)
    {
        return command.Equals("links", StringComparison.CurrentCultureIgnoreCase);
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
            var outgoing = graph.OutgoingLinks(note.Path);

            // One entry per target note, even if it is linked more than once.
            var targets = outgoing
                .Where(l => l.Status == LinkStatus.Resolved)
                .GroupBy(l => l.Target!, StringComparer.OrdinalIgnoreCase)
                .Select(g => (Note: graph.FindNote(g.Key), Path: g.Key, Raw: g.Select(l => l.Raw).ToList()))
                .ToList();
            var problems = outgoing.Where(l => l.Status != LinkStatus.Resolved).ToList();

            console.WriteLine($"Links from {LinkGraphCommandSupport.Describe(note)}: " +
                              $"{targets.Count} resolved, {problems.Count} unresolved");
            if (outgoing.Count == 0)
                return 0;

            console.WriteLine("");
            for (var i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                console.WriteLine($"[{i + 1}] {target.Note?.Title ?? target.Path}");
                console.WriteLine($"    {target.Path}");
                console.WriteLine($"    {string.Join("  ", target.Raw)}");
                console.WriteLine("");
            }

            foreach (var link in problems)
            {
                console.WriteLine(link.Status == LinkStatus.Broken
                    ? $"  ✗ {link.Raw}  not found"
                    : $"  ? {link.Raw}  ambiguous: {string.Join(", ", link.Candidates)}");
            }

            if (problems.Count > 0)
                console.WriteLine("");

            if (targets.Count > 0)
            {
                console.WriteLine($"─── {targets.Count} result(s) — use `corpus open <n>` to open ───");
                support.SaveResults(corpus, targets.Select(t => t.Path).ToList());
            }

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Links failed: {ex.Message}");
            return 1;
        }
    }
}

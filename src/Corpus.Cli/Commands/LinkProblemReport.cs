using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Cli.Commands;

/// <summary>How `index` and `watch` print link counts and broken or ambiguous links.</summary>
internal static class LinkProblemReport
{
    private const int MaxShown = 10;

    public static IReadOnlyList<GraphLink> Problems(LinkGraph graph) =>
        graph.Links.Where(l => l.Status != LinkStatus.Resolved).ToList();

    public static string Summary(LinkGraph graph)
    {
        var problems = Problems(graph);
        var broken = problems.Count(l => l.Status == LinkStatus.Broken);
        return $"links: {graph.Links.Count - problems.Count} resolved, {broken} broken, {problems.Count - broken} ambiguous";
    }

    /// <summary>Prints up to ten problems as warnings, then how many more there are.</summary>
    public static void WriteWarnings(IConsole console, IReadOnlyList<GraphLink> problems)
    {
        foreach (var link in problems.Take(MaxShown))
            console.WriteLineWarning(Describe(link));

        if (problems.Count > MaxShown)
            console.WriteLine($"  ...and {problems.Count - MaxShown} more. Run `corpus links <note>` for details.");
    }

    /// <summary>Identifies a problem across passes, to tell which ones are new.</summary>
    public static string Key(GraphLink link) => $"{link.Source}\n{link.Raw}\n{link.Status}";

    private static string Describe(GraphLink link) => link.Status == LinkStatus.Broken
        ? $"{link.Source}: {link.Raw} not found"
        : $"{link.Source}: {link.Raw} is ambiguous ({string.Join(", ", link.Candidates)})";
}

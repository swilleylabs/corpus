using Corpus.Core.Links;

namespace Corpus.Core.Search;

/// <summary>A search hit with its final score and how that score was reached.</summary>
public sealed record RankedHit(SearchHit Hit, int BacklinkCount, double LinkBoost, double Score)
{
    public string Path => Hit.Path;
    public double TextScore => Hit.Score;

    /// <summary>e.g. "text 0.09 × links 1.54 (5 backlinks) = 0.14"</summary>
    public string Explain() =>
        $"text {TextScore:F2} × links {LinkBoost:F2} ({BacklinkCount} backlink{(BacklinkCount == 1 ? "" : "s")}) = {Score:F2}";
}

/// <summary>
/// Final search ranking: the engine's text score, boosted by how many notes link to
/// each hit. Backlinks only reorder notes that already match; they never add or
/// remove results. Engine-agnostic, so every engine ranks the same way.
/// </summary>
public static class SearchRanker
{
    /// <summary>
    /// How much backlinks count. At 0.3, five linking notes (×1.54) outweigh the
    /// ~40% score gaps that note length alone produces between similar mentions,
    /// while a title match, which typically scores several times higher, stays ahead.
    /// Overcoming a 2× text gap takes about 27 linking notes.
    /// </summary>
    public const double BacklinkWeight = 0.3;

    public static double LinkBoost(int backlinkCount) =>
        1.0 + BacklinkWeight * Math.Log(1 + Math.Max(0, backlinkCount));

    /// <summary>
    /// Ranks every hit, best first; ties go to the alphabetically first path.
    /// A null graph (missing or out of date) means no backlinks, i.e. text-only ranking.
    /// </summary>
    public static IReadOnlyList<RankedHit> Rank(IEnumerable<SearchHit> hits, LinkGraph? graph)
    {
        var backlinkCounts = graph is null ? null : CountBacklinkSources(graph);

        return hits
            .Select(hit =>
            {
                var count = backlinkCounts?.GetValueOrDefault(LinkGraph.NormalizePath(hit.Path)) ?? 0;
                var boost = LinkBoost(count);
                return new RankedHit(hit, count, boost, hit.Score * boost);
            })
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Number of distinct notes with a resolved link to each note.</summary>
    private static Dictionary<string, int> CountBacklinkSources(LinkGraph graph) =>
        graph.Links
            .Where(l => l.Status == LinkStatus.Resolved && l.Target is not null)
            .GroupBy(l => l.Target!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.Select(l => l.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                StringComparer.OrdinalIgnoreCase);
}

using System.Text.Json.Serialization;

namespace Corpus.Core.Links;

[JsonConverter(typeof(JsonStringEnumConverter<LinkStatus>))]
public enum LinkStatus
{
    Resolved,
    Ambiguous,
    Broken
}

/// <summary>A note in the graph. Paths are corpus-relative and always use '/'.</summary>
public sealed record GraphNote(string Path, string Title, string? Id, IReadOnlyList<string> Aliases);

/// <summary>
/// One link written in <see cref="Source"/>. <see cref="Target"/> is set only when
/// the link resolved; <see cref="Candidates"/> lists the matches when it is ambiguous.
/// </summary>
public sealed record GraphLink(
    string Source,
    string Raw,
    LinkStatus Status,
    string? Target,
    string? Anchor,
    IReadOnlyList<string> Candidates);

/// <summary>
/// Derived, rebuildable link graph for a corpus. Contents are sorted so the same
/// corpus always produces the same graph.
/// </summary>
public sealed class LinkGraph
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public IReadOnlyList<GraphNote> Notes { get; init; } = [];
    public IReadOnlyList<GraphLink> Links { get; init; } = [];

    public GraphNote? FindNote(string path) =>
        Notes.FirstOrDefault(n => PathEquals(n.Path, path));

    /// <summary>
    /// Finds the note a person or tool means: an exact corpus-relative path first,
    /// then the same rules used for [[links]] (id, alias, path or filename, title).
    /// Only notes in the graph can match, so this never reaches files outside the corpus.
    /// </summary>
    public LinkResolution ResolveNote(string reference)
    {
        var exact = FindNote(reference.Trim());
        if (exact is not null)
            return new LinkResolution(LinkStatus.Resolved, exact.Path, []);

        return new LinkResolver(Notes).Resolve(reference);
    }

    /// <summary>Resolved links pointing at <paramref name="path"/>, from other notes.</summary>
    public IReadOnlyList<GraphLink> Backlinks(string path) =>
        Links.Where(l => l.Status == LinkStatus.Resolved && PathEquals(l.Target, path)).ToList();

    /// <summary>
    /// Number of distinct notes with a resolved link to each note. Notes nothing links
    /// to are absent. A note linking several times counts once.
    /// </summary>
    public IReadOnlyDictionary<string, int> BacklinkCounts() =>
        Links
            .Where(l => l.Status == LinkStatus.Resolved && l.Target is not null)
            .GroupBy(l => NormalizePath(l.Target!), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.Select(l => l.Source).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                StringComparer.OrdinalIgnoreCase);

    /// <summary>Every link written in <paramref name="path"/>, in any status.</summary>
    public IReadOnlyList<GraphLink> OutgoingLinks(string path) =>
        Links.Where(l => PathEquals(l.Source, path)).ToList();

    public static string NormalizePath(string path) => path.Replace('\\', '/');

    private static bool PathEquals(string? a, string b) =>
        a is not null && string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);
}

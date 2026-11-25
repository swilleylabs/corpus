namespace Corpus.Mcp;

// Shapes returned to MCP clients as structured JSON. Paths are corpus-relative with '/'.

public sealed record NoteSummary(string Path, string Title);

/// <summary><see cref="Score"/> = <see cref="TextScore"/> × <see cref="LinkBoost"/>; the boost comes from <see cref="BacklinkCount"/>.</summary>
public sealed record SearchMatch(
    int Rank,
    string Path,
    string Title,
    double Score,
    double TextScore,
    double LinkBoost,
    string Snippet,
    int BacklinkCount);

/// <summary><see cref="Fuzzy"/> is true when nothing matched exactly and these are close (typo-tolerant) matches.</summary>
public sealed record SearchResult(string Query, int Count, bool Fuzzy, IReadOnlyList<SearchMatch> Matches);

public sealed record RelatedNote(int Rank, string Path, string Title, double Score, int BacklinkCount);

public sealed record RelatedResult(NoteSummary Note, int Count, IReadOnlyList<RelatedNote> Related);

public sealed record NoteContent(
    string Path,
    string Title,
    string? Id,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Aliases,
    DateTime? CreatedAt,
    int OutgoingLinkCount,
    int BacklinkCount,
    bool Truncated,
    string Markdown);

/// <summary>A note at the other end of one or more links, with the link text as written.</summary>
public sealed record LinkedNote(string Path, string Title, IReadOnlyList<string> Links);

public sealed record UnresolvedLink(string Link, string Status, IReadOnlyList<string> Candidates);

public sealed record LinksResult(
    NoteSummary Note,
    IReadOnlyList<LinkedNote> Resolved,
    IReadOnlyList<UnresolvedLink> Unresolved);

public sealed record BacklinksResult(NoteSummary Note, int Count, IReadOnlyList<LinkedNote> Sources);

public sealed record NoteList(int Total, int Offset, IReadOnlyList<NoteSummary> Notes);

public sealed record LinkProblem(string Source, string Link, string Status, IReadOnlyList<string> Candidates);

/// <summary>
/// How the index compares with the notes on disk. Lists are capped; the counts are not.
/// </summary>
public sealed record IndexStatus(
    DateTime? IndexedAtUtc,
    bool UpToDate,
    int ChangedCount,
    IReadOnlyList<string> Changed,
    int NotIndexedCount,
    IReadOnlyList<string> NotIndexed,
    int MissingFromDiskCount,
    IReadOnlyList<string> MissingFromDisk);

/// <summary>Overview of the corpus. Lists are capped at <c>ListLimit</c>; the counts are not.</summary>
public sealed record CorpusInfo(
    string Root,
    int NoteCount,
    int ResolvedLinks,
    int BrokenLinks,
    int AmbiguousLinks,
    IReadOnlyList<LinkProblem> LinkProblems,
    int OrphanCount,
    IReadOnlyList<string> Orphans,
    IndexStatus Index,
    int ListLimit);

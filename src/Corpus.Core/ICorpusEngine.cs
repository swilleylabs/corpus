namespace Corpus.Core;

public interface ICorpusEngine
{
    bool Index(CorpusDocument document, string indexPath, string newHash);

    /// <summary>
    /// Removes every indexed note whose path is not in <paramref name="existingPaths"/>
    /// (corpus-relative; '\' and '/' are treated alike, case matters). Returns the removed paths, sorted.
    /// </summary>
    IReadOnlyList<string> RemoveMissing(IEnumerable<string> existingPaths, string indexPath);

    /// <summary>
    /// Ranked keyword search. When nothing matches, engines may fall back to close
    /// (typo-tolerant) matches and mark those hits <see cref="SearchHit.Fuzzy"/>.
    /// Throws <see cref="IndexOutOfDateException"/> if the index needs a rebuild.
    /// </summary>
    IReadOnlyList<SearchHit> Search(SearchQuery searchQuery, string indexPath);

    /// <summary>Notes whose text is most similar to the note at <paramref name="path"/>, excluding itself.</summary>
    IReadOnlyList<SearchHit> Related(string path, int limit, string indexPath);

    /// <summary>True when an index exists but was written in a format this engine can't read.</summary>
    bool NeedsRebuild(string indexPath);
}

/// <summary>A search result. Paths are corpus-relative and use '/'.</summary>
public record SearchHit(string Path, string Title, string Snippet, float Score, bool Fuzzy = false);
public record SearchQuery(string Query);

public sealed class IndexOutOfDateException()
    : Exception("The search index was built by an older version of Corpus. Run `corpus index` to rebuild it.");

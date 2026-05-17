namespace Corpus.Core;

public interface ICorpusEngine
{
    bool Index(CorpusDocument document, string indexPath, string newHash);
    IReadOnlyList<SearchHit> Search(SearchQuery searchQuery, string indexPath);
}

public record SearchHit(string Path, string Title, string Snippet, float Score);
public record SearchQuery(string Query);

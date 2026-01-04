namespace Corpus.Core;

public interface ICorpusEngine
{
    void Index(CorpusDocument document, string indexPath);
    IReadOnlyList<SearchHit> Search(SearchQuery searchQuery, string indexPath);
}

public record SearchHit(string Path, float Score);
public record SearchQuery(string Query);
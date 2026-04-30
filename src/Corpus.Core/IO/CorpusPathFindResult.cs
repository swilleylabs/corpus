namespace Corpus.Core.IO;

public class CorpusPathFindResult
{
    public required string Root { get; init; }
    public required CorpusDirectory CorpusDir { get; init; }
    public required CorpusDirectory IndexDir { get; init; }
    public required CorpusDirectory CacheDir { get; init; }
}

public class CorpusDirectory
{
    public required bool Exists { get; init; }
    public required string Path { get; init; }
}

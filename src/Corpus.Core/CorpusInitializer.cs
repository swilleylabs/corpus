namespace Corpus.Core;

public interface ICorpusInitializer
{
    bool IsInitialized(string corpusDirectory);
    void Initialize(string corpusDirectory);
}

public class CorpusInitializer : ICorpusInitializer
{
    public bool IsInitialized(string corpusDirectory)
    {
        return Directory.Exists(corpusDirectory);
    }

    public void Initialize(string corpusDirectory)
    {
        var indexDir = Path.Combine(corpusDirectory, Constants.IndexDirName);
        var cacheDir = Path.Combine(corpusDirectory, Constants.CacheDirName);
        
        Directory.CreateDirectory(corpusDirectory);
        Directory.CreateDirectory(indexDir);
        Directory.CreateDirectory(cacheDir);
    }
}
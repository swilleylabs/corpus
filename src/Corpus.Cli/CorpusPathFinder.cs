using Corpus.Core;

namespace Corpus.Cli;

public static class CorpusPathFinder
{
    public static CorpusPathFindResult? FindCorpusRoot(string startPath)
    {
        var dir = new DirectoryInfo(startPath);

        while (dir != null)
        {
            var corpusDir = Path.Combine(dir.FullName, Constants.CorpusDirName);
            if (Directory.Exists(corpusDir))
            {
                var corpusIndexPath = Path.Combine(dir.FullName, Constants.CorpusDirName, Constants.IndexDirName);
                var indexDir = new CorpusDirectory
                {
                    Exists = Directory.Exists(corpusIndexPath),
                    Path = corpusIndexPath
                };
                
                var cachePath = Path.Combine(dir.FullName, Constants.CorpusDirName, Constants.CacheDirName);
                var cacheDir = new CorpusDirectory
                {
                    Exists = Directory.Exists(cachePath),
                    Path = cachePath
                };
                
                return new CorpusPathFindResult
                {
                    Root = dir.FullName,
                    CorpusDir = new CorpusDirectory
                    {
                        Exists = true,
                        Path = corpusDir
                    },
                    IndexDir = indexDir,
                    CacheDir = cacheDir
                };
            }

            dir = dir.Parent;
        }

        return null;
    }
}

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
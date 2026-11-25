using System.Security.Cryptography;
using System.Text;

namespace Corpus.Core.IO;

public interface IFileSystem
{
    CorpusPathFindResult? FindCorpusRoot(string startPath);
    string GetCurrentDirectory();
    bool DirectoryExists(string path);
    bool FileExists(string path);
    string ReadAllText(string filePath);
    string[] ReadAllLines(string filePath);
    void WriteAllText(string filePath, string content);

    /// <summary>
    /// Writes the file so concurrent readers see either the old content or the new,
    /// never an empty or partial file: write a temporary file next to it, then rename.
    /// </summary>
    void WriteAllTextAtomic(string filePath, string content);
    void WriteAllLines(string filePath, IEnumerable<string> contents);
    void DeleteFile(string filePath);
    void CreateDirectory(string path);
    void DeleteDirectory(string path, bool recursive);
    IEnumerable<string> EnumerateFiles(string path, string pattern, SearchOption option);

    string PathCombine(params string[] paths);
    string GetRelativePath(string relativeTo, string path);
    DateTime GetCreationTime(string filePath);
    DateTime GetLastWriteTimeUtc(string filePath);
    string GetSha256Hash(string content);
}

public class FileSystem : IFileSystem
{
    public CorpusPathFindResult? FindCorpusRoot(string startPath)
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

    public string GetCurrentDirectory()
    {
        return Directory.GetCurrentDirectory();
    }

    public bool DirectoryExists(string path)
    {
        return Directory.Exists(path);
    }

    public bool FileExists(string path)
    {
        return File.Exists(path);
    }

    public string ReadAllText(string filePath)
    {
        return File.ReadAllText(filePath);
    }

    public string[] ReadAllLines(string filePath)
    {
        return File.ReadAllLines(filePath);
    }

    public void WriteAllText(string filePath, string content)
    {
        File.WriteAllText(filePath, content);
    }

    public void WriteAllTextAtomic(string filePath, string content)
    {
        // A unique name, so two writers (say `corpus index` and `corpus watch`) never share a temp file.
        var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, content);

            // rename(2) replaces atomically on macOS and Linux. Windows refuses while another
            // process has the target open for reading, so retry briefly there.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(tempPath, filePath, overwrite: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
                {
                    Thread.Sleep(25);
                }
            }
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    public void WriteAllLines(string filePath, IEnumerable<string> contents)
    {
        File.WriteAllLines(filePath, contents);
    }

    public void DeleteFile(string filePath)
    {
        File.Delete(filePath);
    }

    public void CreateDirectory(string path)
    {
        Directory.CreateDirectory(path);
    }

    public void DeleteDirectory(string path, bool recursive)
    {
        Directory.Delete(path, recursive);
    }

    public IEnumerable<string> EnumerateFiles(string path, string pattern, SearchOption option)
    {
        return Directory.EnumerateFiles(path, pattern, option);
    }

    public string PathCombine(params string[] paths)
    {
        return Path.Combine(paths);
    }

    public string GetRelativePath(string relativeTo, string path)
    {
        return Path.GetRelativePath(relativeTo, path);
    }

    public DateTime GetCreationTime(string filePath)
    {
        return File.GetCreationTime(filePath);
    }

    public DateTime GetLastWriteTimeUtc(string filePath)
    {
        return File.GetLastWriteTimeUtc(filePath);
    }

    public string GetSha256Hash(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var hashBytes = SHA256.HashData(bytes);

        return Convert.ToHexString(hashBytes);
    }
}

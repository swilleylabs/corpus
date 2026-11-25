namespace Corpus.Core.IO;

/// <summary>Which files on disk are notes. Shared by indexing and status checks so they always agree.</summary>
public static class NoteFiles
{
    /// <summary>Corpus-relative paths of every note under <paramref name="root"/>, in enumeration order.</summary>
    public static List<string> Find(IFileSystem fileSystem, string root)
    {
        var results = new List<string>();

        foreach (var file in fileSystem.EnumerateFiles(root, "*.md", SearchOption.AllDirectories))
        {
            if (IsIgnored(file))
                continue;

            results.Add(fileSystem.GetRelativePath(root, file));
        }

        return results;
    }

    private static bool IsIgnored(string path)
    {
        // Very explicit ignores
        return path.Contains($"{Path.DirectorySeparatorChar}{Constants.CorpusDirName}{Path.DirectorySeparatorChar}")
            || path.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}");
    }
}

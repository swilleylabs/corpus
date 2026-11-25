namespace Corpus.Core.IO;

/// <summary>Reads .corpus/config.toml. Deliberately minimal: flat key = "value" lines.</summary>
public static class CorpusConfig
{
    /// <summary>The configured `default_editor` command, or null if the file or key is missing.</summary>
    public static string? ReadDefaultEditor(IFileSystem fileSystem, string configPath)
    {
        if (!fileSystem.FileExists(configPath))
            return null;

        foreach (var line in fileSystem.ReadAllLines(configPath))
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith('#') || trimmed.Length == 0)
                continue;

            if (trimmed.StartsWith("default_editor"))
            {
                var parts = trimmed.Split('=', 2);
                if (parts.Length != 2)
                    return null;

                var value = parts[1].Trim().Trim('"');
                return value.Length == 0 ? null : value;
            }
        }

        return null;
    }
}

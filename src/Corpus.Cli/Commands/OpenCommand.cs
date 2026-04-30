using Corpus.Core;
using Corpus.Core.IO;

namespace Corpus.Cli.Commands;

public class OpenCommand(
    IConsole console,
    IFileSystem fileSystem) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("open", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        if (args.Length == 0)
        {
            console.WriteLineError("Missing argument.");
            console.WriteLineError("Usage: corpus open <number>");
            return 2;
        }

        if (!int.TryParse(args[1], out var index) || index <= 0)
        {
            console.WriteLineError("Invalid index. Must be a positive number.");
            return 2;
        }

        try
        {
            var findResult = fileSystem.FindCorpusRoot(Directory.GetCurrentDirectory());
            if (findResult is null)
            {
                console.WriteLineError("No .corpus directory found.. Run `corpus init` first.");
                return 3;
            }

            var lastSearchPath = Path.Combine(findResult.CacheDir.Path, "last_search.txt");

            if (!File.Exists(lastSearchPath))
            {
                console.WriteLineError("No previous search found. Run `corpus search` first.");
                return 6;
            }

            var results = File.ReadAllLines(lastSearchPath)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToList();

            if (index > results.Count)
            {
                console.WriteLineError($"Index out of range. Last search had {results.Count} result(s).");
                return 7;
            }

            var relPath = results[index - 1];
            var fullPath = Path.Combine(findResult.Root, relPath);

            if (!File.Exists(fullPath))
            {
                console.WriteLineError($"File no longer exists: {relPath}");
                return 8;
            }

            var editor = ReadDefaultEditor(Path.Combine(findResult.CorpusDir.Path, Constants.ConfigFileName));
            if (string.IsNullOrWhiteSpace(editor))
            {
                console.WriteLineError("No default_editor configured in .corpus/config.toml");
                return 9;
            }

            StartEditor(editor, fullPath);
            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Open failed: {ex.Message}");
            return 1;
        }
    }

    private static string? ReadDefaultEditor(string configPath)
    {
        if (!File.Exists(configPath))
            return null;

        foreach (var line in File.ReadAllLines(configPath))
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith("#") || trimmed.Length == 0)
                continue;

            if (trimmed.StartsWith("default_editor"))
            {
                var parts = trimmed.Split('=', 2);
                if (parts.Length != 2)
                    return null;

                return parts[1].Trim().Trim('"');
            }
        }

        return null;
    }

    private static void StartEditor(string editor, string filePath)
    {
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = editor,
            Arguments = $"\"{filePath}\"",
            UseShellExecute = true
        };

        System.Diagnostics.Process.Start(psi);
    }
}

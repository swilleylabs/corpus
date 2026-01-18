using Corpus.Core;

namespace Corpus.Application.Commands;

public class OpenCommand : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("open", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Missing argument.");
            Console.Error.WriteLine("Usage: corpus open <number>");
            return 2;
        }

        if (!int.TryParse(args[1], out var index) || index <= 0)
        {
            Console.Error.WriteLine("Invalid index. Must be a positive number.");
            return 2;
        }

        try
        {
            var root = Directory.GetCurrentDirectory();
            var corpusDir = Path.Combine(root, Constants.CorpusDirName);
            var indexDir = Path.Combine(corpusDir, Constants.CacheDirName);
            var lastSearchPath = Path.Combine(indexDir, "last_search.txt");

            if (!Directory.Exists(corpusDir))
            {
                Console.Error.WriteLine("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }

            if (!File.Exists(lastSearchPath))
            {
                Console.Error.WriteLine("No previous search found. Run `corpus search` first.");
                return 6;
            }

            var results = File.ReadAllLines(lastSearchPath)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .ToList();

            if (index > results.Count)
            {
                Console.Error.WriteLine($"Index out of range. Last search had {results.Count} result(s).");
                return 7;
            }

            var relPath = results[index - 1];
            var fullPath = Path.Combine(root, relPath);

            if (!File.Exists(fullPath))
            {
                Console.Error.WriteLine($"File no longer exists: {relPath}");
                return 8;
            }

            var editor = ReadDefaultEditor(Path.Combine(corpusDir, Constants.ConfigFileName));
            if (string.IsNullOrWhiteSpace(editor))
            {
                Console.Error.WriteLine("No default_editor configured in .corpus/config.toml");
                return 9;
            }

            StartEditor(editor, fullPath);
            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            Console.Error.WriteLine($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Open failed: {ex.Message}");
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
            UseShellExecute = false
        };

        System.Diagnostics.Process.Start(psi);
    }
}
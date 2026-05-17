using Corpus.Core;
using Corpus.Core.IO;

namespace Corpus.Cli.Commands;

public class InitCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusInitializer initializer) : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("init", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        try
        {
            var root = fileSystem.GetCurrentDirectory();
            var corpusDir = fileSystem.PathCombine(root, Constants.CorpusDirName);
            var configPath = fileSystem.PathCombine(corpusDir, Constants.ConfigFileName);

            if (initializer.IsInitialized(corpusDir))
            {
                console.WriteLineError("Corpus already initialized (.corpus directory exists).");
                return 4;
            }

            initializer.Initialize(corpusDir);

            var toml = GenerateDefaultConfig();
            fileSystem.WriteAllText(configPath, toml);

            console.WriteLine("Initialized Corpus");
            console.WriteLine($"  root:   {root}");
            console.WriteLine($"  config: {configPath}");
            console.WriteLine("");
            console.WriteLine("Next: corpus index");

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Failed to initialize Corpus: {ex.Message}");
            return 1;
        }
    }

    private static string GenerateDefaultConfig()
    {
        // Keep this deliberately minimal.
        // No sections. No versioning. No magic.
        return
            """
            # Corpus configuration
            # This file is safe to edit manually.

            default_editor = "code"

            """;
    }
}

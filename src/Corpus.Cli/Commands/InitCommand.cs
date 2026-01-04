namespace Corpus.Cli.Commands;

public interface ICommand
{
    bool Use(string command);
    int Execute(string[] args);
}

public class InitCommand : ICommand
{
    public bool Use(string command)
    {
        return command.Equals("init", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        try
        {
            var root = Directory.GetCurrentDirectory();
            var corpusDir = Path.Combine(root, CorpusDirName);
            var configPath = Path.Combine(corpusDir, ConfigFileName);

            if (Directory.Exists(corpusDir))
            {
                Console.Error.WriteLine("Corpus already initialized (.corpus directory exists).");
                return 4;
            }

            Directory.CreateDirectory(corpusDir);

            var toml = GenerateDefaultConfig();
            File.WriteAllText(configPath, toml);

            Console.WriteLine("Initialized Corpus");
            Console.WriteLine($"  root:   {root}");
            Console.WriteLine($"  config: {configPath}");
            Console.WriteLine();
            Console.WriteLine("Next: corpus index");

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            Console.Error.WriteLine($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to initialize Corpus: {ex.Message}");
            return 1;
        } 
    }
    
    private const string CorpusDirName = ".corpus";
    private const string ConfigFileName = "config.toml";
    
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
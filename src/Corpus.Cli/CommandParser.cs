using System.Reflection;
using Corpus.Cli.Commands;
using Corpus.Core.IO;

namespace Corpus.Cli;

public interface ICommandParser
{
    int Parse(string[] args);
}

/// <summary>
/// Dispatches to a command. With no command, `help`, `--help`, or `-h` it prints usage;
/// `--version` prints the version; anything else unknown is a usage error (exit 2).
/// </summary>
public class CommandParser(IEnumerable<ICommand> commands, IConsole console) : ICommandParser
{
    internal const string HelpText =
        """
        Corpus: a local-first knowledge system for your markdown notes.

        Usage: corpus <command> [options]

        Commands:
          init                       Make the current folder a corpus
          new ["Title"]              Create a note named after its title
          index [--force]            Index new and changed notes, remove deleted ones
          search "query" [--explain] Search notes; --explain shows how scores were calculated
          open <n>                   Open result n from the last list in your editor
          links <note | n>           A note's outgoing links
          backlinks <note | n>       Notes that link to a note
          related <note | n>         Notes with similar wording
          watch [--site] [--limit <n>]
                                     Keep the index (and with --site, the web pages) up to date
          doctor                     Check for problems and how to fix them
          stats                      Overview of the corpus
          site [--open]              Render your notes as web pages to browse
          mcp [--root <folder>]      Run the read-only MCP server over stdio

        Options:
          -h, --help                 Show this help
          --version                  Show the version

        Docs: https://github.com/swilleylabs/corpus
        """;

    public int Parse(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            console.WriteLine(HelpText);
            return 0;
        }

        if (args[0] is "--version")
        {
            console.WriteLine($"corpus {Version}");
            return 0;
        }

        var command = commands.SingleOrDefault(c => c.Use(args[0]));
        if (command is null)
        {
            console.WriteLineError($"Unknown command \"{args[0]}\". Run `corpus help` to see the commands.");
            return 2;
        }

        return command.Execute(args);
    }

    /// <summary>The package version, without the build's source-revision suffix.</summary>
    internal static string Version
    {
        get
        {
            var informational = typeof(CommandParser).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            var version = informational ?? typeof(CommandParser).Assembly.GetName().Version?.ToString() ?? "unknown";
            var plus = version.IndexOf('+');
            return plus >= 0 ? version[..plus] : version;
        }
    }
}

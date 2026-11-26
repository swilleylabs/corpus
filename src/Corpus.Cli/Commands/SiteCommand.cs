using System.Diagnostics;
using Corpus.Core;
using Corpus.Core.Health;
using Corpus.Core.IO;
using Corpus.Core.Site;

namespace Corpus.Cli.Commands;

/// <summary>
/// corpus site [--open]: renders the corpus as static HTML pages in .corpus/site for reading
/// in a browser. Reads notes and the index; replaces only the site folder.
/// </summary>
public class SiteCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusEngine engine,
    IMarkdownParser markdownParser,
    Action<string>? openInBrowser = null) : ICommand
{
    private const string Usage = "Usage: corpus site [--open]";

    private readonly Action<string> _openInBrowser = openInBrowser ?? OpenInBrowser;

    public bool Use(string command)
    {
        return command.Equals("site", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        var options = args.Skip(1).ToList();
        var open = options.Remove("--open");
        if (options.Count > 0)
        {
            console.WriteLineError(Usage);
            return 2;
        }

        try
        {
            var corpus = fileSystem.FindCorpusRoot(fileSystem.GetCurrentDirectory());
            if (corpus is null)
            {
                console.WriteLineError("No .corpus directory found. Run `corpus init` first.");
                return 3;
            }

            var health = new CorpusHealth(fileSystem, engine, markdownParser).Inspect(corpus, readNotes: true);
            if (health.Graph is null || health.Index.NeedsRebuild)
            {
                console.WriteLineError(health.Graph is null
                    ? "This corpus hasn't been indexed yet. Run `corpus index` first."
                    : new IndexOutOfDateException().Message);
                return 6;
            }

            var result = new SiteGenerator(fileSystem, engine, markdownParser).Generate(corpus, health.Graph, health);

            console.WriteLineSuccess($"Wrote {result.NotePageCount} note page{(result.NotePageCount == 1 ? "" : "s")} " +
                                     $"and {result.TagPageCount} tag page{(result.TagPageCount == 1 ? "" : "s")}");
            console.WriteLine($"  open: {new Uri(result.IndexPage).AbsoluteUri}");

            if (!health.Index.UpToDate)
                console.WriteLineWarning("The index is out of date, so the site may be missing recent changes. " +
                                         "Run `corpus index` and then `corpus site` again, or keep `corpus watch --site` running.");

            if (open)
                _openInBrowser(result.IndexPage);

            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Site failed: {ex.Message}");
            return 1;
        }
    }

    private static void OpenInBrowser(string path) =>
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
}

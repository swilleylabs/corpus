using System.Globalization;
using Corpus.Core;
using Corpus.Core.Health;
using Corpus.Core.IO;

namespace Corpus.Cli.Commands;

/// <summary>corpus stats: an overview of the corpus. Read-only.</summary>
public class StatsCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusEngine engine,
    IMarkdownParser markdownParser) : ICommand
{
    private const int TagsShown = 5;

    public bool Use(string command)
    {
        return command.Equals("stats", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        if (args.Length > 1)
        {
            console.WriteLineError("Usage: corpus stats");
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

            var report = new CorpusHealth(fileSystem, engine, markdownParser).Inspect(corpus, readNotes: true);
            var notes = report.Notes!;

            var folders = notes.FolderCount > 0 ? $" in {notes.FolderCount} folder{Plural(notes.FolderCount)}" : "";
            console.WriteLine($"Corpus: {report.Root}");
            console.WriteLine($"  notes:        {Number(report.NotesOnDisk.Count)} ({Number(notes.WordCount)} words){folders}");
            console.WriteLine($"  tags:         {Tags(notes.Tags)}");

            if (report.Graph is not null)
            {
                console.WriteLine($"  links:        {Number(report.ResolvedLinkCount)} resolved, " +
                                  $"{Number(report.BrokenLinks.Count)} broken, {Number(report.AmbiguousLinks.Count)} ambiguous");
                console.WriteLine($"  orphans:      {Number(report.Orphans.Count)}");
                console.WriteLine($"  most linked:  {MostLinked(report.MostLinked)}");
            }

            console.WriteLine($"  index:        {Index(report.Index)}");
            return 0;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Stats failed: {ex.Message}");
            return 1;
        }
    }

    internal static string Index(IndexState index)
    {
        if (!index.Exists)
            return "not indexed yet. Run `corpus index`";
        if (index.NeedsRebuild)
            return "built by an older version of Corpus. Run `corpus index`";
        if (index.UpToDate)
            return $"up to date, last indexed {LocalTime(index.IndexedAtUtc)}";

        var parts = new List<string>();
        if (index.Changed.Count > 0) parts.Add($"{index.Changed.Count} changed");
        if (index.NotIndexed.Count > 0) parts.Add($"{index.NotIndexed.Count} not indexed");
        if (index.MissingFromDisk.Count > 0) parts.Add($"{index.MissingFromDisk.Count} deleted");
        return $"out of date ({string.Join(", ", parts)} since {LocalTime(index.IndexedAtUtc)}). Run `corpus index`";
    }

    internal static string LocalTime(DateTime? utc) =>
        utc is null ? "unknown" : utc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Tags(IReadOnlyList<TagCount> tags) =>
        tags.Count == 0
            ? "none"
            : $"{Number(tags.Count)} · {string.Join(", ", tags.Take(TagsShown).Select(t => $"{t.Tag} ({t.Count})"))}";

    private static string MostLinked(IReadOnlyList<LinkedNote> notes) =>
        notes.Count == 0 ? "none yet" : string.Join(", ", notes.Select(n => $"{n.Title} ({n.BacklinkCount})"));

    private static string Number(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static string Plural(int n) => n == 1 ? "" : "s";
}

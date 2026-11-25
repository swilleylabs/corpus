using Corpus.Core;
using Corpus.Core.Health;
using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Cli.Commands;

/// <summary>
/// corpus doctor: checks the corpus for problems and says how to fix each one.
/// Read-only: it never fixes anything itself. Exits 0 when there are no errors or
/// warnings (informational notes don't count), 1 when it found problems.
/// </summary>
public class DoctorCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusEngine engine,
    IMarkdownParser markdownParser,
    Func<string, bool>? editorExists = null) : ICommand
{
    private const int MaxItemsShown = 10;

    private readonly Func<string, bool> _editorExists = editorExists ?? ExecutableFinder.Exists;
    private int _problems;

    public bool Use(string command)
    {
        return command.Equals("doctor", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        if (args.Length > 1)
        {
            console.WriteLineError("Usage: corpus doctor");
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

            _problems = 0;
            var report = new CorpusHealth(fileSystem, engine, markdownParser).Inspect(corpus, readNotes: true);

            CheckIndex(report.Index);
            if (report.Graph is not null)
            {
                CheckBrokenLinks(report.BrokenLinks);
                CheckAmbiguousLinks(report.AmbiguousLinks);
            }
            CheckTitles(report.Notes!.Untitled);
            CheckEditor(fileSystem.PathCombine(corpus.CorpusDir.Path, Constants.ConfigFileName));
            if (report.Graph is not null)
                ReportOrphans(report.Orphans);
            ReportMissingFrontMatter(report.Notes.WithoutFrontMatter, report.Index.Exists);

            console.WriteLine("");
            if (_problems == 0)
            {
                console.WriteLineSuccess("No problems found.");
                return 0;
            }

            console.WriteLine($"{_problems} problem{(_problems == 1 ? "" : "s")} found.");
            return 1;
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Doctor failed: {ex.Message}");
            return 1;
        }
    }

    private void CheckIndex(IndexState index)
    {
        if (!index.Exists)
        {
            Error("This corpus hasn't been indexed yet, so search and links won't work. Run `corpus index`.");
            return;
        }

        if (index.NeedsRebuild)
        {
            Error("The search index was built by an older version of Corpus. Run `corpus index` to rebuild it.");
            return;
        }

        if (index.UpToDate)
        {
            console.WriteLineSuccess($"Search index is up to date (last indexed {StatsCommand.LocalTime(index.IndexedAtUtc)})");
            return;
        }

        var changes = index.Changed.Select(p => $"{p} (changed)")
            .Concat(index.NotIndexed.Select(p => $"{p} (not indexed)"))
            .Concat(index.MissingFromDisk.Select(p => $"{p} (deleted)"))
            .ToList();
        Warning($"{Count(changes.Count, "note")} changed since the last index. " +
                "Run `corpus index`, or leave `corpus watch` running.", changes);
    }

    private void CheckBrokenLinks(IReadOnlyList<GraphLink> broken)
    {
        if (broken.Count == 0)
        {
            console.WriteLineSuccess("No broken links");
            return;
        }

        Warning($"{Count(broken.Count, "broken link")}. Fix the link or create the missing note.",
            broken.Select(l => $"{l.Source}: {l.Raw}").ToList());
    }

    private void CheckAmbiguousLinks(IReadOnlyList<GraphLink> ambiguous)
    {
        if (ambiguous.Count == 0)
        {
            console.WriteLineSuccess("No ambiguous links");
            return;
        }

        Warning($"{Count(ambiguous.Count, "ambiguous link")}. Use a folder path to pick one, e.g. [[work/index]].",
            ambiguous.Select(l => $"{l.Source}: {l.Raw} matches {string.Join(", ", l.Candidates)}").ToList());
    }

    private void CheckTitles(IReadOnlyList<string> untitled)
    {
        if (untitled.Count == 0)
        {
            console.WriteLineSuccess("Every note has a # title");
            return;
        }

        Warning(untitled.Count == 1
            ? "1 note has no # title and shows as \"Untitled\". Add a heading on the first line."
            : $"{untitled.Count} notes have no # title and show as \"Untitled\". Add a heading on the first line.",
            untitled);
    }

    private void CheckEditor(string configPath)
    {
        var editor = CorpusConfig.ReadDefaultEditor(fileSystem, configPath);
        if (editor is null)
        {
            Warning("No default_editor in .corpus/config.toml, so `corpus open` can't open notes. " +
                    "Add a line like: default_editor = \"code\"");
            return;
        }

        if (_editorExists(editor))
            console.WriteLineSuccess($"Editor `{editor}` found (used by `corpus open`)");
        else
            Warning($"Editor `{editor}` wasn't found on your PATH, so `corpus open` may fail. " +
                    "Set default_editor in .corpus/config.toml.");
    }

    private void ReportOrphans(IReadOnlyList<string> orphans)
    {
        if (orphans.Count > 0)
            Info($"{Count(orphans.Count, "note")} {(orphans.Count == 1 ? "has" : "have")} no links in or out. " +
                 "That's fine for some notes; `corpus related <note>` suggests connections.", orphans);
    }

    private void ReportMissingFrontMatter(IReadOnlyList<string> notes, bool indexExists)
    {
        if (notes.Count > 0 && indexExists)
            Info($"{Count(notes.Count, "note")} {(notes.Count == 1 ? "has" : "have")} no front matter yet; " +
                 "the next `corpus index` adds it.", notes);
    }

    private void Error(string message)
    {
        _problems++;
        console.WriteLineError(message);
    }

    private void Warning(string message, IReadOnlyList<string>? items = null)
    {
        _problems++;
        console.WriteLineWarning(message);
        WriteItems(items);
    }

    private void Info(string message, IReadOnlyList<string> items)
    {
        console.WriteLineInfo(message);
        WriteItems(items);
    }

    private void WriteItems(IReadOnlyList<string>? items)
    {
        if (items is null)
            return;

        foreach (var item in items.Take(MaxItemsShown))
            console.WriteLine($"    {item}");

        if (items.Count > MaxItemsShown)
            console.WriteLine($"    ...and {items.Count - MaxItemsShown} more");
    }

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
}

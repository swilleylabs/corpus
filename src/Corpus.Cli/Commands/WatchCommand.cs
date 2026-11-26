using Corpus.Cli.Watching;
using Corpus.Core;
using Corpus.Core.Health;
using Corpus.Core.Indexing;
using Corpus.Core.IO;
using Corpus.Core.Site;
using SystemConsole = System.Console;

namespace Corpus.Cli.Commands;

/// <summary>
/// corpus watch: keeps the index current while it runs. Indexes once at start, then
/// after each burst of file changes runs the same incremental pass as `corpus index`,
/// except that it never writes front matter, so files you're editing are never touched.
/// With --site it also rebuilds the `corpus site` pages after each pass that changed notes.
/// </summary>
public class WatchCommand(
    IConsole console,
    IFileSystem fileSystem,
    ICorpusEngine engine,
    IMarkdownParser markdownParser) : ICommand
{
    private static readonly TimeSpan LoopInterval = TimeSpan.FromMilliseconds(100);
    private const int MaxNamesShown = 3;
    private const string Usage = "Usage: corpus watch [--site] [--limit <n>]";

    private HashSet<string> _knownProblems = [];
    private bool _site;
    private bool _siteStale = true;

    public bool Use(string command)
    {
        return command.Equals("watch", StringComparison.CurrentCultureIgnoreCase);
    }

    public int Execute(string[] args)
    {
        var findResult = fileSystem.FindCorpusRoot(fileSystem.GetCurrentDirectory());
        if (findResult is null)
        {
            console.WriteLineError("No .corpus directory found. Run `corpus init` first.");
            return 3;
        }

        if (!TryParseOptions(args, out var limit, out _site, out var parseError))
        {
            console.WriteLineError(parseError);
            console.WriteLineError(Usage);
            return 2;
        }

        try
        {
            // Rebuilding drops the whole index; leave that to an explicit `corpus index`.
            if (engine.NeedsRebuild(findResult.IndexDir.Path))
            {
                console.WriteLineError(new IndexOutOfDateException().Message);
                return 6;
            }

            return Watch(findResult, limit);
        }
        catch (UnauthorizedAccessException ex)
        {
            console.WriteLineError($"Permission denied: {ex.Message}");
            return 5;
        }
        catch (Exception ex)
        {
            console.WriteLineError($"Watch failed: {ex.Message}");
            return 1;
        }
    }

    private int Watch(CorpusPathFindResult corpus, int? limit)
    {
        var root = corpus.Root;
        var indexer = new CorpusIndexer(fileSystem, engine, markdownParser);
        var batch = new ChangeBatch();
        using var wake = new AutoResetEvent(false);
        using var stop = new CancellationTokenSource();
        var observedCount = 0;
        var overflowed = 0;

        void OnChange(string fullPath)
        {
            if (!IsRelevant(fullPath))
                return;

            batch.Record(DateTime.UtcNow);
            var count = Interlocked.Increment(ref observedCount);
            if (limit.HasValue && count >= limit.Value)
                stop.Cancel();
            wake.Set();
        }

        // All files, not just *.md: renaming or deleting a folder raises no .md events.
        using var watcher = new FileSystemWatcher(root, "*");
        watcher.IncludeSubdirectories = true;
        watcher.NotifyFilter = NotifyFilters.FileName
                               | NotifyFilters.DirectoryName
                               | NotifyFilters.LastWrite
                               | NotifyFilters.CreationTime
                               | NotifyFilters.Size;

        FileSystemEventHandler onFileEvent = (_, e) => OnChange(e.FullPath);
        RenamedEventHandler onRenamed = (_, e) =>
        {
            OnChange(e.OldFullPath);
            OnChange(e.FullPath);
        };
        ErrorEventHandler onError = (_, _) =>
        {
            // Usually the OS event buffer overflowed and events were lost: rescan everything.
            Interlocked.Exchange(ref overflowed, 1);
            batch.Record(DateTime.UtcNow);
            wake.Set();
        };
        ConsoleCancelEventHandler onCancel = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
            wake.Set();
        };

        watcher.Created += onFileEvent;
        watcher.Changed += onFileEvent;
        watcher.Deleted += onFileEvent;
        watcher.Renamed += onRenamed;
        watcher.Error += onError;
        SystemConsole.CancelKeyPress += onCancel;

        try
        {
            console.WriteLine($"Watching {root}");
            console.WriteLine(_site
                ? "Keeping the search index, link graph and web pages up to date. Notes are never modified."
                : "Keeping the search index and link graph up to date. Notes are never modified.");
            console.WriteLine(limit.HasValue
                ? $"Will stop after {limit.Value} change event(s)."
                : "Press Ctrl+C to stop.");

            // Start listening before the first pass so changes made during it aren't missed.
            watcher.EnableRaisingEvents = true;
            RunPass(indexer, corpus, initial: true);

            while (!stop.IsCancellationRequested)
            {
                wake.WaitOne(LoopInterval);

                if (Interlocked.Exchange(ref overflowed, 0) == 1)
                    console.WriteLineWarning($"[{Now()}] Too many changes at once; rescanning all notes.");

                if (batch.TakeIfDue(DateTime.UtcNow))
                    RunPass(indexer, corpus, initial: false);
            }

            // Don't leave changes that arrived just before stopping unindexed.
            if (batch.TakeAll())
                RunPass(indexer, corpus, initial: false);

            console.WriteLine($"Stopped watching after {observedCount} change event(s).");
            return 0;
        }
        finally
        {
            watcher.EnableRaisingEvents = false;
            watcher.Created -= onFileEvent;
            watcher.Changed -= onFileEvent;
            watcher.Deleted -= onFileEvent;
            watcher.Renamed -= onRenamed;
            watcher.Error -= onError;
            SystemConsole.CancelKeyPress -= onCancel;
        }
    }

    private void RunPass(CorpusIndexer indexer, CorpusPathFindResult corpus, bool initial)
    {
        try
        {
            var result = indexer.Run(corpus, force: false, writeFrontMatter: false);
            var siteStatus = _site && (_siteStale || result.ChangedAnything) ? UpdateSite(corpus) : "";

            var problems = LinkProblemReport.Problems(result.Graph);
            var newProblems = problems.Where(p => !_knownProblems.Contains(LinkProblemReport.Key(p))).ToList();
            _knownProblems = problems.Select(LinkProblemReport.Key).ToHashSet();

            if (initial)
            {
                console.WriteLine($"[{Now()}] Indexed {result.Indexed.Count} of {result.NoteCount} note(s) · " +
                                  LinkProblemReport.Summary(result.Graph) + siteStatus);
                if (_site && !_siteStale)
                    console.WriteLine($"  open: {new Uri(SiteGenerator.IndexPagePath(fileSystem, corpus)).AbsoluteUri}");
                LinkProblemReport.WriteWarnings(console, problems);
                return;
            }

            // Stay quiet when a burst of events changed nothing (e.g. an editor's temp file).
            if (!result.ChangedAnything && newProblems.Count == 0 && siteStatus.Length == 0)
                return;

            console.WriteLine($"[{Now()}] {DescribeChanges(result)} · {LinkProblemReport.Summary(result.Graph)}{siteStatus}");
            LinkProblemReport.WriteWarnings(console, newProblems);
        }
        catch (Exception ex)
        {
            // e.g. `corpus index` holds the index lock right now. The next change retries.
            console.WriteLineError($"[{Now()}] Index failed: {ex.Message} Will retry on the next change.");
        }
    }

    /// <summary>
    /// Rebuilds the web pages from the index just written. Returns text for the status line;
    /// on failure reports the error and tries again after the next pass.
    /// </summary>
    private string UpdateSite(CorpusPathFindResult corpus)
    {
        try
        {
            var health = new CorpusHealth(fileSystem, engine, markdownParser).Inspect(corpus, readNotes: true);
            if (health.Graph is null)
                throw new InvalidOperationException("The link graph wasn't written.");

            var site = new SiteGenerator(fileSystem, engine, markdownParser).Generate(corpus, health.Graph, health);
            _siteStale = false;
            return $" · wrote {site.NotePageCount} note page{(site.NotePageCount == 1 ? "" : "s")}";
        }
        catch (Exception ex)
        {
            _siteStale = true;
            console.WriteLineError($"[{Now()}] Site update failed: {ex.Message} Will retry on the next change.");
            return "";
        }
    }

    internal static string DescribeChanges(IndexResult result)
    {
        var parts = new List<string>();
        if (result.Indexed.Count > 0)
            parts.Add($"indexed {Names(result.Indexed)}");
        if (result.Removed.Count > 0)
            parts.Add($"removed {Names(result.Removed)}");

        return parts.Count > 0 ? string.Join(" · ", parts) : "no note changes";

        static string Names(IReadOnlyList<string> paths) =>
            paths.Count <= MaxNamesShown ? string.Join(", ", paths) : $"{paths.Count} notes";
    }

    /// <summary>
    /// Whether a file event can affect the index: a note, or something without an
    /// extension (usually a folder), outside .corpus/ and .git/.
    /// </summary>
    internal static bool IsRelevant(string fullPath)
    {
        var separator = Path.DirectorySeparatorChar;
        if (fullPath.Contains($"{separator}{Constants.CorpusDirName}{separator}", StringComparison.OrdinalIgnoreCase) ||
            fullPath.Contains($"{separator}.git{separator}", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var extension = Path.GetExtension(fullPath);
        return extension.Length == 0 || extension.Equals(".md", StringComparison.OrdinalIgnoreCase);
    }

    private static string Now() => DateTime.Now.ToString("HH:mm:ss");

    private static bool TryParseOptions(string[] args, out int? limit, out bool site, out string error)
    {
        limit = null;
        site = false;
        error = string.Empty;

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.Equals("--site", StringComparison.OrdinalIgnoreCase))
            {
                site = true;
                continue;
            }

            if (!arg.Equals("--limit", StringComparison.OrdinalIgnoreCase))
            {
                error = $"Unknown option: {arg}";
                return false;
            }

            if (i + 1 >= args.Length)
            {
                error = "Missing value for --limit.";
                return false;
            }

            if (!int.TryParse(args[i + 1], out var parsedLimit) || parsedLimit <= 0)
            {
                error = "--limit must be a positive integer.";
                return false;
            }

            limit = parsedLimit;
            i++;
        }

        return true;
    }
}

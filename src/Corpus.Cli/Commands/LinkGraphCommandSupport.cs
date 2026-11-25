using Corpus.Core;
using Corpus.Core.IO;
using Corpus.Core.Links;

namespace Corpus.Cli.Commands;

/// <summary>Shared setup for commands that read the link graph.</summary>
internal sealed class LinkGraphCommandSupport(IConsole console, IFileSystem fileSystem)
{
    public sealed record Context(CorpusPathFindResult Corpus, LinkGraph Graph, GraphNote Note);

    /// <summary>
    /// Finds the corpus, loads the graph, and resolves the note named in args[1..].
    /// The note can be a link-style name, a path, or a number from the last result list.
    /// Returns 0 and sets <paramref name="context"/> on success, otherwise an exit code.
    /// </summary>
    public int TryLoad(string[] args, string usage, out Context? context)
    {
        context = null;

        var noteArgument = args.Length > 1 ? string.Join(" ", args[1..]).Trim() : "";
        if (noteArgument.Length == 0)
        {
            console.WriteLineError("Missing note.");
            console.WriteLineError(usage);
            return 2;
        }

        var corpus = fileSystem.FindCorpusRoot(fileSystem.GetCurrentDirectory());
        if (corpus is null)
        {
            console.WriteLineError("No .corpus directory found. Run `corpus init` first.");
            return 3;
        }

        var graph = new LinkGraphStore(fileSystem).Load(corpus.IndexDir.Path);
        if (graph is null)
        {
            console.WriteLineError("No link graph found. Run `corpus index` first.");
            return 6;
        }

        var exitCode = int.TryParse(noteArgument, out var number)
            ? FindByResultNumber(corpus, graph, number, out var note)
            : FindByName(graph, noteArgument, out note);

        if (exitCode != 0)
            return exitCode;

        context = new Context(corpus, graph, note!);
        return 0;
    }

    /// <summary>Saves result paths so `corpus open &lt;n&gt;` opens them, like search does.</summary>
    public void SaveResults(CorpusPathFindResult corpus, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return;

        var lastSearchPath = fileSystem.PathCombine(corpus.CacheDir.Path, Constants.LastSearchFileName);
        fileSystem.WriteAllLines(lastSearchPath, paths);
    }

    public static string Describe(GraphNote note) => $"{note.Title} ({note.Path})";

    private int FindByResultNumber(CorpusPathFindResult corpus, LinkGraph graph, int number, out GraphNote? note)
    {
        note = null;

        var lastSearchPath = fileSystem.PathCombine(corpus.CacheDir.Path, Constants.LastSearchFileName);
        var results = fileSystem.FileExists(lastSearchPath)
            ? fileSystem.ReadAllLines(lastSearchPath).Where(l => !string.IsNullOrWhiteSpace(l)).ToList()
            : [];

        if (number <= 0 || number > results.Count)
        {
            console.WriteLineError(results.Count == 0
                ? "No previous results to pick from. Name the note instead."
                : $"Index out of range. Last results had {results.Count} item(s).");
            return 7;
        }

        note = graph.FindNote(results[number - 1]);
        if (note is null)
        {
            console.WriteLineError($"Note is not in the link graph: {results[number - 1]}. Run `corpus index`.");
            return 10;
        }

        return 0;
    }

    private int FindByName(LinkGraph graph, string name, out GraphNote? note)
    {
        note = graph.FindNote(name);
        if (note is not null)
            return 0;

        var resolution = new LinkResolver(graph.Notes).Resolve(name);
        switch (resolution.Status)
        {
            case LinkStatus.Resolved:
                note = graph.FindNote(resolution.Path!);
                return 0;
            case LinkStatus.Ambiguous:
                console.WriteLineError($"\"{name}\" matches more than one note: {string.Join(", ", resolution.Candidates)}");
                return 10;
            default:
                console.WriteLineError($"No note found for \"{name}\".");
                return 10;
        }
    }
}

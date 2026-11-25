namespace Corpus.Core.Links;

public static class LinkGraphBuilder
{
    /// <summary>
    /// Builds the full graph from every document in the corpus. Always pass all
    /// documents, not just changed ones: a new note can fix links in notes that
    /// did not change.
    /// </summary>
    public static LinkGraph Build(IEnumerable<CorpusDocument> documents)
    {
        var docs = documents
            .Select(d => (Note: ToNote(d), Document: d))
            .OrderBy(x => x.Note.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var notes = docs.Select(x => x.Note).ToList();
        var resolver = new LinkResolver(notes);
        var links = new List<GraphLink>();

        foreach (var (note, document) in docs)
        {
            foreach (var link in WikiLinkParser.Parse(document.Content.MarkdownBody))
            {
                var resolution = resolver.Resolve(link.Target);

                // A note linking to itself adds nothing to the graph.
                if (resolution.Status == LinkStatus.Resolved &&
                    string.Equals(resolution.Path, note.Path, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                links.Add(new GraphLink(
                    note.Path,
                    link.Raw,
                    resolution.Status,
                    resolution.Path,
                    link.Anchor,
                    resolution.Candidates));
            }
        }

        return new LinkGraph
        {
            Notes = notes,
            Links = links
                .OrderBy(l => l.Source, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Raw, StringComparer.Ordinal)
                .ToList()
        };
    }

    private static GraphNote ToNote(CorpusDocument document)
    {
        var aliases = document.Content.FrontMatter?.Aliases?
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Select(a => a.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];

        return new GraphNote(
            LinkGraph.NormalizePath(document.FilePath),
            document.Title,
            string.IsNullOrWhiteSpace(document.Id) ? null : document.Id,
            aliases);
    }
}

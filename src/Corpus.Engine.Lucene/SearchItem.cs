using Corpus.Core.Links;
using Lucene.Net.Documents;

namespace Corpus.Engine.Lucene;

/// <summary>
/// One note in the Lucene index. Searchable text is indexed twice: a stemmed field
/// (events → event) for recall, and an exact field for precision. Only the stemmed
/// fields are stored, so the exact copies add little to the index size.
/// </summary>
public class SearchItem
{
    public static class IndexFields
    {
        public const string FilePath = nameof(SearchItem.FilePath);
        public const string FileHash = nameof(SearchItem.FileHash);
        public const string Title = nameof(SearchItem.Title);
        public const string Headings = nameof(SearchItem.Headings);
        public const string Tags = nameof(SearchItem.Tags);
        public const string Body = nameof(SearchItem.Body);

        public const string ExactSuffix = "Exact";
        public const string TitleExact = Title + ExactSuffix;
        public const string HeadingsExact = Headings + ExactSuffix;
        public const string TagsExact = Tags + ExactSuffix;
        public const string BodyExact = Body + ExactSuffix;
    }

    public required string FilePath { get; init; }
    public required string FileHash { get; init; }
    public string Title { get; init; } = "";
    public IReadOnlyList<string> Headings { get; init; } = [];
    public string Body { get; init; } = "";
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Paths are stored with '/' on every OS so they match the link graph.</summary>
    public static string NormalizePath(string path) => LinkGraph.NormalizePath(path);

    public Document ToDocument()
    {
        var doc = new Document
        {
            new StringField(IndexFields.FilePath, NormalizePath(FilePath), Field.Store.YES),
            new StringField(IndexFields.FileHash, FileHash, Field.Store.YES),
            new TextField(IndexFields.Title, Title, Field.Store.YES),
            new TextField(IndexFields.TitleExact, Title, Field.Store.NO),
            new TextField(IndexFields.Body, Body, Field.Store.YES),
            new TextField(IndexFields.BodyExact, Body, Field.Store.NO)
        };

        foreach (var heading in Headings)
        {
            doc.Add(new TextField(IndexFields.Headings, heading, Field.Store.YES));
            doc.Add(new TextField(IndexFields.HeadingsExact, heading, Field.Store.NO));
        }

        foreach (var tag in Tags.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct())
        {
            doc.Add(new TextField(IndexFields.Tags, tag, Field.Store.YES));
            doc.Add(new TextField(IndexFields.TagsExact, tag, Field.Store.NO));
        }

        return doc;
    }

    public static SearchItem From(Document document) => new()
    {
        FilePath = document.Get(IndexFields.FilePath),
        FileHash = document.Get(IndexFields.FileHash),
        Title = document.Get(IndexFields.Title) ?? "",
        Headings = document.GetValues(IndexFields.Headings) ?? [],
        Tags = document.GetValues(IndexFields.Tags) ?? [],
        Body = document.Get(IndexFields.Body) ?? ""
    };
}

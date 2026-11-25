using Lucene.Net.Documents;

namespace Corpus.Engine.Lucene;

public class SearchItem
{
    public required string FilePath { get; init; }
    public required string FileHash { get; init; }
    public string Title { get; init; } = "";
    public List<string> Headings { get; init; } = [];
    public string Body { get; init; } = "";
    public List<string> Tags { get; init; } = [];

    public Document ToDocument()
    {
        var doc = new Document
        {
            new StringField(nameof(FilePath), FilePath, Field.Store.YES),
            new StringField(nameof(FileHash), FileHash, Field.Store.YES),
            new TextField(nameof(Title), Title, Field.Store.YES),
            new TextField(nameof(Body), Body, Field.Store.YES)
        };

        foreach (var heading in Headings)
        {
            doc.Fields.Add(new StringField(nameof(Headings), heading, Field.Store.YES));
        }

        foreach (var tag in Tags)
        {
            doc.Fields.Add(new StringField(nameof(Tags), tag, Field.Store.YES));
        }

        return doc;
    }

    public static SearchItem From(Document document)
    {
        var headings = new List<string>();
        foreach (var field in document.Fields.Where(f => f.Name == nameof(Headings)))
        {
            headings.Add(field.GetStringValue());
        }

        var tags = new List<string>();
        foreach (var field in document.Fields.Where(f => f.Name == nameof(Tags)))
        {
            tags.Add(field.GetStringValue());
        }

        return new SearchItem
        {
            FilePath = document.Get(nameof(FilePath)),
            FileHash = document.Get(nameof(FileHash)),
            Title = document.Get(nameof(Title)),
            Headings = headings,
            Tags = tags,
            Body = document.Get(nameof(Body))
        };
    }
}

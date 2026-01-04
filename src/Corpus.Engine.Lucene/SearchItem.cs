using Lucene.Net.Documents;

namespace Corpus.Engine.Lucene;

public class SearchItem
{
    public required string FilePath { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public List<string> Tags { get; set; } = [];
    
    public Document ToDocument()
    {
        var doc = new Document
        {
            new StringField(nameof(FilePath), FilePath, Field.Store.YES),
            new TextField(nameof(Title), Title, Field.Store.YES),
            new TextField(nameof(Body), Body, Field.Store.YES)
        };

        foreach (var tag in Tags)
        {
            doc.Fields.Add(new StringField(nameof(Tags), tag, Field.Store.YES));
        }

        return doc;
    }
    
    public static SearchItem From(Document document)
    {
        var tags = new List<string>();
        foreach (var field in document.Fields.Where(f => f.Name == nameof(Tags)))
        {
            tags.Add(field.GetStringValue());
        }

        return new SearchItem
        {
            FilePath = document.Get(nameof(FilePath)),
            Title = document.Get(nameof(Title)),
            Tags = tags,
            Body = document.Get(nameof(Body))
        };
    }
}
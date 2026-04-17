using Corpus.Core;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Search.Highlight;
using Lucene.Net.Store;
using Lucene.Net.Util;
using LuceneDirectory = Lucene.Net.Store.Directory;
using OpenMode = Lucene.Net.Index.OpenMode;

namespace Corpus.Engine.Lucene;

public class LuceneEngine : ICorpusEngine
{
    private readonly LuceneVersion _luceneVersion = LuceneVersion.LUCENE_48;

    public void Index(CorpusDocument document, string indexPath)
    {
        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        using var writer = new IndexWriter(indexDir, GetIndexWriterConfig().config);

        writer.AddDocument(new SearchItem
        {
            FilePath = document.FilePath,
            Title = document.Title,
            Body = document.Content.ToSearchContent(),
            Tags = document.Content.FrontMatter.Tags ?? []
        }.ToDocument());

        //Flush and commit the index data to the directory
        writer.Commit();
    }

    public IReadOnlyList<SearchHit> Search(SearchQuery searchQuery, string indexPath)
    {
        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        using var reader = DirectoryReader.Open(indexDir);
        IndexSearcher searcher = new IndexSearcher(reader);

        var analyzer = GetStandardAnalyzer();
        var parser = new MultiFieldQueryParser(
            _luceneVersion,
            [
                nameof(SearchItem.Title),
                nameof(SearchItem.Body),
                nameof(SearchItem.Headings),
                nameof(SearchItem.Tags)
            ],
            analyzer, new Dictionary<string, float>
            {
                { nameof(SearchItem.Title), 4.0f },
                { nameof(SearchItem.Headings), 2.5f },
                { nameof(SearchItem.Tags), 2.0f },
                { nameof(SearchItem.Body), 1.0f }
            }
        );

        Query query;
        try
        {
            query = parser.Parse(searchQuery.Query);
        }
        catch (ParseException)
        {
            // Fallback for invalid query syntax
            query = parser.Parse(QueryParserBase.Escape(searchQuery.Query));
        }

        var topDocs = searcher.Search(query, int.MaxValue);
        var searchHits = GetSnippets(query, topDocs, searcher, analyzer);
        return searchHits;
    }

    private static List<SearchHit> GetSnippets(Query query, TopDocs topDocs, IndexSearcher searcher, Analyzer analyzer)
    {
        var snippets = new List<SearchHit>();
        var scorer = new QueryScorer(query);
        var highlighter = new Highlighter(new SimpleHTMLFormatter("<b>", "</b>"), scorer)
        {
            // Set fragment size (characters)
            TextFragmenter = new SimpleFragmenter(150)
        };

        foreach (var scoreDoc in topDocs.ScoreDocs)
        {
            var doc = searcher.Doc(scoreDoc.Doc);
            var content = doc.Get(nameof(SearchItem.Body));

            // Extract a fragment with highlighting
            using var tokenStream = analyzer.GetTokenStream(nameof(SearchItem.Body), content);
            var snippet = highlighter.GetBestFragments(tokenStream, content, 1, "...");

            // If no highlight was found, use the beginning of the content
            if (string.IsNullOrEmpty(snippet) && !string.IsNullOrEmpty(content))
            {
                snippet = content.Length > 150 ? string.Concat(content.AsSpan(0, 150), "...") : content;
            }

            var searchItem = SearchItem.From(doc);

            snippets.Add(new SearchHit(
                searchItem.FilePath,
                searchItem.Title,
                snippet ?? "",
                scoreDoc.Score
            ));
        }

        return snippets;
    }

    private (IndexWriterConfig config, Analyzer analyzer) GetIndexWriterConfig()
    {
        var standardAnalyzer = GetStandardAnalyzer();
        return (new IndexWriterConfig(_luceneVersion, standardAnalyzer)
        {
            OpenMode = OpenMode.CREATE_OR_APPEND
        }, standardAnalyzer);
    }

    private StandardAnalyzer GetStandardAnalyzer()
    {
        return new StandardAnalyzer(_luceneVersion);
    }
}

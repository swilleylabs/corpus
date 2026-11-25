using Corpus.Core;
using Corpus.Core.IO;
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

public class LuceneEngine(IFileSystem fileSystem) : ICorpusEngine
{
    private const LuceneVersion LuceneVersion = global::Lucene.Net.Util.LuceneVersion.LUCENE_48;

    public bool Index(CorpusDocument document, string indexPath, string newHash)
    {
        // An empty hash means "force": always (re)index.
        if (!string.IsNullOrEmpty(newHash))
        {
            var existing = GetByFilename(document.FilePath, indexPath);
            if (existing is not null &&
                StringComparer.OrdinalIgnoreCase.Equals(existing.FileHash, newHash))
            {
                return false;
            }
        }

        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        using var writer = new IndexWriter(indexDir, GetIndexWriterConfig().config);

        // UpdateDocument deletes every document with this path before adding,
        // so a changed file replaces its old entry instead of duplicating it.
        writer.UpdateDocument(
            new Term(nameof(SearchItem.FilePath), document.FilePath),
            new SearchItem
            {
                FilePath = document.FilePath,
                FileHash = fileSystem.GetSha256Hash(document.Content.Value),
                Title = document.Title,
                Body = document.Content.ToSearchContent(),
                Tags = document.Content.FrontMatter?.Tags ?? []
            }.ToDocument());

        //Flush and commit the index data to the directory
        writer.Commit();
        return true;
    }

    public IReadOnlyList<SearchHit> Search(SearchQuery searchQuery, string indexPath)
    {
        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        using var reader = DirectoryReader.Open(indexDir);
        IndexSearcher searcher = new IndexSearcher(reader);

        var analyzer = GetStandardAnalyzer();
        var parser = new MultiFieldQueryParser(
            LuceneVersion,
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

    private static SearchItem? GetByFilename(string filename, string indexPath)
    {
        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        if (!DirectoryReader.IndexExists(indexDir))
            return null;

        using var reader = DirectoryReader.Open(indexDir);
        IndexSearcher searcher = new IndexSearcher(reader);

        var query = new TermQuery(new Term(nameof(SearchItem.FilePath), filename));
        var topDocs = searcher.Search(query, 1);

        if (topDocs.TotalHits == 0)
            return null;

        var doc = searcher.Doc(topDocs.ScoreDocs[0].Doc);
        var searchItem = SearchItem.From(doc);

        return searchItem;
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
        return (new IndexWriterConfig(LuceneVersion, standardAnalyzer)
        {
            OpenMode = OpenMode.CREATE_OR_APPEND
        }, standardAnalyzer);
    }

    private StandardAnalyzer GetStandardAnalyzer()
    {
        return new StandardAnalyzer(LuceneVersion);
    }
}

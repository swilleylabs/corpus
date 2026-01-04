using Corpus.Core;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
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
            [nameof(SearchItem.Title), nameof(SearchItem.Body)],
            analyzer, new Dictionary<string, float>
            {
                { nameof(SearchItem.Title), 2.0f }, // Boost title field
                { nameof(SearchItem.Body), 1.0f }   // Default boost for body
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
        return topDocs.ScoreDocs.Select(d => new SearchHit(
            reader.Document(d.Doc).Get(nameof(SearchItem.FilePath)), 
            d.Score)
        ).ToList();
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
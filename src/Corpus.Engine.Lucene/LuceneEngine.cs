using Corpus.Core;
using Corpus.Core.IO;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.En;
using Lucene.Net.Analysis.Miscellaneous;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Index;
using Lucene.Net.Queries.Mlt;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Lucene.Net.Search.Highlight;
using Lucene.Net.Store;
using Lucene.Net.Util;
using IndexFields = Corpus.Engine.Lucene.SearchItem.IndexFields;
using LuceneDirectory = Lucene.Net.Store.Directory;
using OpenMode = Lucene.Net.Index.OpenMode;

namespace Corpus.Engine.Lucene;

public class LuceneEngine(IFileSystem fileSystem) : ICorpusEngine
{
    private const LuceneVersion LuceneVersion = global::Lucene.Net.Util.LuceneVersion.LUCENE_48;

    /// <summary>
    /// Bump whenever fields or analysis change. An index written with a different
    /// format is rebuilt by `corpus index` and refused by search.
    /// </summary>
    internal const string IndexFormat = "corpus-lucene-2";
    internal const string FormatFileName = "format.txt";

    private const int SnippetLength = 150;

    // Stemmed fields score higher than their exact twins, so a note containing the
    // exact words scores from both and ranks above one that only shares a stem.
    private static readonly Dictionary<string, float> FieldBoosts = new()
    {
        { IndexFields.Title, 4.0f }, { IndexFields.TitleExact, 2.0f },
        { IndexFields.Headings, 2.5f }, { IndexFields.HeadingsExact, 1.25f },
        { IndexFields.Tags, 2.0f }, { IndexFields.TagsExact, 1.0f },
        { IndexFields.Body, 1.0f }, { IndexFields.BodyExact, 0.5f }
    };

    private static readonly string[] ExactFields =
        [IndexFields.TitleExact, IndexFields.HeadingsExact, IndexFields.TagsExact, IndexFields.BodyExact];

    /// <summary>
    /// Throws <see cref="IndexOutOfDateException"/> for an index in an older format: adding
    /// to it would mix formats, and writing the marker afterwards would hide that it needs a rebuild.
    /// </summary>
    public bool Index(CorpusDocument document, string indexPath, string newHash)
    {
        if (NeedsRebuild(indexPath))
            throw new IndexOutOfDateException();

        // Before the first commit, so an index that exists always has its format marker.
        // Otherwise a reader (the MCP server, `corpus search` while `watch` runs) could see
        // a brand-new index without one and take it for an old format.
        WriteFormatMarker(indexPath);

        var path = SearchItem.NormalizePath(document.FilePath);

        // An empty hash means "force": always (re)index.
        if (!string.IsNullOrEmpty(newHash))
        {
            var existing = GetByFilename(path, indexPath);
            if (existing is not null &&
                StringComparer.OrdinalIgnoreCase.Equals(existing.FileHash, newHash))
            {
                return false;
            }
        }

        using (LuceneDirectory indexDir = FSDirectory.Open(indexPath))
        using (var writer = new IndexWriter(indexDir, new IndexWriterConfig(LuceneVersion, CreateAnalyzer())
               {
                   OpenMode = OpenMode.CREATE_OR_APPEND
               }))
        {
            // UpdateDocument deletes every document with this path before adding,
            // so a changed file replaces its old entry instead of duplicating it.
            writer.UpdateDocument(
                new Term(IndexFields.FilePath, path),
                new SearchItem
                {
                    FilePath = path,
                    FileHash = fileSystem.GetSha256Hash(document.Content.Value),
                    Title = document.Title,
                    Headings = document.Content.GetHeadings(),
                    Body = document.Content.ToSearchContent(),
                    Tags = document.Content.FrontMatter?.Tags ?? []
                }.ToDocument());

            writer.Commit();
        }

        return true;
    }

    public IReadOnlyList<string> RemoveMissing(IEnumerable<string> existingPaths, string indexPath)
    {
        if (!fileSystem.DirectoryExists(indexPath))
            return [];

        // Ordinal: on a case-insensitive disk, renaming Plan.md to plan.md must still
        // remove the "Plan.md" entry, because the note is now indexed as "plan.md".
        var existing = existingPaths.Select(SearchItem.NormalizePath).ToHashSet(StringComparer.Ordinal);

        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        if (!DirectoryReader.IndexExists(indexDir))
            return [];

        List<string> missing;
        using (var reader = DirectoryReader.Open(indexDir))
        {
            missing = IndexedPaths(reader).Where(p => !existing.Contains(p)).Order(StringComparer.Ordinal).ToList();
        }

        if (missing.Count == 0)
            return [];

        using var writer = new IndexWriter(indexDir, new IndexWriterConfig(LuceneVersion, CreateAnalyzer())
        {
            OpenMode = OpenMode.APPEND
        });
        writer.DeleteDocuments(missing.Select(p => new Term(IndexFields.FilePath, p)).ToArray());
        writer.Commit();

        return missing;
    }

    /// <summary>Distinct stored paths of every live document, reading only the path field.</summary>
    private static HashSet<string> IndexedPaths(DirectoryReader reader)
    {
        var liveDocs = MultiFields.GetLiveDocs(reader);
        var fields = new HashSet<string> { IndexFields.FilePath };
        var paths = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < reader.MaxDoc; i++)
        {
            if (liveDocs is not null && !liveDocs.Get(i))
                continue;

            var path = reader.Document(i, fields).Get(IndexFields.FilePath);
            if (path is not null)
                paths.Add(path);
        }

        return paths;
    }

    public bool NeedsRebuild(string indexPath)
    {
        if (!fileSystem.DirectoryExists(indexPath))
            return false;

        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        if (!DirectoryReader.IndexExists(indexDir))
            return false;

        var markerPath = fileSystem.PathCombine(indexPath, FormatFileName);
        return !fileSystem.FileExists(markerPath) ||
               fileSystem.ReadAllText(markerPath).Trim() != IndexFormat;
    }

    public IReadOnlyList<SearchHit> Search(SearchQuery searchQuery, string indexPath)
    {
        if (NeedsRebuild(indexPath))
            throw new IndexOutOfDateException();

        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        if (!DirectoryReader.IndexExists(indexDir))
            return [];

        using var reader = DirectoryReader.Open(indexDir);
        var searcher = new IndexSearcher(reader);
        var analyzer = CreateAnalyzer();

        var query = ParseQuery(searchQuery.Query, analyzer);
        var topDocs = searcher.Search(query, int.MaxValue);
        if (topDocs.TotalHits > 0)
            return ToHits(searcher, topDocs, query, IndexFields.Body, analyzer, fuzzy: false);

        // Nothing matched exactly or by stem: try close spellings, and say so.
        var fuzzyQuery = BuildFuzzyQuery(searchQuery.Query);
        if (fuzzyQuery is null)
            return [];

        topDocs = searcher.Search(fuzzyQuery, int.MaxValue);
        // The highlighter expands fuzzy terms itself against each snippet's text.
        return ToHits(searcher, topDocs, fuzzyQuery, IndexFields.BodyExact, analyzer, fuzzy: true);
    }

    public IReadOnlyList<SearchHit> Related(string path, int limit, string indexPath)
    {
        if (NeedsRebuild(indexPath))
            throw new IndexOutOfDateException();

        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        if (!DirectoryReader.IndexExists(indexDir))
            return [];

        using var reader = DirectoryReader.Open(indexDir);
        var searcher = new IndexSearcher(reader);

        var source = searcher.Search(new TermQuery(new Term(IndexFields.FilePath, SearchItem.NormalizePath(path))), 1);
        if (source.TotalHits == 0)
            return [];
        var sourceDoc = source.ScoreDocs[0].Doc;

        var moreLikeThis = new MoreLikeThis(reader)
        {
            Analyzer = CreateAnalyzer(),
            FieldNames = [IndexFields.Title, IndexFields.Headings, IndexFields.Body, IndexFields.Tags],
            // Personal corpora are small: a word can be distinctive even if it
            // appears once in this note and in only one other note.
            MinTermFreq = 1,
            MinDocFreq = 1,
            MinWordLen = 3,
            MaxQueryTerms = 25,
            ApplyBoost = true
        };

        var query = moreLikeThis.Like(sourceDoc);
        var topDocs = searcher.Search(query, Math.Max(1, limit) + 1);

        return topDocs.ScoreDocs
            .Where(sd => sd.Doc != sourceDoc)
            .Select(sd =>
            {
                var item = SearchItem.From(searcher.Doc(sd.Doc));
                return new SearchHit(item.FilePath, item.Title, Truncate(item.Body), sd.Score);
            })
            .OrderByDescending(h => h.Score)
            .ThenBy(h => h.Path, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, limit))
            .ToList();
    }

    private static Query ParseQuery(string text, Analyzer analyzer)
    {
        var parser = new MultiFieldQueryParser(LuceneVersion, FieldBoosts.Keys.ToArray(), analyzer, FieldBoosts);

        try
        {
            return parser.Parse(text);
        }
        catch (ParseException)
        {
            // Fallback for invalid query syntax
            return parser.Parse(QueryParserBase.Escape(text));
        }
    }

    /// <summary>
    /// Each word of 4+ letters may be off by one letter (two for 8+ letters), and
    /// must start with the same letter. Only exact fields are used: stems of
    /// misspellings are unpredictable.
    /// </summary>
    private static Query? BuildFuzzyQuery(string text)
    {
        var words = Tokenize(text);
        if (words.Count == 0)
            return null;

        var query = new BooleanQuery();
        foreach (var word in words)
        {
            foreach (var field in ExactFields)
            {
                var term = new Term(field, word);
                Query clause = word.Length >= 4
                    ? new FuzzyQuery(term, word.Length >= 8 ? 2 : 1, prefixLength: 1)
                    : new TermQuery(term);
                clause.Boost = FieldBoosts[field];
                query.Add(clause, Occur.SHOULD);
            }
        }

        return query;
    }

    private static List<string> Tokenize(string text)
    {
        using var analyzer = new StandardAnalyzer(LuceneVersion);
        using var stream = analyzer.GetTokenStream(IndexFields.BodyExact, text);
        var termAttribute = stream.AddAttribute<ICharTermAttribute>();

        var words = new List<string>();
        stream.Reset();
        while (stream.IncrementToken())
            words.Add(termAttribute.ToString());
        stream.End();

        return words.Distinct().ToList();
    }

    private static List<SearchHit> ToHits(
        IndexSearcher searcher, TopDocs topDocs, Query query, string highlightField, Analyzer analyzer, bool fuzzy)
    {
        var highlighter = new Highlighter(new SimpleHTMLFormatter("<b>", "</b>"), new QueryScorer(query, highlightField))
        {
            TextFragmenter = new SimpleFragmenter(SnippetLength)
        };

        var hits = new List<SearchHit>();
        foreach (var scoreDoc in topDocs.ScoreDocs)
        {
            var item = SearchItem.From(searcher.Doc(scoreDoc.Doc));

            // The highlight field's analyzer decides which words in the stored body count as matches.
            using var tokenStream = analyzer.GetTokenStream(highlightField, item.Body);
            var snippet = highlighter.GetBestFragments(tokenStream, item.Body, 1, "...");
            if (string.IsNullOrEmpty(snippet))
                snippet = Truncate(item.Body);

            hits.Add(new SearchHit(item.FilePath, item.Title, snippet, scoreDoc.Score, fuzzy));
        }

        return hits;
    }

    private static SearchItem? GetByFilename(string path, string indexPath)
    {
        using LuceneDirectory indexDir = FSDirectory.Open(indexPath);
        if (!DirectoryReader.IndexExists(indexDir))
            return null;

        using var reader = DirectoryReader.Open(indexDir);
        var searcher = new IndexSearcher(reader);

        var topDocs = searcher.Search(new TermQuery(new Term(IndexFields.FilePath, path)), 1);
        return topDocs.TotalHits == 0 ? null : SearchItem.From(searcher.Doc(topDocs.ScoreDocs[0].Doc));
    }

    private void WriteFormatMarker(string indexPath)
    {
        var markerPath = fileSystem.PathCombine(indexPath, FormatFileName);
        if (fileSystem.FileExists(markerPath) && fileSystem.ReadAllText(markerPath).Trim() == IndexFormat)
            return;

        // Written before Lucene first opens the folder, so create it here.
        fileSystem.CreateDirectory(indexPath);
        fileSystem.WriteAllTextAtomic(markerPath, IndexFormat); // a half-written marker would read as an old format
    }

    private static string Truncate(string text) =>
        text.Length > SnippetLength ? string.Concat(text.AsSpan(0, SnippetLength), "...") : text;

    /// <summary>English stemming for the main fields, the standard analyzer for "*Exact" fields.</summary>
    internal static Analyzer CreateAnalyzer()
    {
        var standard = new StandardAnalyzer(LuceneVersion);
        var exact = ExactFields.ToDictionary(f => f, Analyzer (_) => standard);

        return new PerFieldAnalyzerWrapper(new EnglishAnalyzer(LuceneVersion), exact);
    }
}

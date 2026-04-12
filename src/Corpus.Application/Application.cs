using Corpus.Application.Commands;
using Corpus.Core;
using Corpus.Engine.Lucene;

namespace Corpus.Application;

public class Application
{
    public static int Run(string[] args)
    {
        var engine = new LuceneEngine();
        var markdownParser = new MarkdownParser();

        var commands = new List<ICommand>
        {
            new InitCommand(new CorpusInitializer()),
            new IndexCommand(engine, markdownParser),
            new SearchCommand(engine),
            new OpenCommand(),
            new NewCommand(markdownParser)
        };

        var commandParser = new CommandParser(commands);
        return commandParser.Parse(args);
    }
}
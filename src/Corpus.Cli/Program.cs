using Corpus.Cli;
using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Engine.Lucene;

var engine = new LuceneEngine();
var markdownParser = new MarkdownParser();

var commands = new List<ICommand>
{
    new InitCommand(new CorpusInitializer()),
    new IndexCommand(engine, markdownParser),
    new SearchCommand(engine),
    new OpenCommand(),
    new NewCommand(engine, markdownParser),
    new WatchCommand()
};

var commandParser = new CommandParser(commands);
return commandParser.Parse(args);

using Corpus.Cli;
using Corpus.Cli.Commands;
using Corpus.Core;
using Corpus.Core.IO;
using Corpus.Engine.Lucene;
using Console = Corpus.Core.IO.Console;

var console = new Console();
var fileSystem = new FileSystem();
var engine = new LuceneEngine(fileSystem);
var markdownParser = new MarkdownParser();

var commands = new List<ICommand>
{
    new InitCommand(console, fileSystem, new CorpusInitializer()),
    new IndexCommand(console, fileSystem, engine, markdownParser),
    new SearchCommand(console, fileSystem, engine),
    new OpenCommand(console, fileSystem),
    new NewCommand(console, fileSystem, engine, markdownParser),
    new WatchCommand(console, fileSystem, engine, markdownParser),
    new LinksCommand(console, fileSystem),
    new BacklinksCommand(console, fileSystem),
    new RelatedCommand(console, fileSystem, engine),
    new DoctorCommand(console, fileSystem, engine, markdownParser),
    new StatsCommand(console, fileSystem, engine, markdownParser),
    new SiteCommand(console, fileSystem, engine, markdownParser),
    new McpCommand(fileSystem)
};

var commandParser = new CommandParser(commands, console);
return commandParser.Parse(args);

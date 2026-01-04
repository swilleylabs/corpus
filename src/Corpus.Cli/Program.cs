using Corpus.Cli;
using Corpus.Cli.Commands;

var commands = new List<ICommand>
{
    new InitCommand(),
    new IndexCommand()
};
var commandParser = new CommandParser(commands);
return commandParser.Parse(args);
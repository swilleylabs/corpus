using Corpus.Cli;
using Corpus.Cli.Commands;

var commands = new List<ICommand>
{
    new InitCommand()
};
var commandParser = new CommandParser(commands);
return commandParser.Parse(args);
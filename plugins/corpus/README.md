# Corpus plugin for Claude Code

Skills that let Claude Code work with your Corpus notes through the read-only `corpus mcp` server.

| Skill | Use it to | Changes files? |
|---|---|---|
| `/corpus:ask` | Answer "what do my notes say about X", citing note paths | No |
| `/corpus:suggest-links` | Find `[[links]]` a note is missing | Only the links you approve, in that one note |
| `/corpus:capture` | Save something from the conversation as a new, linked note | One new note, after you confirm |
| `/corpus:health` | Report broken and ambiguous links, orphan notes, and a stale index | No |

You don't have to type the slash commands: Claude picks a skill when your request matches it, e.g. "what did I write about retries?" uses `ask`.

Corpus calls no model and makes no network calls. The only place your note text goes is the Claude client that reads it through the MCP server.

## Setup

### 1. Index your notes

From this repository:

```bash
dotnet build src/Corpus.Cli
```

Then, in your notes folder (once per corpus):

```bash
dotnet /path/to/corpus/src/Corpus.Cli/bin/Debug/net10.0/corpus.dll init
```

```bash
dotnet /path/to/corpus/src/Corpus.Cli/bin/Debug/net10.0/corpus.dll index
```

Run `index` again whenever notes change, or leave `corpus watch` running in your notes folder to keep the index current as you edit. The skills tell you when the index looks out of date.

### 2. Register the MCP server as `corpus`

The skills expect the server to be named `corpus`, so their tools are `mcp__corpus__search` and so on.

```bash
claude mcp add --scope user corpus -- dotnet /path/to/corpus/src/Corpus.Cli/bin/Debug/net10.0/corpus.dll mcp --root ~/knowledge
```

Check it with `claude mcp list`. If you use a different name, the skills still work, but Claude Code will ask permission for each tool call instead of using the skills' pre-approved read-only tools.

### 3. Install the plugin

In Claude Code:

```
/plugin marketplace add swilleylabs/corpus
```

```
/plugin install corpus@corpus
```

**If plugin marketplaces aren't allowed in your environment,** copy the skills in as personal skills instead. They work the same, without the `corpus:` prefix (`/ask`, `/capture`, ...):

```bash
cp -R plugins/corpus/skills/* ~/.claude/skills/
```

Check with your Claude Code admin that local MCP servers are allowed before relying on this at work.

## What the skills are allowed to do

- `ask`, `suggest-links`, and `health` pre-approve only the corpus MCP tools, which are all read-only.
- `suggest-links` proposes links and edits the one note only after you pick which to add.
- `capture` shows you the new note and its path before writing, and never changes existing notes.
- Nothing runs `corpus index` for you, because indexing adds front matter to notes. The skills tell you when to run it.

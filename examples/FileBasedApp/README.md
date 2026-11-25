# File-based app example

[`search.cs`](search.cs) is a single C# file that uses the Corpus libraries directly. It's a
[.NET 10 file-based app](https://learn.microsoft.com/dotnet/core/sdk/file-based-apps), so there's no
project file to set up.

It searches an existing corpus, ranks the results the same way `corpus search` does (text
relevance boosted by backlinks, with each score explained), then lists the notes that link to
the top result and the notes most similar to it.

```bash
dotnet run examples/FileBasedApp/search.cs -- ~/knowledge "event sourcing"
```

```
1. Event Sourcing  (event-sourcing.md)  text 1.08 × links 1.33 (2 backlinks) = 1.43
2. CQRS  (cqrs.md)  text 0.09 × links 1.00 (0 backlinks) = 0.09
3. Orleans  (orleans.md)  text 0.07 × links 1.00 (0 backlinks) = 0.07

Linked from event-sourcing.md: cqrs.md, orleans.md
Similar to event-sourcing.md: orleans.md, cqrs.md
```

It only reads. Index the corpus first with `corpus index`, or keep `corpus watch` running.

## Using it outside this repository

The `#:project` line builds against the Corpus source in this repository, so the example always
matches the current code. To use the published libraries instead, replace it with a package
reference to a release that has the APIs it uses (1.1.0 or later):

```csharp
#:package SwilleyLabs.Corpus.Engine.Lucene@1.1.0
```

To use Corpus from the command line rather than from code, install the `corpus` command instead;
see [Getting Started](../../README.md#getting-started).

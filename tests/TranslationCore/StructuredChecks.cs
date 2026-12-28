using MarkdownReader.Translation;

internal static class StructuredChecks
{
    private static async Task<string> Translate(string source)
    {
        var session = new TranslationSession();
        session.SetDocument(new("structure", source));
        using var provider = new PreviewProvider();
        return (await session.TranslateAsync(provider, new("en", "fa"), PreviewProvider.Directions)).Markdown;
    }

    internal static async Task<Dictionary<string,string>> RunAsync()
    {
        const string original = """
            # Guide

            ```priority-bars
            [{"label":"Hello","level":4,"rating":"Very high","metadata":{"label":"Hello"}}]
            ```

            ```roadmap
            [{"id":"M1","title":"Introduction","description":"Hello world"}]
            ```

            ```mermaid
            flowchart LR
              A["Hello"] --> B["World"]
            ```
            """;
        var translated = await Translate(original);
        var expected = original.Replace("# Guide", "# راهنما").Replace("\"Hello\",\"level", "\"سلام\",\"level")
            .Replace("Introduction", "مقدمه").Replace("Hello world", "سلام جهان")
            .Replace("A[\"Hello\"] --> B[\"World\"]", "A[\"سلام\"] --> B[\"جهان\"]");
        if (expected != translated) throw new Exception("Structured reconstruction mismatch");
        string ambiguous = original.Replace("flowchart LR", "flowchart LR\n  click A \"https://example.org\"");
        if (!(await Translate(ambiguous)).Contains("A[\"Hello\"] --> B[\"World\"]"))
            throw new Exception("Unsupported flowchart was modified");
        string collision = original.Replace("{\"label\":\"Hello\",\"level", "{\"label\":\"سلام\",\"level\":1,\"rating\":\"Low\"},{\"label\":\"Hello\",\"level");
        try { await Translate(collision); throw new Exception("Duplicate translated priority label accepted"); }
        catch (InvalidDataException) { }
        return new() { ["original"] = original, ["translated"] = translated };
    }
}

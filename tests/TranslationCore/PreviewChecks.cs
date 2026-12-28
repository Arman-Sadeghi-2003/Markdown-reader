using MarkdownReader.Translation;

internal static class PreviewChecks
{
    internal static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("translation-export-").FullName;
        try
        {
            var source = Path.Combine(root, "original.md");
            var directory = Directory.CreateDirectory(Path.Combine(root, "export")).FullName;
            var target = Path.Combine(directory, "original.fa.md");
            const string text = "# Guide\n\nHello world\n\n![Figure](local.png)";
            await File.WriteAllTextAsync(source, text);
            await File.WriteAllBytesAsync(Path.Combine(root, "local.png"), [1,2,3]);
            var session = new TranslationSession();
            session.SetDocument(new("one", text));
            int progress = 0;
            using var provider = new PreviewProvider { Progress = (n, _) => progress = n };
            var result = await session.TranslateAsync(provider, new("en","fa"), PreviewProvider.Directions);
            if (progress != 3 || provider.Changed != 2 || !result.Markdown.StartsWith("# راهنما"))
                throw new Exception("Mock preview or progress mismatch");
            const string unmatched = "hello this is test";
            session.SetDocument(new("unmatched", unmatched));
            var unchanged = await session.TranslateAsync(provider, new("en","fa"), PreviewProvider.Directions);
            if (unchanged.ProviderId != "offline-preview" || unchanged.ChangedSegments != 0 || unchanged.Markdown != unmatched)
                throw new Exception("Unexpected offline demo result for an unmatched sentence");
            await MarkdownSave.SaveAsync(source, target, result.Markdown, count => count == 1, () => true);
            if (await File.ReadAllTextAsync(target) != result.Markdown || await File.ReadAllTextAsync(source) != text ||
                !(await File.ReadAllBytesAsync(Path.Combine(directory, "local.png"))).SequenceEqual(new byte[] {1,2,3}))
                throw new Exception("Export mismatch");
            try { await MarkdownSave.SaveAsync(source, source, result.Markdown, _ => true, () => true); throw new Exception("Source overwritten"); }
            catch (IOException) { }
            var declined = Path.Combine(directory, "declined.md");
            try { await MarkdownSave.SaveAsync(source, declined, text, _ => false, () => true); throw new Exception("Decline ignored"); }
            catch (OperationCanceledException) { }
            if (File.Exists(declined)) throw new Exception("Partial save after decline");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("Mock preview and Markdown export checks passed.");
    }
}

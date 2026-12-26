using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

var source = File.ReadAllText(args[0]);
var replacements = new Dictionary<string, string>
{
    ["Guide"] = "راهنما", [" Read this"] = " می‌خوانم", ["Status"] = "الحالة",
    ["日本語"] = "中文", ["Figure"] = "شکل", ["Repeat"] = "تکرار"
};
var expectedCounts = new[] {2, 1, 1, 1, 1, 1};
var parser = new MarkdownPipelineBuilder().UsePipeTables().UseTaskLists().UsePreciseSourceLocation().Build();
var document = Markdown.Parse(source, parser);
var edits = document.Descendants<LiteralInline>()
    .Where(node => replacements.ContainsKey(node.Content.ToString())).ToList();
foreach (var (word, expected) in replacements.Keys.Zip(expectedCounts))
    if (edits.Count(node => node.Content.ToString() == word) != expected)
        throw new InvalidDataException($"Unexpected number of spans for {word}");
var variant = source;
foreach (var node in edits.OrderByDescending(node => node.Span.Start))
{
    var word = node.Content.ToString();
    var span = node.Span;
    var slice = source.Substring(span.Start, span.Length);
    if (slice != word && slice.Trim() == word)
        span = new SourceSpan(span.Start + slice.IndexOf(word, StringComparison.Ordinal), span.Start + slice.IndexOf(word, StringComparison.Ordinal) + word.Length - 1);
    if (source.Substring(span.Start, span.Length) != word)
        throw new InvalidDataException($"Source mismatch for '{word}' at {span}: '{slice}'");
    variant = variant.Remove(span.Start, span.Length).Insert(span.Start, replacements[word]);
}
// Explicit fixture anchor map. T1 must derive it from actual viewer heading IDs.
Console.OutputEncoding = new System.Text.UTF8Encoding(false);
Console.Write(variant.Replace("](#guide-1)", "](#راهنما-1)"));




using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownReader.Translation;

internal enum SourceMode { Markdown, PlainText, Compatibility }
internal sealed record SourceEdit(int Start, string Text);
internal sealed record ProtectedRange(int Start, int Length);
internal sealed record TranslationPlan(IReadOnlyList<SourceEdit> Edits, IReadOnlyList<ProtectedRange> Preserved)
{
    private static readonly MarkdownPipeline Parser = new MarkdownPipelineBuilder()
        .UseYamlFrontMatter().UsePipeTables().UseTaskLists().UseEmphasisExtras().UsePreciseSourceLocation().Build();
    private static readonly Regex Prose = new(@"\A[\p{L}\p{M}\u200C][\p{L}\p{M}\u200C ,،;؛?!؟。.]*\z",
        RegexOptions.NonBacktracking);
    private static bool Safe(string value) => Prose.IsMatch(value) && !value.Contains("..") &&
        !Regex.IsMatch(value, @"\p{L}\.\p{L}");

    internal static TranslationPlan Create(DocumentSnapshot doc, CancellationToken token)
    {
        var source = doc.Source;
        if (Encoding.UTF8.GetByteCount(source) > 1024 * 1024)
            throw new InvalidDataException("Translation input exceeds one MiB.");
        var edits = new List<SourceEdit>();
        void Add(int start, string raw)
        {
            token.ThrowIfCancellationRequested();
            var text = raw.Trim();
            if (text.Length == 0 || !Safe(text)) return;
            start += raw.Length - raw.TrimStart().Length;
            if (edits.Count == 10_000) throw new InvalidDataException("Too many segments.");
            edits.Add(new(start, text));
        }
        if (doc.Mode == SourceMode.PlainText)
        {
            foreach (Match line in Regex.Matches(source, @"[^\r\n]+")) Add(line.Index, line.Value);
        }
        else if (doc.Mode == SourceMode.Markdown)
        {
            var tree = Markdown.Parse(source, Parser);
            // Keep heading IDs stable whenever a local destination may reference them.
            var retainHeadings = tree.Descendants<LinkInline>().Any(link =>
                Uri.UnescapeDataString(link.Url ?? "").StartsWith('#'));
            var htmlBlocks = tree.Descendants<LeafBlock>().Where(block => block.Inline?.Descendants<HtmlInline>().Any() == true).ToHashSet();
            foreach (var literal in tree.Descendants<LiteralInline>())
            {
                token.ThrowIfCancellationRequested();
                var container = literal.Parent;
                bool skip = false;
                while (container != null)
                {
                    if (container is LinkInline { Reference: not null } ||
                        (container.ParentBlock != null && htmlBlocks.Contains(container.ParentBlock)) ||
                        (retainHeadings && container.ParentBlock is HeadingBlock))
                    { skip = true; break; }
                    container = container.Parent;
                }
                if (skip) continue;
                var span = literal.Span;
                var raw = source.Substring(span.Start, span.Length);
                if (raw.Trim() == literal.Content.ToString().Trim()) Add(span.Start, raw);
            }
        }
        var preserved = new List<ProtectedRange>();
        int end = 0;
        foreach (var edit in edits)
        {
            if (edit.Start < end) throw new InvalidDataException("Overlapping source spans.");
            if (edit.Start > end) preserved.Add(new(end, edit.Start - end));
            end = edit.Start + edit.Text.Length;
        }
        if (end < source.Length) preserved.Add(new(end, source.Length - end));
        return new(edits, preserved);
    }

    internal string Reconstruct(DocumentSnapshot doc, IReadOnlyList<Segment> results, CancellationToken token)
    {
        var output = new StringBuilder(doc.Source.Length);
        int end = 0;
        for (int i = 0; i < Edits.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var edit = Edits[i];
            var text = results[i].Text;
            if (text.Length > edit.Text.Length * 8 + 64 || !Safe(text) || text != text.Trim())
                throw new InvalidDataException("Unsupported replacement syntax or expansion.");
            output.Append(doc.Source, end, edit.Start - end).Append(text);
            end = edit.Start + edit.Text.Length;
        }
        var result = output.Append(doc.Source, end, doc.Source.Length - end).ToString();
        if (doc.Mode == SourceMode.Markdown && !Fingerprint(doc.Source).SequenceEqual(Fingerprint(result)))
            throw new InvalidDataException("Translation changed Markdown structure.");
        return result;
    }

    private static IEnumerable<string> Fingerprint(string source) =>
        Markdown.Parse(source, Parser).Descendants().Select(node => node switch
        {
            HeadingBlock heading => $"heading:{heading.Level}",
            LinkInline link => $"link:{link.IsImage}:{link.Url}:{link.Title}",
            CodeInline code => "code:" + code.Content,
            _ => node.GetType().Name
        });
}


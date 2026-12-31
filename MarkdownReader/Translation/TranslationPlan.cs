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
internal sealed record TranslationPlan(IReadOnlyList<SourceEdit> Edits, IReadOnlyList<ProtectedRange> Preserved, bool ApiPipeline = false)
{
    private static readonly MarkdownPipeline Parser = new MarkdownPipelineBuilder()
        .UseYamlFrontMatter().UsePipeTables().UseTaskLists().UseEmphasisExtras().UsePreciseSourceLocation().Build();
    private static readonly Regex Prose = new(@"\A[\p{L}\p{M}\u200C][\p{L}\p{M}\u200C ,،;؛?!؟。.]*\z",
        RegexOptions.NonBacktracking);
    private static bool Safe(string value) => Prose.IsMatch(value) && !value.Contains("..") &&
        !Regex.IsMatch(value, @"\p{L}\.\p{L}");

    private static readonly Regex ApiPunctuation = new("""\A[\p{L}\p{M}\u200C ,،;؛?!؟。.:()"'‘’“”«»…–—-]+\z""",
        RegexOptions.NonBacktracking);
    private static readonly Regex Letter = new(@"\p{L}", RegexOptions.NonBacktracking);
    private static readonly Regex DottedOrQualifiedWord = new(@"\p{L}(?:\.|:+)\p{L}", RegexOptions.NonBacktracking);
    private static bool SafeApi(string value) => ApiPunctuation.IsMatch(value) && !DottedOrQualifiedWord.IsMatch(value);

    internal static bool IsSafeReplacement(string source, string replacement, bool apiPipeline = true) =>
        replacement.Length <= source.Length * 8 + 64 && replacement == replacement.Trim() &&
        (apiPipeline ? SafeApi(replacement) && Letter.IsMatch(replacement) : Safe(replacement));

    // Keep an ambiguous literal intact when its casing suggests a programming identifier.
    private static readonly Regex Identifier = new(@"[a-z][A-Z]|[A-Z]{2}", RegexOptions.NonBacktracking);
    private static readonly Regex Call = new(@"\p{L}\(", RegexOptions.NonBacktracking);
    private static readonly Regex QuotedPath = new("""["“](?:[\\/]|[^\s"“”]+[\\/])[^"“”\r\n]+["”]""",
        RegexOptions.NonBacktracking);

    internal static TranslationPlan Create(DocumentSnapshot doc, CancellationToken token, bool apiPipeline = false)
    {
        var source = doc.Source;
        if (Encoding.UTF8.GetByteCount(source) > 1024 * 1024)
            throw new InvalidDataException("Translation input exceeds one MiB.");
        var edits = new List<SourceEdit>();
        void AddProse(int start, string raw)
        {
            token.ThrowIfCancellationRequested();
            var text = raw.Trim();
            if (apiPipeline ? !SafeApi(text) || !Letter.IsMatch(text) : !Safe(text)) return;
            start += raw.Length - raw.TrimStart().Length;
            if (edits.Count == 10_000) throw new InvalidDataException("Too many segments.");
            edits.Add(new(start, text));
        }
        void Add(int start, string raw)
        {
            if (!apiPipeline)
            {
                AddProse(start, raw);
                return;
            }
            int begin = 0;
            var path = QuotedPath.Match(raw);
            // Preserve protected tokens and non-space separators in the source, between editable ranges.
            foreach (Match word in Regex.Matches(raw, @"[^\S ]+|\S+"))
            {
                token.ThrowIfCancellationRequested();
                while (path.Success && path.Index + path.Length <= word.Index) path = path.NextMatch();
                bool insidePath = path.Success && path.Index < word.Index + word.Length;
                if (!insidePath && SafeApi(word.Value) && !Identifier.IsMatch(word.Value) && !Call.IsMatch(word.Value)) continue;
                AddProse(start + begin, raw[begin..word.Index]);
                begin = word.Index + word.Length;
            }
            AddProse(start + begin, raw[begin..]);
        }
        if (doc.Mode == SourceMode.PlainText)
        {
            foreach (Match line in Regex.Matches(source, @"[^\r\n]+"))
            {
                token.ThrowIfCancellationRequested();
                // Plain text has no parsed inline nodes to isolate code, math or HTML.
                if (!apiPipeline || line.Value.IndexOfAny(['`', '$', '<', '>']) < 0) Add(line.Index, line.Value);
            }
        }
        else if (doc.Mode == SourceMode.Markdown)
        {
            var tree = Markdown.Parse(source, Parser);
            if (!apiPipeline)
                foreach (var fence in tree.Descendants<FencedCodeBlock>()) StructuredLabels.Read(fence, source, Add);
            // Keep heading IDs stable whenever a local destination may reference them.
            var retainHeadings = tree.Descendants<LinkInline>().Any(link =>
                Uri.UnescapeDataString(link.Url ?? "").StartsWith('#'));
            var protectedBlocks = tree.Descendants<LeafBlock>().Where(block => block.Inline?.Descendants<HtmlInline>().Any() == true).ToHashSet();
            // Markdig can split prose inside an unrecognised math expression across inline nodes.
            if (apiPipeline)
                foreach (var block in tree.Descendants<LeafBlock>().Where(b => b.Inline != null))
                    if (source.AsSpan(block.Span.Start, block.Span.Length).Contains('$'))
                        protectedBlocks.Add(block);
            foreach (var literal in tree.Descendants<LiteralInline>())
            {
                token.ThrowIfCancellationRequested();
                var container = literal.Parent;
                bool skip = false;
                while (container != null)
                {
                    if (container is LinkInline { Reference: not null } ||
                        (apiPipeline && container is EmphasisInline emphasis && EmbeddedInToken(source, emphasis.Span)) ||
                        (container.ParentBlock != null && protectedBlocks.Contains(container.ParentBlock)) ||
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
        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        var preserved = new List<ProtectedRange>();
        int end = 0;
        foreach (var edit in edits)
        {
            if (edit.Start < end) throw new InvalidDataException("Overlapping source spans.");
            if (edit.Start > end) preserved.Add(new(end, edit.Start - end));
            end = edit.Start + edit.Text.Length;
        }
        if (end < source.Length) preserved.Add(new(end, source.Length - end));
        return new(edits, preserved, apiPipeline);
    }

    private static bool EmbeddedInToken(string source, SourceSpan span)
    {
        static bool TokenCharacter(char c) => char.IsLetterOrDigit(c) || c is '/' or '\\' or '_' or '-' or '.';
        return (span.Start > 0 && TokenCharacter(source[span.Start - 1])) ||
            (span.End + 1 < source.Length && TokenCharacter(source[span.End + 1]));
    }

    internal string Reconstruct(DocumentSnapshot doc, IReadOnlyList<Segment> results, CancellationToken token)
    {
        if (results.Count != Edits.Count) throw new InvalidDataException("Incomplete translation.");
        var output = new StringBuilder(doc.Source.Length);
        int end = 0;
        for (int i = 0; i < Edits.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var edit = Edits[i];
            if (results[i].Id != i) throw new InvalidDataException("Segment does not match the source span.");
            var text = results[i].Text;
            if (!IsSafeReplacement(edit.Text, text, ApiPipeline))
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
            FencedCodeBlock fence => $"fence:{fence.Info}:{StructuredLabels.Read(fence, source, (_, _) => { })}",
            HeadingBlock heading => $"heading:{heading.Level}",
            LinkInline link => $"link:{link.IsImage}:{link.Url}:{link.Title}",
            CodeInline code => "code:" + code.Content,
            _ => node.GetType().Name
        });
}


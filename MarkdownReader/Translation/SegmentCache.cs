using System.Security.Cryptography;
using System.Text;

namespace MarkdownReader.Translation;

internal sealed record CacheScope(string Provider, string Revision, string Account, string Options = "default");
internal interface ISessionCacheProvider
{
    CacheScope CacheScope { get; }
}

internal sealed record SegmentKey(CacheScope Scope, LanguagePair Pair, SourceMode Mode, string TextHash,
    string BeforeHash, string AfterHash, string Pipeline)
{
    internal static SegmentKey Create(CacheScope scope, LanguagePair pair, DocumentSnapshot doc, SourceEdit edit,
        SegmentContext? context = null, bool apiPipeline = false)
    {
        const int radius = 128;
        var start = Math.Max(0, edit.Start - radius);
        var end = edit.Start + edit.Text.Length;
        var before = Digest(doc.Source[start..edit.Start]);
        var after = Digest(doc.Source.Substring(end, Math.Min(radius, doc.Source.Length - end)));
        // Eligibility can depend on Markdown outside the immediate context radius.
        if (context != null)
        {
            before = Digest(before + context.Before);
            after = Digest(after + context.After);
        }
        return new(scope, pair, doc.Mode, Digest(edit.Text), before, after,
            apiPipeline ? "markdig-0.36.2/api-plan-3" : "markdig-0.36.2/plan-2");
    }

    private static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

// Access under the owning session's gate. FIFO bounds both payload size and metadata.
internal sealed class SegmentCache(TimeProvider? clock = null)
{
    private readonly Dictionary<SegmentKey, string> entries = new();
    private readonly Queue<(SegmentKey Key, DateTimeOffset Expires)> order = new();
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private int characters;
    internal bool TryGet(SegmentKey key, out string? text)
    {
        Trim();
        return entries.TryGetValue(key, out text);
    }
    internal void Add(SegmentKey key, string text)
    {
        Trim();
        if (text.Length > 1_000_000 || !entries.TryAdd(key, text)) return;
        order.Enqueue((key, time.GetUtcNow().AddDays(30)));
        characters += text.Length;
        Trim();
    }

    private void Trim()
    {
        var now = time.GetUtcNow();
        while (order.TryPeek(out var first) && (first.Expires <= now || order.Count > 4096 || characters > 1_000_000))
        {
            var oldest = order.Dequeue().Key;
            characters -= entries[oldest].Length;
            entries.Remove(oldest);
        }
    }
}

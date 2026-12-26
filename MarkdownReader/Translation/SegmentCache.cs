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
    internal static SegmentKey Create(CacheScope scope, LanguagePair pair, DocumentSnapshot doc, SourceEdit edit)
    {
        const int radius = 128;
        var start = Math.Max(0, edit.Start - radius);
        var end = edit.Start + edit.Text.Length;
        return new(scope, pair, doc.Mode, Digest(edit.Text), Digest(doc.Source[start..edit.Start]),
            Digest(doc.Source.Substring(end, Math.Min(radius, doc.Source.Length - end))), "markdig-0.36.2/plan-1");
    }

    private static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

// Access under the owning session's gate. FIFO bounds both payload size and metadata.
internal sealed class SegmentCache
{
    private readonly Dictionary<SegmentKey, string> entries = new();
    private readonly Queue<SegmentKey> order = new();
    private int characters;
    internal bool TryGet(SegmentKey key, out string? text) => entries.TryGetValue(key, out text);
    internal void Add(SegmentKey key, string text)
    {
        if (text.Length > 1_000_000 || !entries.TryAdd(key, text)) return;
        order.Enqueue(key);
        characters += text.Length;
        while (order.Count > 4096 || characters > 1_000_000)
        {
            var oldest = order.Dequeue();
            characters -= entries[oldest].Length;
            entries.Remove(oldest);
        }
    }
}

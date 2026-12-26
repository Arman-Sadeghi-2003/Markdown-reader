using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace MarkdownReader.Translation;

// The T3 preview exercises the Azure wire format entirely in memory.
internal sealed class PreviewProvider : ITranslationProvider, ISessionCacheProvider, IDisposable
{
    internal static readonly HashSet<LanguagePair> Directions = [new("en", "fa"), new("fa", "en")];
    private readonly AzureTranslator adapter = new(() => "offline-fixture", null, new Handler());
    internal int Changed { get; private set; }
    internal Action<int, int>? Progress { get; init; }
    public CacheScope CacheScope { get; } = new("offline-preview", "fixture-1", "local");
    public async Task<ProviderCapabilities> DiscoverAsync(CancellationToken token)
    {
        var capabilities = await adapter.DiscoverAsync(token);
        return capabilities with { ProviderId = CacheScope.Provider, Revision = CacheScope.Revision };
    }

    public async Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken token)
    {
        var result = new List<Segment>();
        foreach (var group in batch.Segments.Chunk(20))
        {
            token.ThrowIfCancellationRequested();
            // The mock has no remote service quota. Keep each HTTP body within the adapter limits.
            foreach (var segment in group)
            {
                var response = await adapter.TranslateAsync(batch with { Segments = [segment] }, token);
                result.Add(response.Segments[0]);
                if (response.Segments[0].Text != segment.Text) Changed++;
            }
            Progress?.Invoke(result.Count, batch.Segments.Count);
        }
        return new(batch.OperationId, result);
    }

    private sealed class Handler : HttpMessageHandler
    {
        private static readonly Dictionary<string,string> English = new(StringComparer.OrdinalIgnoreCase)
        { ["Hello"] = "سلام", ["World"] = "جهان", ["Hello world"] = "سلام جهان", ["Guide"] = "راهنما", ["Introduction"] = "مقدمه" };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            if (req.Method == HttpMethod.Get)
                return Json("""{"translation":{"en":{},"fa":{}}}""");
            using var input = JsonDocument.Parse(await req.Content!.ReadAsStringAsync(token));
            var target = req.RequestUri!.Query.Contains("to=fa") ? "fa" : "en";
            var rows = input.RootElement.EnumerateArray().Select(row =>
            {
                var source = row.GetProperty("text").GetString()!;
                var text = target == "fa" ? English.GetValueOrDefault(source, source) :
                    English.FirstOrDefault(entry => entry.Value == source).Key ?? source;
                return new { translations = new[] { new { text, to = target } } };
            });
            return Json(JsonSerializer.Serialize(rows));
        }
        private static HttpResponseMessage Json(string content) => new(HttpStatusCode.OK)
            { Content = new StringContent(content, Encoding.UTF8, "application/json") };
    }
    public void Dispose() => adapter.Dispose();
}

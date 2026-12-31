using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace MarkdownReader.Translation;

internal sealed record OllamaCloudDisclosure(Guid OperationId, LanguagePair Pair, string Model,
    int Requests, int EstimatedTokens, int TokenBudget);

internal sealed class OllamaCloudTranslationProvider : ITranslationProvider, ISessionCacheProvider, IDisposable
{
    internal const string Endpoint = "https://ollama.com/v1/chat/completions";
    internal const int MaxJobBudget = 10_000_000;
    private static readonly ProviderCapabilities Manifest = new("ollama-cloud", "chat-v1", OllamaChatClient.Directions, false);

    internal static IReadOnlySet<LanguagePair> Directions => Manifest.Pairs;
    internal static bool ValidModel(string model) => OllamaChatClient.ValidModel(model);
    internal static bool ValidKey(string key) =>
        key.Length is > 0 and <= 2048 &&
        key.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '~' or '+' or '/' or '=' or '-');
    internal Action<int, int>? Progress { get; set; }
    public CacheScope CacheScope { get; }

    private readonly OllamaChatClient chat;
    private readonly string model;
    private readonly int tokenBudget;
    private readonly Func<OllamaCloudDisclosure, CancellationToken, Task<bool>> consent;

    internal OllamaCloudTranslationProvider(string key, string model, int tokenBudget,
        Func<OllamaCloudDisclosure, CancellationToken, Task<bool>> consent, HttpMessageHandler? handler = null,
        TimeSpan? requestTimeout = null)
    {
        if (!ValidKey(key) || !ValidModel(model) || tokenBudget is < 1 or > MaxJobBudget)
            throw new OllamaTranslationException(OllamaFailure.Input);
        this.model = model;
        this.tokenBudget = tokenBudget;
        this.consent = consent;
        CacheScope = new(Manifest.ProviderId, Manifest.Revision,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))), Endpoint + "|" + model);
        chat = new(new Uri(Endpoint), key, requestTimeout ?? TimeSpan.FromSeconds(45), handler);
    }

    public Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return Task.FromResult(Manifest);
    }

    public Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation) =>
        chat.TranslateAsync(batch, model, tokenBudget,
            (count, estimate, token) => consent(new(batch.OperationId, batch.Pair, model, count, estimate, tokenBudget), token),
            Progress, cancellation);

    public void Dispose() => chat.Dispose();
}

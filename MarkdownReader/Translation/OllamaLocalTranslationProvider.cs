using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace MarkdownReader.Translation;

internal sealed record OllamaLocalDisclosure(Uri Endpoint, string Model, int Requests);

internal sealed class OllamaLocalTranslationProvider : ITranslationProvider, ISessionCacheProvider, IDisposable
{
    internal const string DefaultBaseUrl = "http://localhost:11434/v1";
    internal const int DefaultTimeoutSeconds = 120;
    internal const int MaxTimeoutSeconds = 600;
    private static readonly ProviderCapabilities Manifest = new("ollama-local", "chat-v1", OllamaChatClient.Directions, false);

    internal static IReadOnlySet<LanguagePair> Directions => Manifest.Pairs;
    public CacheScope CacheScope { get; }
    internal Action<int, int>? Progress { get; set; }
    private readonly OllamaChatClient chat;
    private readonly Uri chatEndpoint;
    private readonly Uri modelsEndpoint;
    private readonly string model;
    private readonly Func<OllamaLocalDisclosure, CancellationToken, Task<bool>> consent;

    internal OllamaLocalTranslationProvider(Uri baseUrl, string model, int timeoutSeconds,
        Func<OllamaLocalDisclosure, CancellationToken, Task<bool>> consent, HttpMessageHandler? handler = null)
    {
        if (!TryNormalizeBaseUrl(baseUrl.OriginalString, out var endpoint) || !ValidModel(model) ||
            timeoutSeconds is < 1 or > MaxTimeoutSeconds)
            throw new OllamaTranslationException(OllamaFailure.Input);
        this.model = ModelWithTag(model);
        this.consent = consent;
        chatEndpoint = new(endpoint, "chat/completions");
        modelsEndpoint = new(endpoint, "../api/tags");
        chat = new(chatEndpoint, null, TimeSpan.FromSeconds(timeoutSeconds), handler);
        CacheScope = new(Manifest.ProviderId, Manifest.Revision, "local", chatEndpoint.AbsoluteUri + "|" + this.model);
    }

    internal static bool TryNormalizeBaseUrl(string value, out Uri endpoint)
    {
        endpoint = null!;
        if (value.Length > 2048 || value.IndexOfAny(['\\', '?', '#', '@', '%']) >= 0 ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString() ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || uri.Port <= 0 ||
            !IsLocalHost(uri.IdnHost))
            return false;
        var path = uri.AbsolutePath.TrimEnd('/');
        if (!path.EndsWith("/v1", StringComparison.Ordinal)) return false;
        endpoint = new Uri(uri.GetLeftPart(UriPartial.Authority) + path + "/");
        return true;
    }

    private static bool IsLocalHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IPAddress.TryParse(host, out var address)) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.IsIPv6UniqueLocal) return true;
        return address.GetAddressBytes() is [10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _];
    }

    internal static bool ValidModel(string name)
    {
        if (!OllamaChatClient.ValidModel(name)) return false;
        var leaf = name[(name.LastIndexOf('/') + 1)..];
        return leaf.Length > 0 && !leaf.Split(':').Any(part => part.Length == 0 ||
            part.Equals("cloud", StringComparison.OrdinalIgnoreCase) || part.EndsWith("-cloud", StringComparison.OrdinalIgnoreCase));
    }

    private static string ModelWithTag(string name) =>
        name.LastIndexOf(':') > name.LastIndexOf('/') ? name : name + ":latest";

    internal static async Task<IReadOnlyList<string>> ListModelsAsync(Uri baseUrl, int timeoutSeconds,
        CancellationToken token, HttpMessageHandler? handler = null)
    {
        if (!TryNormalizeBaseUrl(baseUrl.OriginalString, out var endpoint) || timeoutSeconds is < 1 or > MaxTimeoutSeconds)
            throw new OllamaTranslationException(OllamaFailure.Input);
        using var client = new OllamaChatClient(new Uri(endpoint, "chat/completions"), null, TimeSpan.FromSeconds(timeoutSeconds), handler);
        return await ReadModelListAsync(client, new Uri(endpoint, "../api/tags"), token).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<string>> ReadModelListAsync(OllamaChatClient client, Uri endpoint, CancellationToken token)
    {
        // The native catalog includes remote metadata that the OpenAI-compatible model list omits.
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        using var reply = await client.RequestJsonAsync(request, 1024 * 1024, token).ConfigureAwait(false);
        var models = OllamaChatClient.Field(reply.RootElement, "models");
        if (models.ValueKind != JsonValueKind.Array || OllamaChatClient.Field(reply.RootElement, "error").ValueKind != JsonValueKind.Undefined)
            throw new OllamaTranslationException(OllamaFailure.InvalidReply);
        var local = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var entry in models.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string? name = OllamaChatClient.Text(entry, "model") ?? OllamaChatClient.Text(entry, "name");
            if (name == null) throw new OllamaTranslationException(OllamaFailure.InvalidReply);
            if (ValidModel(name) && !HasRemoteMetadata(entry, "remote_model") && !HasRemoteMetadata(entry, "remote_host"))
                local.Add(ModelWithTag(name));
        }
        return local.ToArray();
    }

    private static bool HasRemoteMetadata(JsonElement entry, string name)
    {
        var value = OllamaChatClient.Field(entry, name);
        return value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null) &&
            (value.ValueKind != JsonValueKind.String || !string.IsNullOrEmpty(value.GetString()));
    }

    public Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return Task.FromResult(Manifest);
    }

    public Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation) =>
        chat.TranslateAsync(batch, model, null, (requests, _, token) => ConfirmLocalModelAsync(requests, token),
            Progress, cancellation);

    private async Task<bool> ConfirmLocalModelAsync(int requests, CancellationToken token)
    {
        if (!await consent(new(chatEndpoint, model, requests), token).WaitAsync(token).ConfigureAwait(false)) return false;
        var installed = await ReadModelListAsync(chat, modelsEndpoint, token).ConfigureAwait(false);
        if (!installed.Contains(model, StringComparer.Ordinal))
            throw new OllamaTranslationException(OllamaFailure.Model);
        return true;
    }

    public void Dispose() => chat.Dispose();
}

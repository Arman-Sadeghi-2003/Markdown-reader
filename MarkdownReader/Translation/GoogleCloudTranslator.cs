using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MarkdownReader.Translation;

internal sealed class GoogleCloudTranslator : ITranslationProvider, IDisposable
{
    private readonly HttpClient client;
    private readonly Func<CancellationToken, Task<string>> accessToken;
    private readonly string parent;

    internal GoogleCloudTranslator(string project, Func<CancellationToken, Task<string>> accessToken,
        HttpMessageHandler handler)
    {
        if (!Regex.IsMatch(project, @"\A[a-zA-Z0-9-]+\z"))
            throw new ArgumentException("Expected a Google Cloud project ID or number.", nameof(project));
        parent = $"v3/projects/{project}/locations/global";
        this.accessToken = accessToken;
        client = new(handler) { BaseAddress = new("https://translate.googleapis.com/"),
            Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
        client.DefaultRequestHeaders.Add("x-goog-user-project", project);
    }

    private sealed record Language(string? LanguageCode, bool SupportSource, bool SupportTarget);
    private sealed record Catalog(Language?[]? Languages);
    private sealed record Translation(string? TranslatedText);
    private sealed record Reply(Translation?[]? Translations);
    private sealed record Payload(string[] Contents, string TargetLanguageCode,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SourceLanguageCode,
        string MimeType = "text/plain");

    public async Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, parent + "/supportedLanguages");
        var catalog = await SendAsync<Catalog>(request, cancellation).ConfigureAwait(false);
        if (catalog.Languages is not { Length: > 0 and <= 512 } languages)
            throw new InvalidDataException("Invalid Google language catalog size.");
        var sources = new HashSet<string> { "auto" };
        var targets = new HashSet<string>();
        foreach (var language in languages)
        {
            if (string.IsNullOrWhiteSpace(language?.LanguageCode))
                throw new InvalidDataException("Missing Google language code.");
            var tag = TranslationCatalog.Canonical(language.LanguageCode);
            if (tag == "auto") throw new InvalidDataException("Invalid Google language code.");
            if (language.SupportSource) sources.Add(tag);
            if (language.SupportTarget) targets.Add(tag);
        }
        var pairs = (from target in targets from source in sources where source != target
                     select new LanguagePair(source, target)).ToHashSet();
        return new("google-cloud-translation", "v3", pairs, true);
    }

    public async Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (batch.Segments.Count is 0 or > 1024 ||
            batch.Segments.Sum(s => (long)s.Text.EnumerateRunes().Count()) > 30_000)
            throw new ArgumentException("Batch exceeds Google translation request bounds.");
        var payload = new Payload(batch.Segments.Select(s => s.Text).ToArray(), batch.Pair.Target,
            batch.Pair.Source == "auto" ? null : batch.Pair.Source);
        using var request = new HttpRequestMessage(HttpMethod.Post, parent + ":translateText")
            { Content = JsonContent.Create(payload) };
        var reply = await SendAsync<Reply>(request, cancellation).ConfigureAwait(false);
        if (reply.Translations?.Length != batch.Segments.Count)
            throw new InvalidDataException("Unexpected Google translation result count.");
        var segments = new List<Segment>();
        foreach (var row in reply.Translations)
        {
            if (string.IsNullOrWhiteSpace(row?.TranslatedText))
                throw new InvalidDataException("Empty Google translation result.");
            segments.Add(new(batch.Segments[segments.Count].Id, row.TranslatedText));
        }
        return new(batch.OperationId, segments);
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var token = await accessToken(cancellation).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("Google access token is missing.");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(cancellation).ConfigureAwait(false)
            ?? throw new InvalidDataException("Missing Google response.");
    }

    public void Dispose() => client.Dispose();
}

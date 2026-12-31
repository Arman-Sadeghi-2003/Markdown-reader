using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarkdownReader.Translation;

internal sealed class GoogleDesktopWorkflow
{
    internal static readonly IReadOnlySet<LanguagePair> Directions =
        new HashSet<LanguagePair> { new("en", "fa"), new("fa", "en") };
    private readonly Func<HttpMessageHandler> transport;
    private readonly Func<CancellationToken, Task<string>> readCredentials;

    internal GoogleDesktopWorkflow() : this(() => new HttpClientHandler { AllowAutoRedirect = false },
        token => File.ReadAllTextAsync(Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "gcloud", "application_default_credentials.json"), token)) { }

    internal GoogleDesktopWorkflow(Func<HttpMessageHandler> transport, Func<CancellationToken, Task<string>> readCredentials)
    {
        this.transport = transport;
        this.readCredentials = readCredentials;
    }

    private sealed record TokenReply([property: JsonPropertyName("access_token")] string? Token,
        [property: JsonPropertyName("token_type")] string? Type);

    internal async Task<DocumentVariant> RunAsync(TranslationSession session, DocumentSnapshot document,
        string project, LanguagePair pair, Func<bool> consent, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (session.CurrentDocument != document || !consent()) throw new OperationCanceledException();
        using var oauth = new HttpClient(transport()) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 65536 };
        string? token = null;
        async Task<string> Acquire(CancellationToken ct)
        {
            if (token != null) return token;
            using var adc = JsonDocument.Parse(await readCredentials(ct).ConfigureAwait(false));
            var root = adc.RootElement;
            if (root.GetProperty("type").GetString() != "authorized_user")
                throw new InvalidDataException("Expected Google user Application Default Credentials.");
            var fields = new Dictionary<string,string> { ["grant_type"] = "refresh_token" };
            foreach (var name in new[] { "client_id", "client_secret", "refresh_token" })
            {
                if (!root.TryGetProperty(name, out var item) || string.IsNullOrWhiteSpace(item.GetString()))
                    throw new InvalidDataException("Incomplete Google user credentials.");
                fields[name] = item.GetString()!;
            }
            using var form = new FormUrlEncodedContent(fields);
            using var response = await oauth.PostAsync("https://oauth2.googleapis.com/token", form, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var reply = await response.Content.ReadFromJsonAsync<TokenReply>(ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(reply?.Token) || !string.Equals(reply.Type,"Bearer",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Google returned an invalid access token.");
            return token = reply.Token;
        }
        using var google = new GoogleCloudTranslator(project, Acquire, transport());
        return await session.TranslateAsync(google, pair, Directions, cancellation, useCache:false,
            expectedDocument:document).ConfigureAwait(false);
    }
}

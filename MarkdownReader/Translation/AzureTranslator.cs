using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace MarkdownReader.Translation;

internal sealed class AzureTranslator(Func<string> readKey, string? region, HttpMessageHandler handler)
	: IDisposable
{
	internal string CacheEndpointScope => region?.Trim().ToLowerInvariant() ?? "global";

	private readonly HttpClient client = new(handler)
	{
		BaseAddress = new Uri("https://api.cognitive.microsofttranslator.com/"),
		Timeout = TimeSpan.FromSeconds(30),
		MaxResponseContentBufferSize = 2 * 1024 * 1024
	};

	internal AzureTranslator(Func<string> readKey, string? region)
		: this(readKey, region, new HttpClientHandler { AllowAutoRedirect = false }) { }

	public async Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, "languages?api-version=3.0&scope=translation");
		using var data = await SendAsync(request, cancellation).ConfigureAwait(false);
		if (!data.RootElement.TryGetProperty("translation", out var catalog) ||
			catalog.ValueKind != JsonValueKind.Object)
			throw new InvalidDataException("Invalid Azure language catalog.");
		var tags = catalog.EnumerateObject().Select(item => TranslationCatalog.Canonical(item.Name)).Distinct().ToArray();
		if (tags.Length is 0 or > 512) throw new InvalidDataException("Invalid Azure catalog size.");
		var pairs = (from target in tags
					 from source in tags.Append("auto")
					 where target != source
					 select new LanguagePair(source, target)).ToHashSet();
		return new("azure-translator", "v3", pairs, true);
	}

	public async Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		if (batch.Segments.Count is 0 or > 100 ||
			batch.Segments.Sum(s => (long)s.Text.EnumerateRunes().Count()) > 20_000)
			throw new ArgumentException("Batch exceeds the configured Azure request bounds.");
		var query = "translate?api-version=3.0&to=" + Uri.EscapeDataString(batch.Pair.Target);
		if (batch.Pair.Source != "auto") query += "&from=" + Uri.EscapeDataString(batch.Pair.Source);
		using var request = new HttpRequestMessage(HttpMethod.Post, query);
		var key = readKey();
		if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Azure credential is missing.");
		request.Headers.Add("Ocp-Apim-Subscription-Key", key);
		if (!string.IsNullOrWhiteSpace(region)) request.Headers.Add("Ocp-Apim-Subscription-Region", region);
		request.Content = JsonContent.Create(batch.Segments.Select(s => new { text = s.Text }));
		using var data = await SendAsync(request, cancellation).ConfigureAwait(false);
		var rows = data.RootElement;
		if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() != batch.Segments.Count)
			throw new InvalidDataException("Azure returned an unexpected result count.");
		var results = new List<Segment>();
		foreach (var row in rows.EnumerateArray())
		{
			if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("translations", out var choices) ||
				choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() != 1)
				throw new InvalidDataException("Invalid Azure translation result.");
			var choice = choices[0];
			if (choice.ValueKind != JsonValueKind.Object || !choice.TryGetProperty("to", out var target) ||
				target.ValueKind != JsonValueKind.String ||
				!string.Equals(target.GetString(), batch.Pair.Target, StringComparison.OrdinalIgnoreCase) ||
				!choice.TryGetProperty("text", out var value) || value.ValueKind != JsonValueKind.String ||
				string.IsNullOrWhiteSpace(value.GetString()))
				throw new InvalidDataException("Invalid Azure translation or target language.");
			results.Add(new(batch.Segments[results.Count].Id, value.GetString()!));
		}
		return new(batch.OperationId, results);
	}

	private async Task<JsonDocument> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
	{
		using var response = await client.SendAsync(request, cancellation).ConfigureAwait(false);
		if (!response.IsSuccessStatusCode)
			throw new AzureHttpException(response.StatusCode, response.Headers.RetryAfter?.Delta ??
				response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow);
		return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(false));
	}

	public void Dispose() => client.Dispose();
}
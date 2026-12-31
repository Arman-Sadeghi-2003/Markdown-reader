using MarkdownReader.Translation;
using System.Net;
using System.Text.Json;

internal static class AzureChecks
{
    internal static async Task RunAsync()
    {
        var mock = new MockHandler();
        int reads = 0;
        using var provider = new AzureTranslator(() => { reads++; return "test-key"; }, null, mock);
        var capabilities = await provider.DiscoverAsync(default);
        if (reads != 0 || !capabilities.Pairs.Contains(new("en", "fa"))) throw new Exception("Discovery");
        var batch = new TranslationBatch(Guid.NewGuid(), new("en", "fa"), [new(7, "hello"), new(2, "world")]);
        var reply = await provider.TranslateAsync(batch, default);
        if (reply.OperationId != batch.OperationId || !reply.Segments.SequenceEqual(
            new Segment[] { new(7, "سلام"), new(2, "جهان") })) throw new Exception("Azure result mapping");
        mock.Body = "[]";
        try { await provider.TranslateAsync(batch, default); throw new Exception("Accepted missing reply"); }
        catch (InvalidDataException) { }
        mock.Status = HttpStatusCode.TooManyRequests;
        try { await provider.TranslateAsync(batch, default); throw new Exception("Accepted 429"); }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.TooManyRequests) { }
        Console.WriteLine("Mock Azure HTTP checks passed.");
    }

    private sealed class MockHandler : HttpMessageHandler
    {
        internal HttpStatusCode Status = HttpStatusCode.OK;
        internal string Body = """[{"translations":[{"to":"fa","text":"سلام"}]},{"translations":[{"to":"fa","text":"جهان"}]}]""";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            if (uri.Host != "api.cognitive.microsofttranslator.com" || uri.Scheme != "https" ||
                request.Headers.Contains("Ocp-Apim-Subscription-Region")) throw new Exception("Azure endpoint/region");
            if (request.Method == HttpMethod.Get)
            {
                if (uri.PathAndQuery != "/languages?api-version=3.0&scope=translation" ||
                    request.Headers.Contains("Ocp-Apim-Subscription-Key")) throw new Exception("Metadata request");
                return new(HttpStatusCode.OK) { Content = new StringContent("""{"translation":{"en":{},"fa":{}}}""") };
            }
            if (request.Method != HttpMethod.Post || uri.PathAndQuery != "/translate?api-version=3.0&to=fa&from=en" ||
                request.Headers.GetValues("Ocp-Apim-Subscription-Key").Single() != "test-key")
                throw new Exception("Translation request");
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            if (!json.RootElement.EnumerateArray().Select(e => e.GetProperty("text").GetString())
                .SequenceEqual(new[] { "hello", "world" })) throw new Exception("Azure request payload");
            return new(Status) { Content = new StringContent(Body) };
        }
    }
}

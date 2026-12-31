using System.Net;
using System.Text;
using System.Text.Json;
using MarkdownReader.Translation;

internal static class GoogleChecks
{
    private sealed class Mock : HttpMessageHandler
    {
        public string Response = """{"translations":[{"translatedText":"سلام"},{"translatedText":"جهان"}]}""";
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string Source = "en";
        public int Posts;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            const string parent = "https://translate.googleapis.com/v3/projects/mock-project/locations/global";
            bool catalog = request.Method == HttpMethod.Get;
            if (request.RequestUri?.AbsoluteUri != parent + (catalog ? "/supportedLanguages" : ":translateText") ||
                request.Headers.Authorization?.ToString() != "Bearer fixture")
                throw new Exception("Google endpoint or authentication mismatch");
            if (!catalog)
            {
                Posts++;
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
                var json = body.RootElement;
                bool hasSource = json.TryGetProperty("sourceLanguageCode", out var source);
                if (request.Method != HttpMethod.Post || json.GetProperty("mimeType").GetString() != "text/plain" ||
                    json.GetProperty("targetLanguageCode").GetString() != "fa" || hasSource != (Source != "auto") ||
                    hasSource && source.GetString() != Source ||
                    !json.GetProperty("contents").EnumerateArray().Select(e => e.GetString()).SequenceEqual(["Hello", "World"]))
                    throw new Exception("Unexpected Google request body");
            }
            const string languages = """{"languages":[{"languageCode":"en","supportSource":true},{"languageCode":"fa","supportTarget":true}]}""";
            return new(Status) { Content = new StringContent(catalog ? languages : Response, Encoding.UTF8, "application/json") };
        }
    }

    internal static async Task RunAsync()
    {
        await CheckDesktopWorkflow();
        var mock = new Mock();
        using var provider = new GoogleCloudTranslator("mock-project", _ => Task.FromResult("fixture"), mock);
        var caps = await provider.DiscoverAsync(default);
        var pair = new LanguagePair("en", "fa");
        if (!caps.Pairs.SetEquals([pair, new("auto", "fa")])) throw new Exception("Google direction flags ignored");
        Segment[] input = [new(9, "Hello"), new(3, "World")];
        foreach (var direction in caps.Pairs)
        {
            mock.Source = direction.Source;
            var result = await TranslationBatchRunner.RunAsync(provider, direction, caps.Pairs, input, default);
            if (!result.SequenceEqual([new Segment(9,"سلام"), new Segment(3,"جهان")]))
                throw new Exception("Google segment order mismatch");
        }
        mock.Source = "en";
        var batch = new TranslationBatch(Guid.NewGuid(), pair, input);
        foreach (var invalid in new[] { """{"translations":[]}""", """{"translations":[{},{}]}""" })
        {
            mock.Response = invalid;
            try { await provider.TranslateAsync(batch, default); throw new Exception("Accepted invalid reply"); }
            catch (InvalidDataException) { }
        }
        mock.Status = HttpStatusCode.TooManyRequests;
        try { await provider.TranslateAsync(batch, default); throw new Exception("Accepted Google HTTP error"); }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.TooManyRequests) { }
        int posts = mock.Posts;
        try { await provider.TranslateAsync(batch with { Segments = [new(1,new string('x', 30_001))] }, default);
            throw new Exception("Accepted oversized Google request"); }
        catch (ArgumentException) { }
        try { await provider.TranslateAsync(batch, new CancellationToken(true)); throw new Exception("Ignored cancellation"); }
        catch (OperationCanceledException) { }
        if (posts != mock.Posts) throw new Exception("Invalid Google request dispatched");
        Console.WriteLine("Mock Google Cloud Translation v3 adapter checks passed.");
    }

    private sealed class TokenEndpoint : HttpMessageHandler
    {
        internal int Calls;
        internal HttpStatusCode Status = HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            Calls++;
            if (req.Method != HttpMethod.Post || req.RequestUri?.AbsoluteUri != "https://oauth2.googleapis.com/token" ||
                await req.Content!.ReadAsStringAsync(token) != "grant_type=refresh_token&client_id=test&client_secret=secret&refresh_token=refresh")
                throw new Exception("Invalid OAuth exchange");
            return new(Status) { Content = new StringContent("""{"access_token":"fixture","token_type":"Bearer"}""") };
        }
    }

    internal static async Task<DocumentVariant> CheckDesktopWorkflow()
    {
        var session = new TranslationSession();
        var doc = new DocumentSnapshot("first", "# Hello\n\nWorld");
        session.SetDocument(doc);
        var pair = new LanguagePair("en","fa");
        var auth = new TokenEndpoint();
        var api = new Mock();
        int reads = 0;
        var handlers = new Queue<HttpMessageHandler>([auth, api]);
        var workflow = new GoogleDesktopWorkflow(handlers.Dequeue, _ =>
        {
            reads++;
            return Task.FromResult("""{"type":"authorized_user","client_id":"test","client_secret":"secret","refresh_token":"refresh"}""");
        });
        async Task DeclineOrSwitch(Func<bool> consent)
        {
            try { await workflow.RunAsync(session, doc, "mock-project", pair, consent, default); throw new Exception("Consent bypass"); }
            catch (OperationCanceledException) { }
            if (reads != 0 || auth.Calls != 0 || api.Posts != 0) throw new Exception("Dispatched without consent");
        }
        await DeclineOrSwitch(() => false);
        var result = await workflow.RunAsync(session, doc, "mock-project", pair, () => true, default);
        if (result.Markdown != "# سلام\n\nجهان" || result.ProviderId != "google-cloud-translation" ||
            reads != 1 || auth.Calls != 1 || api.Posts != 1) throw new Exception("Google desktop workflow failed");

        auth = new TokenEndpoint { Status = HttpStatusCode.BadRequest };
        api = new Mock();
        handlers.Enqueue(auth);
        handlers.Enqueue(api);
        try { await workflow.RunAsync(session, doc, "mock-project", pair, () => true, default); throw new Exception("OAuth failure ignored"); }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.BadRequest) { }
        if (api.Posts != 0 || session.Variant != result) throw new Exception("OAuth failure replaced preview");
        reads = 0;
        auth = new TokenEndpoint();
        handlers.Enqueue(auth);
        handlers.Enqueue(new Mock());
        await DeclineOrSwitch(() => { session.SetDocument(new("second","Hello")); return true; });
        return result;
    }
}

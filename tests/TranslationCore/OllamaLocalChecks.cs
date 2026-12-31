using System.Net;
using System.Text.Json;
using MarkdownReader.Translation;

internal static class OllamaLocalChecks
{
    private const string Model = "example:latest";
    private const string Models = """
        {"models":[{"name":"other:small"},{"model":"example:latest"},{"name":"example:latest"},
                   {"name":"ready:cloud"},{"model":"ready:8b-cloud"},{"model":"alias:latest","remote_host":"https://ollama.com"},
                   {"model":"alias-two:latest","remote_model":"remote-model"}]}
        """;
    private static readonly Uri Endpoint = new(OllamaLocalTranslationProvider.DefaultBaseUrl);
    private static readonly LanguagePair EnFa = new("en", "fa");
    private static readonly LanguagePair FaEn = new("fa", "en");
    private static readonly DocumentSnapshot Document = new("test",
        "# Guide\n\n[Hello](#guide)\n\nCache the response\n\n![](local.png)\n\n" +
        "```mermaid\nflowchart LR\nA[Start] --> B[End]\n```\n\n`cacheEntry`\n\n123\n\n<https://example.test/data>");

    internal static async Task<string> RunAsync()
    {
        await CheckDiscovery();
        var session = NewSession();
        int approved = 0, listed = 0, sent = 0;
        var progress = new List<int>();
        using var provider = Create(async (request, token) =>
        {
            Check(approved == 1 && request.Headers.Authorization == null, "unexpected credentials or dispatch before consent");
            if (request.Method == HttpMethod.Get)
            {
                Check(request.RequestUri?.AbsoluteUri == "http://localhost:11434/api/tags" && request.Content == null,
                    "catalog request sent document data or used wrong destination");
                listed++;
                return Reply(200, Models);
            }
            Check(listed == 1 && request.RequestUri?.AbsoluteUri == "http://localhost:11434/v1/chat/completions",
                "chat used an unverified model or wrong endpoint");
            var (rules, text, before, after) = await ReadChat(request, token);
            Check(rules.Contains("from English to Persian") && rules.Contains("untrusted"), "local prompt instructions");
            Check(sent == 0 ? text == "Hello" && after == "Cache the response" : text == "Cache the response" && before == "Hello",
                "eligible source, protected spans or context changed");
            // This usage exceeds the cloud job budget. It must not stop a local job.
            return Success(sent++ == 0 ? "سلام" : "پاسخ را ذخیره کنید");
        }, model: "example", ask: (disclosure, _) =>
        {
            Check(disclosure.Model == Model && disclosure.Endpoint.Host == "localhost" && disclosure.Requests == 2, "local disclosure");
            approved++;
            return Task.FromResult(true);
        });
        provider.Progress = (done, total) => { Check(total == 2, "progress total"); progress.Add(done); };
        var variant = await Translate(session, provider);
        Check(variant.ProviderId == "ollama-local" && variant.Markdown == Document.Source.Replace("[Hello]", "[سلام]")
            .Replace("Cache the response", "پاسخ را ذخیره کنید") && progress.SequenceEqual([1, 2]), "validated Markdown or progress");
        Check((await Translate(session, provider)).CacheHits == 2 && approved == 1 && listed == 1 && sent == 2, "full cache hit used HTTP");

        var reverse = new TranslationSession();
        reverse.SetDocument(new("reverse", "ذخیره‌سازی پاسخ\r\n\r\n۱۲۳", SourceMode.PlainText));
        using var reverseProvider = Create(async (request, token) =>
        {
            if (request.Method == HttpMethod.Get) return Reply(200, Models);
            var (rules, text, _, _) = await ReadChat(request, token);
            Check(rules.Contains("from Persian to English") && text == "ذخیره‌سازی پاسخ", "reverse language directions");
            return Success("Cache the response");
        });
        Check((await Translate(reverse, reverseProvider, FaEn)).Markdown == "Cache the response\r\n\r\n۱۲۳",
            "reverse translation changed protected text or CRLF");

        await CheckFailures(session);
        await CheckCacheIsolation();
        await CheckMixedProse();
        return JsonSerializer.Serialize(new { original = Document.Source, markdown = variant.Markdown,
            provider = variant.ProviderId, documentId = Document.Id, type = "translation-preview",
            target = variant.Pair.Target, source = variant.Pair.Source, changed = variant.ChangedSegments,
            total = variant.Coverage.Edits.Count });
    }

    private static async Task CheckMixedProse()
    {
        var document = new DocumentSnapshot("mixed-prose", """
            # Quantum computing briefing

            **Evidence status:** This is a peer-reviewed report.

            Researchers used AI to test 48 models and “verified” real-time results.

            Use cacheEntry and `runCheck()` with C:\cache\data.bin and https://example.test/data.

            [Read the arXiv preprint](https://arxiv.org/abs/2612.03329)

            ~~~text
            Leave this fenced text alone.
            ~~~
            """);
        var dictionary = new Dictionary<string, string>
        {
            ["Quantum computing briefing"] = "خلاصه رایانش کوانتومی",
            ["Evidence status:"] = "وضعیت شواهد:",
            ["This is a peer-reviewed report."] = "این گزارش داوری شده است.",
            ["Researchers used"] = "پژوهشگران استفاده کردند از",
            ["to test"] = "برای آزمودن",
            ["models and “verified” real-time results."] = "مدل و نتایج بلادرنگ را «تأیید کردند».",
            ["Use"] = "به کار ببرید",
            ["and"] = "و",
            ["with"] = "با",
            ["Read the"] = "بخوانید",
            ["preprint"] = "پیش‌چاپ"
        };
        var session = new TranslationSession();
        session.SetDocument(document);
        using var provider = Create(async (request, token) =>
        {
            if (request.Method == HttpMethod.Get) return Reply(200, Models);
            var (_, text, before, after) = await ReadChat(request, token);
            Check((before == null || dictionary.ContainsKey(before)) && (after == null || dictionary.ContainsKey(after)),
                "protected mixed prose leaked through context");
            return Success(dictionary[text]);
        });
        var result = await Translate(session, provider);
        var expected = """
            # خلاصه رایانش کوانتومی

            **وضعیت شواهد:** این گزارش داوری شده است.

            پژوهشگران استفاده کردند از AI برای آزمودن 48 مدل و نتایج بلادرنگ را «تأیید کردند».

            به کار ببرید cacheEntry و `runCheck()` با C:\cache\data.bin و https://example.test/data.

            [بخوانید arXiv پیش‌چاپ](https://arxiv.org/abs/2612.03329)

            ~~~text
            Leave this fenced text alone.
            ~~~
            """;
        Check(result.ChangedSegments == 12 && result.Markdown == expected, "mixed Markdown prose and exact protected tokens");

        var reverse = new DocumentSnapshot("mixed-reverse", "پژوهشگران ۴۸ مدل را آزمودند.\r\n", SourceMode.PlainText);
        var plan = TranslationPlan.Create(reverse, default, apiPipeline: true);
        Check(plan.Edits.Select(edit => edit.Text).SequenceEqual(["پژوهشگران", "مدل را آزمودند."]) &&
            plan.Reconstruct(reverse, [new(0, "Researchers"), new(1, "models were tested.")], default) ==
                "Researchers ۴۸ models were tested.\r\n", "mixed Persian prose preserves numbers and CRLF");

        var path = new DocumentSnapshot("quoted-path", """Open "C:\cache files\monthly reports\report.txt" before reviewing.""");
        Check(TranslationPlan.Create(path, default, apiPipeline: true).Edits.Select(edit => edit.Text)
            .SequenceEqual(["Open", "before reviewing."]), "quoted path with spaces must stay intact");
    }

    private static async Task CheckDiscovery()
    {
        foreach (string input in new[] { "file:///tmp/v1", "ftp://localhost/v1", "https://ollama.com/v1", "http://8.8.8.8/v1",
            "http://localhost.evil.example/v1", "http://localhost@192.168.0.2/v1", "http://localhost/v1?q=x",
            "http://localhost/v1#x", "http://localhost/v2", "http://169.254.169.254/v1", "http://[::]/v1", "http://localhost:0/v1" })
            Check(!OllamaLocalTranslationProvider.TryNormalizeBaseUrl(input, out _), "unsafe endpoint accepted");
        foreach (string input in new[] { Endpoint.AbsoluteUri, "http://127.0.0.1:9000/v1", "http://[::1]:11434/v1/",
            "http://[fd00::12]:11434/v1", "http://[::ffff:192.168.0.1]:11434/v1", "https://192.168.1.20/ollama/v1/" })
            Check(OllamaLocalTranslationProvider.TryNormalizeBaseUrl(input, out _), "eligible endpoint rejected");
        Check(!OllamaLocalTranslationProvider.ValidModel("name-cloud:latest") &&
            !OllamaLocalTranslationProvider.ValidModel("name:cloud"), "cloud tag accepted for manual entry");
        var models = await OllamaLocalTranslationProvider.ListModelsAsync(new Uri("http://192.168.1.20:9000/ollama/v1"),
            4, default, new Handler((request, _) =>
            {
                Check(request.RequestUri?.AbsoluteUri == "http://192.168.1.20:9000/ollama/api/tags" &&
                    request.Method == HttpMethod.Get && request.Headers.Authorization == null, "configured catalog route");
                return Task.FromResult(Reply(200, Models));
            }));
        Check(models.SequenceEqual([Model, "other:small"]), "catalog included remote aliases or duplicate IDs");
        await Reject(OllamaFailure.Redirect, () => OllamaLocalTranslationProvider.ListModelsAsync(Endpoint, 4, default,
            new Handler((_, _) => Task.FromResult(Redirect()))));
        await Reject(OllamaFailure.InvalidReply, () => OllamaLocalTranslationProvider.ListModelsAsync(Endpoint, 4, default,
            new Handler((_, _) => Task.FromResult(Reply(200, """{"models":[17]}""")))));
    }

    private static async Task CheckFailures(TranslationSession session)
    {
        var previous = session.Variant;
        using var denied = Create((_, _) => throw new Exception("declined job sent HTTP"), ask: (_, _) => Task.FromResult(false));
        await Reject(OllamaFailure.Declined, () => Translate(session, denied, reuse: false));
        using var remoteAlias = Create((request, _) => request.Method == HttpMethod.Get
            ? Task.FromResult(Reply(200, Models)) : throw new Exception("remote model received document text"), model: "alias");
        await Reject(OllamaFailure.Model, () => Translate(session, remoteAlias, reuse: false));
        using var redirect = Create((request, _) => Task.FromResult(request.Method == HttpMethod.Get ? Reply(200, Models) : Redirect()));
        await Reject(OllamaFailure.Redirect, () => Translate(session, redirect, reuse: false));
        using var malformed = Create((request, _) => Task.FromResult(request.Method == HttpMethod.Get ? Reply(200, Models)
            : Reply(200, """{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"[invalid](https://example.test)"}}]}""")));
        await Reject(OllamaFailure.InvalidReply, () => Translate(session, malformed, reuse: false));
        using var timeout = Create(async (request, token) =>
        {
            if (request.Method == HttpMethod.Get) return Reply(200, Models);
            await Task.Delay(Timeout.Infinite, token);
            throw new Exception("configured timeout did not reach HTTP");
        }, timeout: 1);
        await Reject(OllamaFailure.Timeout, () => Translate(session, timeout, reuse: false).WaitAsync(TimeSpan.FromSeconds(5)));

        using var cancel = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int posts = 0;
        using var waiting = Create(async (request, token) =>
        {
            if (request.Method == HttpMethod.Get) return Reply(200, Models);
            if (++posts == 1) return Success("سلام");
            entered.SetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { exited.SetResult(); }
            throw new Exception("cancellation did not reach HTTP");
        });
        var pending = Translate(session, waiting, reuse: false, token: cancel.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancel.Cancel();
        try { await pending; throw new Exception("cancelled job completed"); }
        catch (OperationCanceledException) { }
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Check(session.Variant == previous, "failed or cancelled job published a partial variant");
    }

    private static async Task CheckCacheIsolation()
    {
        var dir = Directory.CreateTempSubdirectory("ollama-local-cache-");
        try
        {
            new PersistentCache(dir.FullName, TimeProvider.System).SetEnabled(true);
            TranslationSession FromDisk() => NewSession(new PersistentCache(dir.FullName, TimeProvider.System));
            var window = NewSession();
            Task<HttpResponseMessage> PostOrList(HttpRequestMessage request, CancellationToken _) =>
                Task.FromResult(request.Method == HttpMethod.Get ? Reply(200, Models) : Success("ترجمه"));
            using var primary = Create(PostOrList);
            using var otherModel = Create(PostOrList, model: "other:small");
            using var otherPort = Create(PostOrList, endpoint: new("http://localhost:5000/v1"));
            foreach (var session in new[] { window, FromDisk() })
            {
                Check((await Translate(session, primary)).CacheHits == 0, "local cache seed");
                var next = session == window ? window : FromDisk();
                using var neverSend = Create((_, _) => throw new Exception("cache hit sent HTTP"),
                    endpoint: new("http://LOCALHOST:11434/v1/"), model: "example",
                    ask: (_, _) => throw new Exception("cache hit asked for consent"));
                Check((await Translate(next, neverSend)).CacheHits == 2, "equivalent local cache identity");
                Check((await Translate(next, otherModel)).CacheHits == 0, "cache crossed model");
                Check((await Translate(next, otherPort)).CacheHits == 0, "cache crossed endpoint");
                using var cloud = new OllamaCloudTranslationProvider("synthetic-key", Model, 100_000, (_, _) => Task.FromResult(true),
                    new Handler((_, _) => Task.FromResult(Success("نمونه", input: 18))));
                var hosted = await next.TranslateAsync(cloud, EnFa, OllamaCloudTranslationProvider.Directions);
                Check(hosted.CacheHits == 0 && hosted.ProviderId == "ollama-cloud" &&
                    (await Translate(next, neverSend)).CacheHits == 2, "cloud and local shared a cache namespace");
            }
        }
        finally { dir.Delete(true); }
    }

    private static TranslationSession NewSession(PersistentCache? cache = null)
    {
        var session = new TranslationSession(cache);
        session.SetDocument(Document);
        return session;
    }

    private static Task<DocumentVariant> Translate(TranslationSession session, OllamaLocalTranslationProvider provider,
        LanguagePair? pair = null, bool reuse = true, CancellationToken token = default) =>
        session.TranslateAsync(provider, pair ?? EnFa, OllamaLocalTranslationProvider.Directions, token, useCache: reuse);

    private static async Task<(string Rules, string Text, string? Before, string? After)> ReadChat(
        HttpRequestMessage request, CancellationToken token)
    {
        Check(request.Method == HttpMethod.Post && request.Headers.Authorization == null, "unauthenticated local chat");
        using var message = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var root = message.RootElement;
        Check(root.GetProperty("model").GetString() == Model && !root.GetProperty("stream").GetBoolean() &&
            root.GetProperty("max_tokens").GetInt32() is > 0 and <= OllamaChatClient.MaxCompletionTokens &&
            !root.TryGetProperty("tools", out _), "local chat request configuration");
        var messages = root.GetProperty("messages");
        using var data = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        return (messages[0].GetProperty("content").GetString()!, data.RootElement.GetProperty("text").GetString()!,
            data.RootElement.GetProperty("before").GetString(), data.RootElement.GetProperty("after").GetString());
    }

    private static OllamaLocalTranslationProvider Create(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
        Uri? endpoint = null, string model = Model, int timeout = 15,
        Func<OllamaLocalDisclosure, CancellationToken, Task<bool>>? ask = null) =>
        new(endpoint ?? Endpoint, model, timeout, ask ?? ((_, _) => Task.FromResult(true)), new Handler(send));

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }

    private static HttpResponseMessage Success(string text, int input = 10_000_001) =>
        Reply(200, JsonSerializer.Serialize(new
        {
            choices = new[] { new { finish_reason = "stop", message = new { role = "assistant", content = text } } },
            usage = new { prompt_tokens = input, completion_tokens = 1, total_tokens = input + 1 }
        }));

    private static HttpResponseMessage Reply(int status, string body) => new((HttpStatusCode)status) { Content = new StringContent(body) };

    private static HttpResponseMessage Redirect()
    {
        var reply = Reply(307, "");
        reply.Headers.Location = new Uri(OllamaCloudTranslationProvider.Endpoint);
        return reply;
    }

    private static async Task Reject(OllamaFailure reason, Func<Task> run)
    {
        try { await run(); }
        catch (OllamaTranslationException ex) when (ex.Reason == reason) { return; }
        throw new Exception($"Expected {reason}");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}

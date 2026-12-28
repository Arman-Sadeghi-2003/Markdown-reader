using System.Net;
using System.Text;
using System.Text.Json;
using System.Web;
using MarkdownReader.Translation;

internal static class MyMemoryChecks
{
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }
    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(2);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private static void Check(bool success, string label)
    {
        if (!success) throw new Exception(label);
    }
    private static async Task Fails(MyMemoryFailure expected, Func<Task> action)
    {
        try { await action(); }
        catch (MyMemoryException ex) when (ex.Reason == expected && ex.Message == expected.ToString()) { return; }
        throw new Exception("Expected " + expected);
    }
    internal static async Task Pipeline()
    {
        var dir = Directory.CreateTempSubdirectory("mymemory-pipeline-");
        try
        {
            var session = new TranslationSession();
            var doc = new DocumentSnapshot("A", string.Join("\r\n", new[]
            {
                "---", "title: hidden", "---", "# Guide", "", "[Jump](#guide)", "",
                "- **Hello** and `user_id`", "", "| Left | Right |", "| --- | --- |", "| Hello | World |", "",
                "![Image](assets/icon.png)", "", "[Site](https://example.org/a)", "",
                "C:\\local\\secret.txt", "", "loadXMLDocument", "", "/tmp/_private_/file", "", "API", "", "$x *Secret* y$", "",
                "~~~json", "{\"title\":\"Hidden\"}", "~~~", "", "~~~cs", "Run();", "~~~", ""
            }));
            var translations = new Dictionary<string,string>
            {
                ["Jump"] = "بپر", ["Hello"] = "می‌روم", ["and"] = "و", ["Left"] = "چپ", ["Right"] = "راست",
                ["World"] = "جهان", ["Image"] = "تصویر", ["Site"] = "سایت"
            };
            var pair = new LanguagePair("en","fa");
            var qualified = new HashSet<LanguagePair> { pair };
            session.SetDocument(doc);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var sent = new List<string>();
            Guid operation = default;
            string mode = "success";
            using var provider = new MyMemoryTranslator((disclosure, _) =>
            {
                operation = disclosure.Operation;
                return Task.FromResult(true);
            }, null, new MyMemoryBudget(dir.FullName, TimeProvider.System), new Handler(async (request, _) =>
            {
                var query = HttpUtility.ParseQueryString(request.RequestUri!.Query)["q"]!;
                sent.Add(query);
                string translated = translations[query]; // Any protected text reaching HTTP fails the fixture.
                if (mode == "late") { started.TrySetResult(); await release.Task; }
                if (mode == "unsafe" && query == "World") translated = "[Injected](target)";
                if (mode == "missing" && query == "World")
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(
                    new { responseStatus = 200, responseData = new { translatedText = translated } })) };
            }),TimeSpan.Zero);
            Task<DocumentVariant> Run(CancellationToken token = default) =>
                session.TranslateAsync(provider, pair, qualified, token, useCache: false, expectedDocument: doc);
            string expected = doc.Source;
            foreach (var item in translations) expected = expected.Replace(item.Key,item.Value);
            var variant = await Run();
            Check(variant.Markdown == expected && variant.OperationId == operation && variant.ProviderId == "mymemory" &&
                ReferenceEquals(variant.Original, doc) && session.CurrentDocument == doc &&
                sent.SequenceEqual(new[]{"Jump","Hello","and","Left","Right","Hello","World","Image","Site"}), "pipeline integrity");
            mode = "unsafe";
            try { await Run(); throw new Exception("accepted unsafe markup"); } catch (InvalidDataException) { }
            mode = "missing";
            await Fails(MyMemoryFailure.InvalidReply, () => Run());
            Check(ReferenceEquals(session.Variant,variant), "failed operation replaced preview");
            try
            {
                await session.TranslateMyMemoryAsync(doc with { }, pair, qualified, (_, _, _) =>
                    throw new Exception("stale snapshot reached consent"));
                throw new Exception("accepted stale snapshot");
            }
            catch (OperationCanceledException) { }
            using var cancel = new CancellationTokenSource();
            mode = "late";
            var pending = Run(cancel.Token);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancel.Cancel();
            release.SetResult();
            try { await pending; throw new Exception("accepted stale reply"); } catch (OperationCanceledException) { }
            // The runner can return on cancellation before the deliberately late handler unwinds.
            // An empty batch takes the same dispatch lock without consuming quota or sending a query.
            await provider.TranslateAsync(new(Guid.NewGuid(), pair, []), default);
            Check(ReferenceEquals(session.Variant,variant), "cancel replaced preview");
            started = new(TaskCreationOptions.RunContinuationsAsynchronously);
            release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            pending = Run();
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            session.SetDocument(doc with { });
            release.SetResult();
            try { await pending; throw new Exception("accepted reply after reload"); } catch (OperationCanceledException) { }
            await provider.TranslateAsync(new(Guid.NewGuid(), pair, []), default);
            Check(session.Variant == null, "stale publication");
            try { await Run(); throw new Exception("accepted old snapshot"); } catch (OperationCanceledException) { }
            var reverse = new LanguagePair("fa","en");
            var plain = new DocumentSnapshot("B", "می‌روم\r\n\r\n`user_id`\r\n", SourceMode.PlainText);
            session.SetDocument(plain);
            translations["می‌روم"] = "Going";
            mode = "success";
            var plainResult = await session.TranslateAsync(provider, reverse, new HashSet<LanguagePair>{reverse},
                expectedDocument: plain);
            Check(plainResult.Markdown == "Going\r\n\r\n`user_id`\r\n" && plain.Source.StartsWith("می‌روم"),
                "Persian source and plain-text line endings");
            Console.WriteLine("MyMemory Markdown pipeline checks passed.");
        }
        finally { dir.Delete(true); }
    }

    internal static async Task Run()
    {
        var dir = Directory.CreateTempSubdirectory("mymemory-check-");
        try
        {
            var clock = new Clock();
            var budget = new MyMemoryBudget(dir.FullName, clock);
            var pair = new LanguagePair("en", "fa");
            var sent = new List<string>();
            bool allow = true, timeout = false, failOnce = false;
            HttpStatusCode status = HttpStatusCode.OK;
            string? body = null;
            TimeSpan? retry = null;
            MyMemoryDisclosure? disclosure = null;
            using var provider = new MyMemoryTranslator((d, _) => { disclosure = d; return Task.FromResult(allow); },
                "test+mock@example.org", budget, new Handler((req, ct) =>
                {
                    var uri = req.RequestUri!;
                    var args = HttpUtility.ParseQueryString(uri.Query);
                    Check(req.Method == HttpMethod.Get && uri.GetLeftPart(UriPartial.Path) == "https://api.mymemory.translated.net/get"
                        && args["mt"] == "1" && args["langpair"] == "en|fa" && args["de"] == "test+mock@example.org", "request");
                    var q = args["q"]!;
                    sent.Add(q);
                    Check(Encoding.UTF8.GetByteCount(q) <= 500 && !q.Contains('\n'), "query boundary");
                    if (timeout) throw new TaskCanceledException();
                    var response = new HttpResponseMessage(status) { Content = new StringContent(body ?? JsonSerializer.Serialize(
                        new { responseStatus = 200, quotaFinished = false, responseData = new { translatedText = q } })) };
                    if (failOnce) { response.StatusCode = HttpStatusCode.BadGateway; failOnce = false; }
                    if (retry.HasValue) response.Headers.RetryAfter = new(retry.Value);
                    return Task.FromResult(response);
                }), TimeSpan.Zero);
            var caps = await provider.DiscoverAsync(default);
            Check(caps.Pairs.SetEquals([pair, new("fa","en")]) && !caps.SupportsDetection && sent.Count == 0, "manifest");
            Task<BatchReply> Translate(string text, CancellationToken token = default) =>
                provider.TranslateAsync(new(Guid.NewGuid(), pair, [new(5,text)]), token);
            foreach (var size in new[] { 499, 500, 501 })
            {
                sent.Clear();
                var input = new string('a',size);
                var result = await TranslationBatchRunner.RunAsync(provider,pair,caps.Pairs,[new(7,input)],default);
                Check(result.Single() == new Segment(7,input) && sent.Count == (size == 501 ? 2 : 1), "boundary/order");
            }
            var cluster = "\U0001f600\u0301";
            string unicode = new string('x',498) + cluster + "\r\n  \u0645\u06cc\u200c &+? #";
            sent.Clear();
            Check((await Translate(unicode)).Segments.Single().Text == unicode && sent[1] == cluster, "grapheme and separators");
            Check(disclosure!.Units == sent.Sum(q => q.Length) && disclosure.Requests == sent.Count, "consent estimate");
            sent.Clear();
            await Fails(MyMemoryFailure.Input, () => Translate("ok\nA" + new string('\u0301',300)));
            allow = false;
            await Fails(MyMemoryFailure.Declined, () => Translate("declined"));
            Check(sent.Count == 0, "preflight/consent before dispatch");
            allow = true;
            status = HttpStatusCode.ServiceUnavailable;
            body = """{"quotaFinished":true,"responseStatus":429}""";
            await Fails(MyMemoryFailure.ProviderQuota, () => Translate("quota"));
            Check(sent.Count == 1, "provider quota overrides retry");
            status = HttpStatusCode.TooManyRequests;
            body = "{}";
            retry = TimeSpan.FromMinutes(2);
            await Fails(MyMemoryFailure.RateLimited, () => Translate("rate"));
            Check(sent.Count == 2, "excessive Retry-After");
            retry = null;
            status = HttpStatusCode.OK;
            body = null;
            failOnce = true;
            int attempts = sent.Count;
            var recovered = await provider.TranslateAsync(new(Guid.NewGuid(), pair, [new(8,"first"),new(2,"second")]),default);
            Check(recovered.Segments.SequenceEqual(new Segment[] { new(8,"first"),new(2,"second") }) &&
                sent.Count == attempts + 3, "transient recovery and segment order");
            foreach (string invalid in new[] { "broken", "{}", """{"responseStatus":200,"responseData":{}}""", """{"responseStatus":200,"quotaFinished":{},"responseData":{"translatedText":"unsafe"}}""", new string('x',66000) })
            {
                body = invalid;
                await Fails(MyMemoryFailure.InvalidReply, () => Translate("private"));
            }
            int before = budget.Used(default);
            timeout = true;
            await Fails(MyMemoryFailure.Timeout, () => Translate("abcd"));
            Check(budget.Used(default) == before + 12, "three ambiguous attempts charged");
            timeout = false;
            status = HttpStatusCode.ServiceUnavailable;
            body = "{}";
            retry = TimeSpan.FromSeconds(5);
            int initial = sent.Count;
            using var cancel = new CancellationTokenSource();
            var task = Translate("cancel",cancel.Token);
            cancel.Cancel();
            try { await task; throw new Exception("expected cancellation"); } catch (OperationCanceledException) { }
            Check(sent.Count == initial + 1, "cancel during retry");
            clock.Now = clock.Now.AddHours(24);
            Check(budget.Used(default) == 0, "rolling window");
            budget.Reserve(4999,5000,default);
            var competitors = await Task.WhenAll(Enumerable.Range(0,2).Select(_ => Task.Run(() =>
            {
                try { new MyMemoryBudget(dir.FullName,clock).Reserve(1,5000,default); return true; }
                catch (MyMemoryException ex) when (ex.Reason == MyMemoryFailure.LocalBudget) { return false; }
            })));
            Check(competitors.Count(success => success) == 1, "atomic shared reservation");
            clock.Now = clock.Now.AddHours(24);
            budget.Reserve(3999,5000,default);
            using var anonymous = new MyMemoryTranslator((d, _) =>
            {
                Check(d.BudgetWarning && d.DailyLimit == 5000 && d.Email == null, "anonymous usage warning");
                return Task.FromResult(true);
            }, null, budget, new Handler((req, _) =>
            {
                var query = HttpUtility.ParseQueryString(req.RequestUri!.Query);
                Check(query["de"] == null && query["langpair"] == "fa|en", "anonymous reverse request");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent("""{"responseStatus":"200","responseData":{"translatedText":"OK"}}""") });
            }), TimeSpan.Zero);
            await anonymous.TranslateAsync(new(Guid.NewGuid(), new("fa","en"), [new(2,"\u0633")]),default);
            Console.WriteLine("MyMemory provider, transport and quota checks passed.");
        }
        finally { dir.Delete(true); }
    }
}

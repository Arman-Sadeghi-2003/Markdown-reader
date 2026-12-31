using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MarkdownReader.Translation;

internal static class AzurePolicyChecks
{
    internal static async Task RunAsync()
    {
        var directory = Directory.CreateTempSubdirectory("translation-policy-").FullName;
        try
        {
            var credentials = new AzureCredentialStore(directory);
            credentials.Save("dummy-one");
            if (credentials.Read() != "dummy-one" ||
                Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(directory, "credential.bin"))).Contains("dummy-one"))
                throw new Exception("Credential round trip or protection");
            credentials.Save("dummy-two");
            if (credentials.Read() != "dummy-two") throw new Exception("Credential rotation");
            var mock = new PolicyHandler();
            using var transport = new AzureTranslator(credentials.Read, null, mock);
            var ledger = new AzureUsage(directory, 1000);
            bool allow = false;
            CloudDisclosure? shown = null;
            var workflow = new AzureWorkflow(transport, ledger, (prompt, token) =>
            {
                shown = prompt;
                return Task.FromResult(allow);
            }, () => credentials.CacheEpoch);
            var session = new TranslationSession();
            session.SetDocument(new("one", "Hello"));
            var pair = new LanguagePair("en", "fa");
            var pairs = new HashSet<LanguagePair> { pair, new("fa", "en") };
            Task<DocumentVariant> Run() => session.TranslateAsync(workflow, pair, pairs);
            try { await Run(); throw new Exception("Decline accepted"); } catch (OperationCanceledException) { }
            if (mock.Requests != 0 || shown?.CodePoints != 5 || shown.DocumentId != "one") throw new Exception("Consent boundary");
            allow = true;
            mock.Outcomes.Enqueue(429);
            mock.Outcomes.Enqueue(503);
            var completed = await Run();
            if (completed.Markdown != "سلام" || ledger.EstimatedUsage != 15 || mock.Posts != 3 ||
                mock.PostTimes[1] - mock.PostTimes[0] < TimeSpan.FromMilliseconds(90))
                throw new Exception("Retry-After or attempt reservations");
            var requests = mock.Requests;
            allow = false;
            var hit = await Run();
            if (mock.Requests != requests || hit.CacheHits != 1 || hit.ChangedSegments != 1 ||
                ledger.EstimatedUsage != 15 || hit.Markdown != completed.Markdown)
                throw new Exception("Full cache hit contacted Azure or consumed quota");
            allow = true;
            credentials.Save("dummy-three");
            if ((await Run()).CacheHits != 0 || mock.Posts != 4) throw new Exception("Rotated key reused cache");

            // A protected block separates the paragraphs beyond the context radius.
            var separator = "\n\n```\n" + new string('x', 300) + "\n```\n\n";
            session.SetDocument(new("partial", "Alpha" + separator + "Beta"));
            await Run();
            session.SetDocument(new("partial-next", "Alpha" + separator + "Gamma"));
            var partial = await Run();
            if (partial.CacheHits != 1 || shown?.CodePoints != 5 || shown.Segments != 1)
                throw new Exception("Partial hit consent did not describe just the miss");
            session.SetDocument(new("new-context", "# Title\n\nAlpha" + separator + "Gamma"));
            if ((await Run()).CacheHits != 1) throw new Exception("Changed context reused Alpha");
            session.SetDocument(new("bypass", "Fresh"));
            await session.TranslateAsync(workflow, pair, pairs, useCache: false);
            if ((await Run()).CacheHits != 0) throw new Exception("Bypass wrote a cache entry");
            if ((await session.TranslateAsync(workflow, pair, pairs, useCache: false)).CacheHits != 0)
                throw new Exception("Bypass read a cache entry");
            session.SetDocument(new("two", "سلام"));
            var reverse = await session.TranslateAsync(workflow, new LanguagePair("fa","en"), pairs);
            if (reverse.Markdown != "Hello" || shown?.DocumentId != "two" || shown.Pair.Source != "fa")
                throw new Exception("Reverse consent");
            mock.Outcomes.Enqueue(401);
            var before = mock.Posts;
            try { await Run(); throw new Exception("Auth accepted"); } catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.Unauthorized) { }
            if (mock.Posts != before + 1) throw new Exception("Retried authentication");
            for (int i = 0; i < 3; i++) mock.Outcomes.Enqueue(4080);
            before = mock.Posts;
            var used = ledger.EstimatedUsage;
            try { await Run(); throw new Exception("Timeout accepted"); } catch (TaskCanceledException) { }
            if (mock.Posts != before + 3 || new AzureUsage(directory).EstimatedUsage != used + 12)
                throw new Exception("Timeout accounting or retry cap");
            var limited = new AzureWorkflow(transport, new AzureUsage(directory, 1), (_, _) => Task.FromResult(true));
            before = mock.Requests;
            try { await session.TranslateAsync(limited, pair, pairs); throw new Exception("Quota accepted"); }
            catch (InvalidOperationException) { }
            if (mock.Requests != before) throw new Exception("Quota sent data");
            var pace = new AzureUsage(Path.Combine(directory, "pace"));
            await pace.AttemptAsync(100, () => Task.FromResult(true), default);
            var timer = Stopwatch.StartNew();
            using (var stop = new CancellationTokenSource(5))
            {
                try { await pace.AttemptAsync(1, () => Task.FromResult(true), stop.Token); throw new Exception("Pacing ignored cancellation"); }
                catch (OperationCanceledException) { }
            }
            await pace.AttemptAsync(1, () => Task.FromResult(true), default);
            if (timer.ElapsedMilliseconds < 150 || pace.EstimatedUsage != 101)
                throw new Exception("Pacing or cancellation reservation");
            credentials.Remove();
            if (File.Exists(Path.Combine(directory, "credential.bin"))) throw new Exception("Credential removal");
            Console.WriteLine("Mock Azure policy and Windows credential checks passed.");
        }
        finally { Directory.Delete(directory, true); }
    }

    private sealed class PolicyHandler : HttpMessageHandler
    {
        internal readonly Queue<int> Outcomes = new();
        internal readonly List<TimeSpan> PostTimes = new();
        private readonly Stopwatch timer = Stopwatch.StartNew();
        internal int Requests, Posts;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            Requests++;
            if (req.Method == HttpMethod.Get)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("""{"translation":{"en":{},"fa":{}}}""") });
            Posts++;
            PostTimes.Add(timer.Elapsed);
            var code = Outcomes.Count == 0 ? 200 : Outcomes.Dequeue();
            if (code == 4080) throw new TaskCanceledException("Synthetic ambiguous timeout");
            using var payload = JsonDocument.Parse(req.Content!.ReadAsStringAsync(token).GetAwaiter().GetResult());
            var target = req.RequestUri!.Query.Contains("to=fa") ? "fa" : "en";
            var text = target == "fa" ? "سلام" : "Hello";
            var response = new HttpResponseMessage((HttpStatusCode)code)
                { Content = new StringContent(JsonSerializer.Serialize(payload.RootElement.EnumerateArray().Select(_ => new { translations = new[] { new { text, to = target } } }))) };
            if (code == 429) response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(100));
            return Task.FromResult(response);
        }
    }
}

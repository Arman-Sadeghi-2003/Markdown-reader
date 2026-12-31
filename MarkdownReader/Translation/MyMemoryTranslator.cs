using System.Collections.Frozen;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MarkdownReader.Translation;

internal enum MyMemoryFailure { Input, Declined, LocalBudget, BudgetUnavailable, ProviderQuota, RateLimited, Timeout, Transport, InvalidReply }
internal sealed class MyMemoryException(MyMemoryFailure reason) : Exception(reason.ToString())
{
    internal MyMemoryFailure Reason => reason;
}

internal sealed record MyMemoryDisclosure(Guid Operation, LanguagePair Pair, int Units, int Requests, string? Email, int UsedUnits)
{
    internal int DailyLimit => Email == null ? 5_000 : 50_000;
    internal bool BudgetWarning => UsedUnits + Units >= DailyLimit * 0.8;
    internal const string Destination = "api.mymemory.translated.net";
    internal const int MaximumAttempts = 3;
}

internal sealed class MyMemoryTranslator : ITranslationProvider, ISessionCacheProvider, IDisposable
{
    private static readonly ProviderCapabilities Manifest = new("mymemory", "get-v1",
        new LanguagePair[] { new("en", "fa"), new("fa", "en") }.ToFrozenSet(), false);
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static IReadOnlySet<LanguagePair> Directions => Manifest.Pairs;
    internal Action<int, int>? Progress { get; set; }
    public CacheScope CacheScope { get; }
    private readonly MyMemoryBudget budget;
    private readonly Func<MyMemoryDisclosure, CancellationToken, Task<bool>> consent;
    private readonly string? email;
    private readonly HttpClient http;
    private readonly SemaphoreSlim dispatch = new(1);
    private readonly TimeSpan pace;
    private DateTimeOffset nextAttempt;

    internal MyMemoryTranslator(Func<MyMemoryDisclosure, CancellationToken, Task<bool>> consent, string? email = null)
        : this(consent, email, MyMemoryBudget.ForUser(), new HttpClientHandler
            { AllowAutoRedirect = false, UseCookies = false }, TimeSpan.FromSeconds(1)) { }

    internal MyMemoryTranslator(Func<MyMemoryDisclosure, CancellationToken, Task<bool>> consent, string? email,
        MyMemoryBudget budget, HttpMessageHandler handler, TimeSpan pace)
    {
        if (email != null && (email.Length > 254 || !MailAddress.TryCreate(email, out var address) || address.Address != email))
            throw new MyMemoryException(MyMemoryFailure.Input);
        var account = email == null ? "anonymous" : Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(email)));
        CacheScope = new(Manifest.ProviderId, Manifest.Revision, account,
            $"https://{MyMemoryDisclosure.Destination}/get;mt=1;split=1;api-plan=1");
        this.email = email;
        this.budget = budget;
        this.consent = consent;
        this.pace = pace;
        http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return Task.FromResult(Manifest);
    }

    private sealed record Piece(string Text, bool Send);
    private static IEnumerable<Piece> Split(string text, CancellationToken token)
    {
        int start = 0;
        while (start < text.Length)
        {
            token.ThrowIfCancellationRequested();
            if (char.IsWhiteSpace(text[start]) && text.AsSpan(start, StringInfo.GetNextTextElementLength(text.AsSpan(start))).IsWhiteSpace())
            {
                int boundary = start;
                do
                {
                    boundary += StringInfo.GetNextTextElementLength(text.AsSpan(boundary));
                } while (boundary < text.Length && char.IsWhiteSpace(text[boundary]) &&
                    text.AsSpan(boundary, StringInfo.GetNextTextElementLength(text.AsSpan(boundary))).IsWhiteSpace());
                yield return new(text[start..boundary], false);
                start = boundary;
                continue;
            }
            int end = start, bytes = 0, lastSpace = -1;
            while (end < text.Length)
            {
                int length = StringInfo.GetNextTextElementLength(text.AsSpan(end));
                var element = text.AsSpan(end, length);
                if (element.Contains('\n') || element.Contains('\r')) break;
                if (element.IsWhiteSpace()) lastSpace = end;
                int size;
                try { size = Utf8.GetByteCount(element); }
                catch (EncoderFallbackException) { throw new MyMemoryException(MyMemoryFailure.Input); }
                if (size > 500) throw new MyMemoryException(MyMemoryFailure.Input);
                if (bytes + size > 500) { if (lastSpace > start) end = lastSpace; break; }
                bytes += size;
                end += length;
            }
            if (end > start)
            {
                string slice = text[start..end].TrimEnd();
                if (slice.Length > 0) yield return new(slice, true);
                if (start + slice.Length < end) yield return new(text[(start + slice.Length)..end], false);
                start = end;
            }
        }
    }

    public async Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation)
    {
        using var job = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        job.CancelAfter(TimeSpan.FromMinutes(10));
        var token = job.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!Manifest.Pairs.Contains(batch.Pair) || batch.Segments.Count > 10_000 ||
                batch.Segments.Sum(s => (long)s.Text.Length) > 1_000_000 ||
                batch.Segments.Select(s => s.Id).Distinct().Count() != batch.Segments.Count)
                throw new MyMemoryException(MyMemoryFailure.Input);
            var plan = batch.Segments.Select(s => (s.Id, Parts: Split(s.Text, token).ToArray())).ToArray();
            var queries = plan.SelectMany(s => s.Parts).Where(p => p.Send);
            var disclosure = new MyMemoryDisclosure(batch.OperationId, batch.Pair, queries.Sum(p => p.Text.Length), queries.Count(), email,
                queries.Any() ? budget.Used(token) : 0);
            if (disclosure.Units > disclosure.DailyLimit - disclosure.UsedUnits) throw new MyMemoryException(MyMemoryFailure.LocalBudget);
            if (disclosure.Requests > 0 && !await consent(disclosure, token).WaitAsync(token).ConfigureAwait(false))
                throw new MyMemoryException(MyMemoryFailure.Declined);
            var results = new List<Segment>();
            await dispatch.WaitAsync(token).ConfigureAwait(false);
            try
            {
                int completed = 0;
                foreach (var segment in plan)
                {
                    var output = new StringBuilder();
                    foreach (var part in segment.Parts)
                    {
                        token.ThrowIfCancellationRequested();
                        output.Append(part.Send ? await Query(part.Text, disclosure, token).ConfigureAwait(false) : part.Text);
                        if (part.Send) Progress?.Invoke(++completed, disclosure.Requests);
                    }
                    results.Add(new(segment.Id, output.ToString()));
                }
            }
            finally { dispatch.Release(); }
            token.ThrowIfCancellationRequested();
            return new(batch.OperationId, results);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { throw new MyMemoryException(MyMemoryFailure.Timeout); }
    }

    private async Task<string> Query(string text, MyMemoryDisclosure job, CancellationToken token)
    {
        string uri = "https://" + MyMemoryDisclosure.Destination + "/get?mt=1&q=" + Uri.EscapeDataString(text)
            + "&langpair=" + Uri.EscapeDataString(job.Pair.Source + "|" + job.Pair.Target)
            + (email == null ? "" : "&de=" + Uri.EscapeDataString(email));
        for (int attempt = 1; ; attempt++)
        {
            var wait = nextAttempt - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, token).ConfigureAwait(false);
            budget.Reserve(text.Length, job.DailyLimit, token);
            token.ThrowIfCancellationRequested();
            nextAttempt = DateTimeOffset.UtcNow + pace;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            MyMemoryFailure failure;
            try
            {
                using var reply = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                var body = await ReadBody(reply.Content, timeout.Token).ConfigureAwait(false);
                int status = (int)reply.StatusCode;
                using var json = Parse(body);
                JsonElement root = json?.RootElement ?? default;
                string Field(string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value)
                    ? value.ToString() : "";
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("quotaFinished", out var exhausted) &&
                    exhausted.ValueKind is not (JsonValueKind.True or JsonValueKind.False) &&
                    !(exhausted.ValueKind == JsonValueKind.String && bool.TryParse(exhausted.GetString(), out _)))
                    throw new MyMemoryException(MyMemoryFailure.InvalidReply);
                string details = Field("responseDetails");
                string providerText = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("responseData", out var payload) &&
                    payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("translatedText", out var message) &&
                    message.ValueKind == JsonValueKind.String ? message.GetString()! : "";
                if (providerText.StartsWith("MYMEMORY WARNING: YOU USED ALL AVAILABLE", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Field("quotaFinished"), "true", StringComparison.OrdinalIgnoreCase) ||
                    details.Contains("MYMEMORY WARNING: YOU USED ALL AVAILABLE", StringComparison.OrdinalIgnoreCase))
                    throw new MyMemoryException(MyMemoryFailure.ProviderQuota);
                if (reply.IsSuccessStatusCode)
                {
                    if (!int.TryParse(Field("responseStatus"), out status)) throw new MyMemoryException(MyMemoryFailure.InvalidReply);
                    if (status == 200)
                    {
                        if (details.Length != 0 || !root.TryGetProperty("responseData", out var data) || data.ValueKind != JsonValueKind.Object ||
                            !data.TryGetProperty("translatedText", out var result) || result.ValueKind != JsonValueKind.String)
                            throw new MyMemoryException(MyMemoryFailure.InvalidReply);
                        string output = result.GetString()!;
                        if (output.StartsWith("MYMEMORY WARNING:", StringComparison.OrdinalIgnoreCase))
                            throw new MyMemoryException(MyMemoryFailure.InvalidReply);
                        if (string.IsNullOrWhiteSpace(output) || output.Length > text.Length * 16 + 128)
                            throw new MyMemoryException(MyMemoryFailure.InvalidReply);
                        return output;
                    }
                }
                if (status != 429 && status != 408 && status is not (500 or 502 or 503 or 504))
                    throw new MyMemoryException(MyMemoryFailure.InvalidReply);
                failure = status == 429 ? MyMemoryFailure.RateLimited : MyMemoryFailure.Transport;
                var retry = reply.Headers.RetryAfter;
                var delay = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow);
                if (delay > TimeSpan.FromSeconds(30)) throw new MyMemoryException(failure);
                if (delay.HasValue && delay.Value > TimeSpan.Zero)
                {
                    var earliest = DateTimeOffset.UtcNow + delay.Value;
                    if (earliest > nextAttempt) nextAttempt = earliest;
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { failure = MyMemoryFailure.Timeout; }
            catch (HttpRequestException) { failure = MyMemoryFailure.Transport; }
            catch (IOException) { failure = MyMemoryFailure.Transport; }
            token.ThrowIfCancellationRequested();
            if (attempt >= MyMemoryDisclosure.MaximumAttempts) throw new MyMemoryException(failure);
        }
    }

    private static JsonDocument? Parse(byte[] body)
    {
        try { return JsonDocument.Parse(body); } catch (JsonException) { return null; }
    }

    private static async Task<byte[]> ReadBody(HttpContent content, CancellationToken token)
    {
        const int limit = 64 * 1024;
        if (content.Headers.ContentLength > limit) throw new MyMemoryException(MyMemoryFailure.InvalidReply);
        using var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var body = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            if (body.Length + count > limit) throw new MyMemoryException(MyMemoryFailure.InvalidReply);
            body.Write(buffer, 0, count);
        }
        return body.ToArray();
    }

    // A cancelled caller can finish while the transport unwinds and releases the semaphore.
    public void Dispose() => http.Dispose();
}

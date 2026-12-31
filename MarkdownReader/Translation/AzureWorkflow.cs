using System.Net;
using System.Net.Http;
using System.Text;

namespace MarkdownReader.Translation;

internal sealed record CloudDisclosure(string DocumentId, string SourceHash, LanguagePair Pair, int Segments,
    int PreservedRanges, int CodePoints, long MonthlyUsed, int MonthlyBudget)
{
    internal string Provider => "Azure Translator v3";
    internal bool BudgetWarning => MonthlyUsed + CodePoints >= MonthlyBudget * 0.8;
}

internal sealed class AzureWorkflow(AzureTranslator transport, AzureUsage usage,
    Func<CloudDisclosure, CancellationToken, Task<bool>> confirm, Func<string>? credentialEpoch = null)
{
    internal CacheScope? CacheScope => credentialEpoch == null ? null :
        new("azure-translator", "v3", transport.CacheEndpointScope + ":" + credentialEpoch());

    internal async Task<ITranslationProvider> AuthorizeAsync(DocumentSnapshot document, LanguagePair pair, TranslationPlan plan,
        string hash, IReadOnlyList<Segment> misses, CancellationToken token)
    {
        var count = misses.Sum(edit => edit.Text.EnumerateRunes().Count());
        var disclosure = new CloudDisclosure(document.Id, hash, pair, misses.Count, plan.Preserved.Count,
            count, usage.EstimatedUsage, usage.Budget);
        if (disclosure.MonthlyUsed + count > usage.Budget) throw new InvalidOperationException("Azure monthly local budget exhausted.");
        if (count != 0 && pair.Source != pair.Target && !await confirm(disclosure, token).WaitAsync(token)) throw new OperationCanceledException("Cloud transfer declined.");
        token.ThrowIfCancellationRequested();
        return new AuthorizedProvider(transport, usage);
    }

    private sealed class AuthorizedProvider(AzureTranslator transport, AzureUsage usage) : ITranslationProvider
    {
        public Task<ProviderCapabilities> DiscoverAsync(CancellationToken cancellation) => transport.DiscoverAsync(cancellation);

        public async Task<BatchReply> TranslateAsync(TranslationBatch batch, CancellationToken cancellation)
        {
            var output = new List<Segment>();
            var pending = new List<Segment>();
            int cost = 0;
            async Task FlushAsync()
            {
                var request = batch with { Segments = pending.ToArray() };
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        var reply = await usage.AttemptAsync(cost, () => transport.TranslateAsync(request, cancellation), cancellation);
                        output.AddRange(reply.Segments);
                        break;
                    }
                    catch (Exception e) when (attempt < 2 && !cancellation.IsCancellationRequested && Transient(e))
                    {
                        var delay = (e as AzureHttpException)?.RetryAfter ??
                            TimeSpan.FromMilliseconds((1 << attempt) * 250 + Random.Shared.Next(100));
                        if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellation);
                    }
                }
                pending.Clear();
                cost = 0;
            }
            int pendingId = 0;
            var pieces = Split(batch.Segments);
            foreach (var piece in pieces)
            {
                var segment = new Segment(pendingId++, piece.Text);
                int length = segment.Text.EnumerateRunes().Count();
                if (length > 20_000) throw new ArgumentException("Segment exceeds Azure batch limit.");
                if (pending.Count == 100 || cost + length > 20_000) await FlushAsync();
                pending.Add(segment);
                cost += length;
            }
            if (pending.Count > 0) await FlushAsync();
            var joined = new List<Segment>();
            int index = 0;
            foreach (var group in pieces.GroupBy(p => p.OriginalId))
            {
                var text = new StringBuilder();
                foreach (var piece in group) text.Append(output[index++].Text).Append(piece.Separator);
                joined.Add(new(group.Key, text.ToString()));
            }
            return new(batch.OperationId, joined);
        }

        private static bool Transient(Exception error) => error is OperationCanceledException ||
            error is HttpRequestException http && (http.StatusCode is null or HttpStatusCode.TooManyRequests ||
            (int)http.StatusCode >= 500);
        private sealed record Piece(int OriginalId, string Text, string Separator);

        private static List<Piece> Split(IReadOnlyList<Segment> segments)
        {
            var pieces = new List<Piece>();
            foreach (var segment in segments)
            {
                var text = segment.Text;
                int start = 0, end = 0, count = 0, boundary = -1;
                foreach (var rune in text.EnumerateRunes())
                {
                    if (++count > 20_000)
                    {
                        if (boundary <= start) throw new ArgumentException("Sentence exceeds Azure batch limit.");
                        int next = boundary;
                        while (next < end && text[next] == ' ') next++;
                        pieces.Add(new(segment.Id, text[start..boundary], text[boundary..next]));
                        start = next;
                        count = text[start..end].EnumerateRunes().Count() + 1;
                        boundary = -1;
                    }
                    end += rune.Utf16SequenceLength;
                    if (rune.Value == ' ' && end >= 2 && text[end - 2] is '.' or '?' or '!' or '؟' or '。')
                        boundary = end - 1;
                }
                pieces.Add(new(segment.Id, text[start..], ""));
            }
            return pieces;
        }
    }
}

internal sealed class AzureHttpException(HttpStatusCode code, TimeSpan? retryAfter)
    : HttpRequestException("Azure Translator request failed.", null, code)
{
    internal TimeSpan? RetryAfter { get; } = retryAfter;
}

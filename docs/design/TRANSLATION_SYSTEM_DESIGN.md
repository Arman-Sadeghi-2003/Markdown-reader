# API Translation System — v2.0

| Field | Value |
| --- | --- |
| Product | Markdown Reader (.NET 10 / WPF / WebView2) |
| Baseline | develop `2ea665d61a158f8cbd88ba4219095bc307d4c6df` |
| Revision | v2.0 — proposed technical baseline |
| Date | 2026-12-28 |
| Direction | Owner requested an API-first reset, selectively reusing existing code |
| Status | AT0 legacy assessment approved. AT1 architecture approved. |

This is the active design, not an implementation claim. The former [design](../archive/TRANSLATION_SYSTEM_DESIGN_v1.md) and [implementation evidence](../archive/translation-feature-implementation-v1.md) are historical. The new milestones start independently; prior code and tests are reuse candidates, not automatic completion evidence.

## 1. Scope and priorities

- Translate eligible readable Markdown and plain-text content via REST APIs. MyMemory was the first online prototype candidate. The shared pipeline also supports locally served inference through Ollama Local.
- Preserve the original file byte-for-byte, Markdown structure, local assets, code, identifiers, numeric values and links. Report exclusions and actual changed coverage.
- Provide explicit source/target, consent, cancellable work, original/translated preview and safe PDF/Markdown export.
- Qualify English ↔ Persian first, then additional languages and directions independently. No hardcoded two-language architectural limit or promise that every language is supported.
- Ordinary reading and original PDF export remain offline. No local model, Python, Docker, GPU, shared paid key, automatic provider fallback or agent is needed for the MVP.
- Exclude Azure/Google credential workflows, native inference and side-by-side from the new MVP; future adapters require their own gates. Leave previous source intact until validated migration and owner-approved retirement.

## 2. Architecture and reuse

```mermaid
flowchart TD
  UI[Translation settings / preview] --> Host[Trusted WPF boundary]
  Host --> Session[Immutable document session]
  Session --> Plan[Eligible spans and protected content]
  Plan --> Cache[Validated cache]
  Cache -->|Misses| Consent[Consent and quota]
  Consent --> Provider[API provider abstraction]
  Provider --> MM[MyMemory REST]
  Provider --> Ollama[Ollama Cloud]
  Provider --> Local[Ollama Local]
  MM --> Validate[Correlate, validate and reconstruct]
  Ollama --> Validate
  Local --> Validate
  Cache -->|Hits| Validate
  Validate --> Commit[Active revision and operation check]
  Commit --> UI
  UI --> Export[Existing PDF and separate Markdown export]
```

Keep HTTP, document state, credentials/settings and policy in C#; WebView2 receives bounded serialized display data only. Prefer existing platform APIs and the desktop project structure. No new framework, parser or database by default.

### AT1 integration decisions

Keep the existing `ITranslationProvider` methods and batch records. `TranslationCatalog` intersects the provider's directional pairs with independently qualified directions. For MyMemory, discovery reads a local versioned manifest with a stable provider ID, revision and detection disabled. An explicit same-language selection or empty plan completes locally. An unavailable direction stops before disclosure.

| Owner | Proposed responsibility |
| --- | --- |
| WPF settings and trusted viewer bridge | WPF obtains consent for a host-created operation. The viewer can request display actions. The host resolves document identity, verifies message origin/schema and controls every network and file operation. |
| TranslationSession | Own the immutable snapshot, active operation ID and cancellation token from planning through publication. Pass that same ID into the runner's batch. Invalidate consent on changes to document revision, direction, provider, email or payload. |
| TranslationPlan and caches | Plan and protect source spans. Look up scoped results, reconstruct in source order and validate the whole variant before publishing new cache entries. Keep persistent caching opt-in. |
| TranslationBatchRunner | Dispatch approved misses through the existing provider interface. Check operation ID, cardinality and unique segment IDs, then restore input order. |
| MyMemory adapter | Preflight misses locally with the same splitter used at dispatch. Own byte limits, piece ordinals, fixed transport, response bounds, attempt reservations and retry timing. Return one reassembled result per original segment ID. Keep paths, protected maps and source outside the eligible spans in the host. |
| Preview and export | Consume only the validated variant selected in the session. Reuse the current viewer, PDF path and Markdown Save As. |

## 3. MyMemory API contract

Official endpoint: HTTPS GET `https://api.mymemory.translated.net/get`. Individually URL-encode `q` (text), `langpair` (e.g. `en|fa`), `mt=1`, optional `de` (valid user-provided email). Use no mandatory key, no `/set`, no contribution of document/translation pairs. Fixed approved host; reject redirects. Do not log request URI, queries or raw responses.

| Published constraint | Proposed handling |
| --- | --- |
| 500 UTF-8 bytes per q | Split eligible sentences into pieces at safe grapheme/word boundaries, preserve separators; one piece per GET. Reject unsplittable items. No multi-paragraph requests. |
| 5,000 characters/day anonymous | Estimate locally, warn at 80%, reserve per submitted attempt and stop at limit or provider exhaustion |
| 50,000 characters/day with valid email | Optional user-entered address, disclosed before use, no shared embedded email |
| Quota scope/reset not established locally | Local daily budget is a conservative estimate, not authoritative remaining balance. Confirm accounting/reset/scope at AT0/AT2. Never evade limits. |

Validate HTTP status and JSON envelope (`responseStatus`, `quotaFinished`, `responseData.translatedText`, error details). Reject quota/error messages, missing results, malformed data or unsafe expansion; map each piece to one original segment ID and preserve order. `match` measures source similarity, not translation accuracy. Unchanged legitimate text may be returned; disclose changes and do not claim untranslated text was translated.

Use a versioned direction manifest (no unsupported assumption of a live language-catalog endpoint). Explicit source/target; no Auto unless separately documented and verified. Only qualified directions ship. Cache identities depend on provider, endpoint, revision/epoch, pair, source/context, options, user scope and parser/pipeline version.

Proposed operational defaults: one in-flight request, initial one-second pacing, 30-second per-call timeout, at most two bounded transient retries and ten-minute job deadline. Honor Retry-After within bounds, account for retries/ambiguous timeouts, do not retry permanent input/auth/quota failures. Verify policy at AT2. No silent fallback.

Preflight each uncached segment into ordered pieces at sentence or word boundaries, falling back to whole grapheme clusters. Retain boundary whitespace locally and preserve it on reassembly. Measure the UTF-8 bytes of each decoded query before URL encoding. A protected span or single grapheme that cannot be handled intact stops preflight before consent or HTTP.

Show uncached character estimate, piece count, destination, exclusions, retry ceiling and whether an email will be sent. The approved local safeguard uses UTF-16 code units per submitted query and a rolling 24-hour window. Actual provider accounting remains unverified. Enforce the 500-byte UTF-8 limit separately and treat provider-reported exhaustion as authoritative. Use one transactional ledger shared by app instances for the Windows user, separate from the cache. Apply the relevant tier limit to aggregate local usage. Reserve atomically before each attempt, including retries. Keep ambiguous sends charged, stop on provider exhaustion, and fail closed if reservation storage is unavailable. Shared network traffic may exhaust the provider earlier. Persist only the counters and timestamps needed for accounting.

Provider documentation (reviewed 2026-12-28): [API specification](https://mymemory.translated.net/doc/spec.php), [usage limits](https://mymemory.translated.net/doc/usagelimits.php), [terms](https://mymemory.translated.net/terms-and-conditions). Before release review data handling/retention, terms, traffic restrictions and accessibility; use synthetic samples only until consent and policy are in place.

### Ollama Cloud adapter

Ollama Cloud is an optional provider with its own token policy under the common session, consent, cache and validation contracts. The implemented adapter uses the hosted Chat Completions endpoint and local reply validation. The MyMemory contract above applies only to MyMemory. Model compatibility, account limits, latency and technical translation quality still require live qualification. [Implemented architecture](../ARCHITECTURE.md#ollama-cloud-api-provider) · [Ollama Cloud](https://docs.ollama.com/cloud)

### Ollama Local adapter

Ollama Local uses the same Chat Completions request and validation flow. It sends eligible text to the approved local endpoint after verifying the selected model against the native catalog. Endpoint and model are part of the cache scope. The local adapter uses request timeouts and generation limits, and provider selection is explicit throughout the job. [Implemented architecture](../ARCHITECTURE.md#ollama-local-api-provider)

## 4. Document lifecycle, security and storage

1. Bind immutable source, hash, document ID, revision, selected provider/pair and operation ID to each request. Plan eligible spans and estimate uncached payload before disclosure.
2. Require explicit document-bound consent before any document text leaves the machine (including detection). Disclose destination, text scope, possible email transmission, quota and exclusions. No network on open or preview, and full cache hits send no text.
3. Translate misses, reconstruct with nonoverlapping source spans in reverse order, context-escape replacements, compare structure and local anchor targets against bundled renderer parity. Protect code, URLs, paths, IDs, numeric values, math, raw HTML and front matter. Preserve unsupported constructs. Never treat provider content as trusted markup.
4. Commit only a fully validated, active operation. On cancellation, navigation, reload, quota failure or error, prevent stale commits and preserve original/last valid variant. No partial result marked complete.
5. Switch variants locally and export active validated variant. Separate atomic Markdown Save As must reject original aliases and handle referenced assets explicitly; original bytes unchanged. Review mixed RTL/LTR, Persian ZWNJ and glyph shaping. Existing rasterized RTL PDF limitation must be disclosed.
6. Session cache default; consider opt-in persistent encrypted validated payloads after AT4 review. Never reuse old provider results under new provider identity. Keep quota accounting independent of cache clears; purge/disable, expiry and corruption recovery. No raw text, URI, email, path, key or response in diagnostic logs. Use bounded input size, segment count, output expansion and deadlines.
7. Validate trusted WebView2 origin, revision, operation and message schema on request/reply; preserve CSP/sanitization and image sandbox. No provider-driven tools or file writes.

The session moves from planning to awaiting consent for misses, dispatch, validation and publication. A full cache hit proceeds directly to validation. A refusal, cancellation or stale operation ends the job. Cancellation reaches pacing delays, retries, HTTP reads and reconstruction. Recheck the active operation and revision before scheduling each attempt and under the session lock at publication.

Expose bounded host-defined outcomes for unsupported input, consent declined, quota exhausted, rate limited, timeout, transport failure, invalid response, validation failure, cancellation and stale operation. Retry only transient transport failures, transient server responses and temporary rate limits within the attempt and deadline bounds. A quota signal takes precedence over a retryable status. An excessive Retry-After ends the job. Diagnostics may record outcome, count and elapsed time. Discard provider error bodies before reporting to the UI.

Structured JSON/Mermaid translation is separately gated at AT6: allowlisted human-readable fields/quoted node labels only, validate schema/topology, preserve IDs/levels/links and unsupported diagrams. No inferred reconstruction of flattened exports. No OCR.

## 5. Acceptance gates

| ID | Gate |
| --- | --- |
| V2-01 | AT0 inventory and explicit reuse/replace/defer decisions for exact source revision; approved architecture |
| V2-02 | Request encoding, byte boundaries incl. Persian Unicode and protected text, ordered mapping, bounded error/cancel handling mocked |
| V2-03 | Consent, quota/reservation/retry/cross-instance policy, no diagnostic data leakage, no automatic fallback or contribution |
| V2-04 | Original hash, Markdown syntax, anchors, assets, protected values and stale/cancel behavior verified |
| V2-05 | Cache isolation, revalidation, expiry/clear, disabled mode and full-hit no-network behavior |
| V2-06 | Explicit qualified directions, accessible UI, coverage, real/mock separation, no network on ordinary viewing |
| V2-07 | Active-preview PDF/Markdown Save As, RTL visual review, safe paths and conditional structured content |
| V2-08 | Live synthetic EN→FA and FA→EN, intended network without VPN, documented quota behavior, representative documents and privacy/terms review |
| V2-09 | Two bilingual reviewers, 100 synthetic technical segments per direction; at least 90% adequacy ≥4/5, no critical meaning reversals or changed protected values; additional pairs individually qualified |
| V2-10 | Windows core/viewer regression, dependency/license audit, migration/rollback and owner sign-off before retiring legacy behavior |

**AT1 review criteria.** Owner approval accepts the component boundaries and the following observable outcomes for later verification. No runtime gate has been executed for AT1.

| Fixture and seam | Required result |
| --- | --- |
| Fake provider and session with a cache hit, refusal, changed email or replaced document during consent | Zero outgoing calls for full hits and refusals. Changed consent inputs invalidate dispatch. A late reply cannot replace the active variant. |
| Injected HTTP handler with 499/500/501-byte inputs, Persian combining marks, protected spans and reordered or missing results | Each query fits the byte limit. Reassembly preserves separators and segment identity. Invalid or incomplete output cannot publish. |
| Two app instances contending for the last reservation, timeout after send, explicit quota reply and cancellation during backoff | At most one reservation succeeds at the limit. The ambiguous attempt remains counted. Exhaustion and cancellation schedule no further attempts. |
| Foreign-origin viewer request, malformed or oversized provider reply and mixed cache hits/misses | Reject untrusted requests and invalid output. Diagnostics contain no payload or URL. Only a fully validated current variant reaches preview, cache and export. |

These gates are prospective; prior T0–T7 evidence is not v2 acceptance. Track progress in the [active plan](../planning/translation-feature-implementation.md).

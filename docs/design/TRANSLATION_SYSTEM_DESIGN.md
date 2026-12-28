# API Translation System — v2.0

| Field | Value |
| --- | --- |
| Product | Markdown Reader (.NET 10 / WPF / WebView2) |
| Baseline | develop `2ea665d61a158f8cbd88ba4219095bc307d4c6df` |
| Revision | v2.0 — proposed technical baseline |
| Date | 2026-12-28 |
| Direction | Owner requested an API-first reset, selectively reusing existing code |
| Status | Documentation approved for update; AT0–AT7 implementation and release acceptance pending |

This is the active design, not an implementation claim. The former [design](../archive/TRANSLATION_SYSTEM_DESIGN_v1.md) and [implementation evidence](../archive/translation-feature-implementation-v1.md) are historical. The new milestones start independently; prior code and tests are reuse candidates, not automatic completion evidence.

## 1. Scope and priorities

- Translate eligible readable Markdown and plain-text content via online REST APIs; MyMemory is the first prototype candidate because direct keyless EN→FA calls succeeded.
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
  MM --> Validate[Correlate, validate and reconstruct]
  Cache -->|Hits| Validate
  Validate --> Commit[Active revision and operation check]
  Commit --> UI
  UI --> Export[Existing PDF and separate Markdown export]
```

Keep HTTP, document state, credentials/settings and policy in C#; WebView2 receives bounded serialized display data only. Prefer existing platform APIs and the desktop project structure. No new framework, parser or database by default.

AT0 checks actual legacy implementation and tests. The observed contract in [TranslationBatchRunner.cs](../../MarkdownReader/Translation/TranslationBatchRunner.cs) is `ITranslationProvider.DiscoverAsync(CancellationToken)` and `TranslateAsync(TranslationBatch, CancellationToken)`. Treat it as a candidate, not an immutable requirement. Maintain provider-neutral operation/segment IDs, direction, capabilities, provider revision, cache scope, cancellation and safe typed errors. MyMemory-specific limits, transport and quota must not leak into parser or viewer.

| Reuse candidate | Decision rule |
| --- | --- |
| TranslationPlan / Markdig span edits and structural checks | Reuse if exact-source and renderer parity pass |
| TranslationSession / TranslationBatchRunner / TranslationCatalog | Review generic provider path and consent seam; adapt without duplicating orchestration |
| SegmentCache / PersistentCache | Validate isolation, expiry, encryption, key version and no-network hits; use existing stores only if suitable |
| Preview switching, PDF export, MarkdownSave | Reuse only after lifecycle, asset and visual tests pass |
| Translation settings and provider-specific usage | Adapt/redesign for keyless API; keep legacy mock clearly labeled until migration |
| Azure / Google / ONNX | Not MVP dependencies. Preserve historical code/evidence, do not delete as part of this design |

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

Provider documentation (reviewed 2026-12-28): [API specification](https://mymemory.translated.net/doc/spec.php), [usage limits](https://mymemory.translated.net/doc/usagelimits.php), [terms](https://mymemory.translated.net/terms-and-conditions). Before release review data handling/retention, terms, traffic restrictions and accessibility; use synthetic samples only until consent and policy are in place.

## 4. Document lifecycle, security and storage

1. Bind immutable source, hash, document ID, revision, selected provider/pair and operation ID to each request. Plan eligible spans and estimate uncached payload before disclosure.
2. Require explicit document-bound consent before any document text leaves the machine (including detection). Disclose destination, text scope, possible email transmission, quota and exclusions. No network on open or preview, and full cache hits send no text.
3. Translate misses, reconstruct with nonoverlapping source spans in reverse order, context-escape replacements, compare structure and local anchor targets against bundled renderer parity. Protect code, URLs, paths, IDs, numeric values, math, raw HTML and front matter. Preserve unsupported constructs. Never treat provider content as trusted markup.
4. Commit only a fully validated, active operation. On cancellation, navigation, reload, quota failure or error, prevent stale commits and preserve original/last valid variant. No partial result marked complete.
5. Switch variants locally and export active validated variant. Separate atomic Markdown Save As must reject original aliases and handle referenced assets explicitly; original bytes unchanged. Review mixed RTL/LTR, Persian ZWNJ and glyph shaping. Existing rasterized RTL PDF limitation must be disclosed.
6. Session cache default; consider opt-in persistent encrypted validated payloads after AT4 review. Never reuse old provider results under new provider identity. Keep quota accounting independent of cache clears; purge/disable, expiry and corruption recovery. No raw text, URI, email, path, key or response in diagnostic logs. Use bounded input size, segment count, output expansion and deadlines.
7. Validate trusted WebView2 origin, revision, operation and message schema on request/reply; preserve CSP/sanitization and image sandbox. No provider-driven tools or file writes.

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

These gates are prospective; prior T0–T7 evidence is not v2 acceptance. Track progress in the [active plan](../planning/translation-feature-implementation.md).

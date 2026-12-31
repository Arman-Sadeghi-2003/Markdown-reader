# Translation System Design

> Historical v1 specification, superseded by the [API-first v2 design](../design/TRANSLATION_SYSTEM_DESIGN.md). Preserved for evidence and reuse assessment; not the active roadmap.

| Field | Value |
|---|---|
| Product | Markdown Reader |
| Baseline | 3.0.3.0, develop baseline `f058b5cc34e0646824af027c6f5eb96379b5dcb4`, .NET 10 / WPF / WebView2 |
| Specification | v1.0, proposed |
| Date | 2026-12-25 |
| Approval | Pending developer approval |
| Scope | Design only; no implementation authorization |

## 1. Purpose and evidence

Intelligent Document Translation (IDT) translates the readable content of an opened document without changing its original file or breaking its structure. It supports a bring-your-own-credential cloud provider and an optional native offline engine. No AI agent is necessary for the core pipeline.

Baseline evidence: [Architecture](../ARCHITECTURE.md), [User Guide](../USER_GUIDE.md), [Development](../DEVELOPMENT.md), [historical issues](../archive/LEGACY_ISSUES.md), and [issue register](../ISSUE_FEATURE_REGISTER.md). Original evidence is preserved in the baseline commit. All new components, defaults and targets below are proposals.

## 2. Scope and release boundaries

MVP: provider-driven multilingual translation with English ↔ Persian as mandatory primary quality-assurance pairs, Azure Text Translation F0, provider-independent contracts, headings, prose, lists, tables, links, alt text, original/translated preview, cancellation, session cache, PDF export and separate Markdown save. From the first release, expose all provider-supported language pairs qualified by the application release gates in section 9; do not hardcode an English/Persian-only selector. The exact shipping catalog is determined by evidence, not a promised language count. Unsupported constructs remain intact and are reported. Advanced release: structured fences, supported Mermaid labels, persistent cache, native ONNX provider and side-by-side view. Google and Ollama are optional later adapters, not dependencies of the MVP.

Non-goals: editing the source, OCR or translating pixels in figures, translating executable code, autonomous agents, automatic cloud fallback, hosting a shared API key, promising unlimited cloud service, and repairing missing structure in flattened exports. Full-document means all eligible readable text, with explicit coverage reporting for excluded elements.

## 3. Architectural decisions

| ID | Proposed decision | Rationale |
|---|---|---|
| ADR-01 | Host-owned deterministic coordinator | Keep credentials and network out of WebView2 |
| ADR-02 | Azure REST via HttpClient first | Avoid an unnecessary SDK dependency |
| ADR-03 | Markdig AST and source spans | Protect source syntax; verify parity with Marked |
| ADR-04 | Immutable original and derived variants | Preserve read-only behavior |
| ADR-05 | Session cache default, persistent opt-in | Confidentiality before convenience |
| ADR-06 | ONNX CPU provider behind feasibility gate | No Python or GPU requirement at runtime |
| ADR-07 | Fail closed on structural mismatch | No silently damaged documents |
| ADR-08 | Explicit provider and consent | No unexpected upload or billing |
| ADR-09 | Optional model download, no bundled weights initially | Keep base installer small |
| ADR-10 | No changes to existing CSP | Preserve viewer trust boundary |

## 4. Architecture

```mermaid
flowchart TD
  UI[Viewer translation controls] --> Host[WPF validated message gateway]
  Host --> Session[Document session and coordinator]
  Session --> Parse[Parse and protect source]
  Parse --> Cache[Cache lookup]
  Cache --> Router[Selected provider]
  Router --> Azure[Azure Text API]
  Router --> ONNX[Optional ONNX CPU worker]
  Router --> Future[Future adapters]
  Azure --> Validate[Validate and reconstruct]
  ONNX --> Validate
  Future --> Validate
  Cache -->|Cache hit| Validate
  Validate --> Commit[Current document and request check]
  Commit --> UI
  UI --> PDF[Existing PDF snapshot exporter]
```

Keep the current single desktop project initially. Proposed namespace `MarkdownReader.Translation` contains Abstractions, Models, Providers, Parsing, Validation, Caching, Security and Services. The host owns the source snapshot and operation lifecycle; a thin `translation-controls.js` owns only presentation. Do not put provider logic in MainWindow. Introduce a composition root and explicit service lifetimes; a reusable HttpClient, bounded coordinator and disposable inference sessions. No DI framework is required initially.

## 5. Document lifecycle and state

1. Existing file decoder produces immutable source, source hash, document ID and revision. Keep original path only in host.
2. User selects provider, source language or Auto, target, options; show coverage and estimated billable characters before cloud consent.
3. Create operation ID bound to document ID, revision, source hash, provider and options. Cancel any previous operation for that document.
4. Build translation plan, resolve cache hits, translate remaining segments, validate and reconstruct.
5. Atomically publish a complete variant only if operation, revision and viewer origin still match. Original remains available throughout.
6. Switching original/translated does not call provider. Re-render using the existing pipeline and preserve original image base directory.
7. Opening another file, changed source on F5, closing window or leaving trusted viewer cancels pending work. F5 on unchanged source may restore a validated in-memory variant; otherwise show original. Never apply stale replies.

States: Idle → Planning → AwaitingConsent (cloud only) → Translating → Validating → Completed; terminal Cancelled, Failed or Stale. Only Completed can replace the active translated variant. Explicit partial preview, if added later, must be labeled incomplete and not exported as a completed translation.

## 6. Logical contracts (not application code)

| Contract | Required fields / behavior |
|---|---|
| ProviderDescriptor | Stable ID, display name, locality, capabilities, supported pairs, model revision or cache epoch, limits |
| TranslationRequest | Operation ID, source/target language, ordered segment IDs and texts, options, deadline |
| TranslationSegment | Stable ID, source span, kind, text, context group, protected-token map (host only) |
| TranslationResult | Segment IDs, translated texts, detected language if available, usage estimate, warnings, provider revision |
| TranslationPlan | Source hash, parser version, eligible/excluded spans, batches, estimated usage |
| DocumentVariant | Original identity, target language, validated Markdown, coverage, provenance, creation time |
| TranslationError | Stable error code, retryable flag, safe message, optional retry-after; no raw document or credentials |

Provider operations: GetCapabilities, GetSupportedLanguages, ValidateConfiguration, TranslateBatch; all asynchronous, cancellable and bounded. Provider receives only approved text and necessary language/context metadata, not local paths, full AST or secret-bearing protected maps. Coordinator owns retry, batching, caching, reconstruction and final validation. Provider response must match expected IDs exactly; positional APIs are mapped by adapter after checking cardinality. Unknown, duplicate or missing results fail the batch. No provider may write files or invoke tools based on document content.

## 7. Structural preservation

Use Markdig configured to match the viewer's GFM subset. Build a non-overlapping source-span edit plan, validate bounds and apply replacements in reverse offset order. Preserve untouched decoded source exactly, including newline style. Original file bytes never change. Avoid full AST serialization that normalizes unrelated syntax. Compare structural fingerprints before/after, then run renderer parity fixtures with the bundled Marked version. Escape translated text according to its Markdown context; never treat provider output as trusted markup.

| Element | Rule |
|---|---|
| Headings | Translate visible text, preserve level; maintain anchor mapping |
| Paragraphs, quotes | Translate coherent sentence groups, preserve block boundaries |
| Emphasis, strike, links | Translate text; preserve delimiters and link destination/title policy |
| Lists and tasks | Preserve nesting, numbering, checkbox state |
| Tables | Translate headers and natural-language cells; preserve row/column counts, alignment, escape pipes/newlines |
| Inline and fenced code | Preserve verbatim, including language identifiers |
| Images | Translate alt text; preserve path, URL and asset bytes |
| Reference links | Preserve reference IDs and definitions; translate visible label only |
| Math, numeric literals, units | Protect recognized expressions, values and units; do not convert |
| Raw HTML | Preserve entire block initially; never translate scripts or attributes |
| YAML/front matter | Preserve by default |
| Unknown fences | Preserve and report |
| Plain text | Translate paragraphs, preserve blank lines and line endings |
| Compatibility mode | Translate a deterministic normalized copy only after parity tests; otherwise disclose unsupported mode |

Inline protected tokens must be unique, collision-resistant, scoped to operation and segment, and validated for exact multiplicity and permitted order. Prefer span-level translation where safe; use placeholders for contextual translation only when provider preserves them. On corruption, retry once with smaller safe spans or fail. Never guess missing tokens. Protect identifiers, URLs, paths, commands, secrets explicitly marked by user and glossary do-not-translate terms. Do not claim automatic secret detection is complete.

Internal heading links: build old-to-new anchor map using the viewer's actual slug algorithm, including duplicates. Rewrite only document-local fragments whose targets are known, or retain stable explicit anchors if renderer supports them. Validate all originally resolvable local links; external links unchanged. Saved Markdown must remain navigable in the supported viewer.

## 8. Structured blocks and Mermaid

Priority bars: parse JSON with strict schema, translate label and human-readable rating only when renderer supports localized rating; preserve level and canonical rating where used for interpretation. Validate uniqueness after translation; on collisions preserve original labels or reject block with warning. Roadmaps: translate title and description; preserve milestone IDs, order and unknown fields. Serialize only supported fields or patch JSON spans; validate JSON and renderer behavior. Do not translate arbitrary JSON.

Mermaid: phase-gated allowlist beginning with explicit quoted flowchart node labels and edge labels. Preserve graph direction, node IDs, topology, classes, styles, directives and links. Parse with the bundled Mermaid version, compare extracted topology where supported and render in strict mode. Unsupported diagram types or ambiguous syntax remain unchanged with coverage warning. Never use regex-only global replacement. Figures are not OCR-translated. Diagram zoom/pan lifecycle remains unchanged; existing keyboard controls must pass regression tests.

## 9. Multilingual support and language qualification

Use canonical BCP 47 tags internally, provider-specific mapping at adapters (`fa` for Persian). Auto detection is not equivalent to existing script-direction detection; resolve document language from provider detection or explicit user choice, with mixed-language segments handled only where supported. Do not send text for cloud detection before consent. For low-confidence or mixed inputs, request explicit source language. Same-language requests return original without charge.

Set translated preview language and direction from target metadata, with existing manual direction override retained. Preserve Unicode, ZWNJ, combining marks, Persian kaf/yeh and bidirectional isolation for embedded code and numbers. Do not globally normalize protected text. Test Persian and Arabic separately; preserve code LTR and RTL table column order. Existing RTL PDF export is rasterized, not searchable/selectable; disclose this limitation. Additional scripts require font and PDF checks before advertising support.

### Provider-driven language catalog (MVP)

- Discover source/target capabilities through GetSupportedLanguages and GetCapabilities, using provider metadata or a versioned offline model manifest. Normalize to BCP 47 while retaining provider-specific codes, script variants and direction metadata. Do not infer arbitrary pair support from independent source and target lists unless the provider explicitly supports that combination.
- Intersect provider capabilities with a versioned application qualification catalog (provider/revision, language or script, pair restrictions, preview, Markdown and PDF evidence). Expose all qualified pairs from the first release; show unavailable pairs with a reason or omit them. English and Persian are mandatory, not an exclusive allowlist. Candidate coverage includes Latin, Cyrillic, Arabic, Hebrew, CJK and Indic scripts; no candidate is claimed supported before validation.
- Refresh capabilities on explicit provider configuration/refresh, cache the last validated catalog with provenance and expiry, and handle discovery failure without inventing support. Metadata-only requests must not send document content; disclose network use and retain the existing consent boundary for document translation and detection. Revalidate selection when provider or capabilities change; reject unsupported pairs before sending text. No silent fallback.
- Source Auto is offered only where detection is supported; resolve uncertain or unsupported detected pairs explicitly. Display searchable language names and script variants, retain one target per job, and preserve manual direction override.
- Qualify each exposed language with representative Unicode, shaping, line breaking, font coverage, mixed-direction, Markdown round-trip and PDF visual fixtures; qualify provider pair restrictions and synthetic translation smoke cases. A failed gate disables the affected pair or language until corrected. Record evidence and limitations in the release catalog. English ↔ Persian receives the full bilingual quality gate; additional advertised pairs require documented semantic review appropriate to their risk, with no critical meaning reversals or protected-value changes. Do not equate provider availability with verified translation quality.

## 10. Azure F0 provider

Use official Text Translation REST API v3.0, HTTPS POST to the configured official Translator endpoint, target language query and optional explicit source. Credentials are user-owned; regional header supplied when required by resource configuration. No shared embedded key. Restrict endpoint to approved official hosts; do not follow redirects carrying credentials. Use the text API, not paid Document Translation.

Microsoft publishes F0 at 2 million characters per month [R1]. Request limit is 50,000 characters across targets and 1,000 array entries; F0 throughput limit is separately 2 million characters/hour, paced across the hour [R2]. Unicode code points, not UTF-16 code units, are the billing basis [R3]. Persian `fa` is supported [R4]. Discover the current multilingual text-translation catalog and pair capabilities from official provider metadata; verify the selected API version and metadata contract at T0. Account availability, region and eligibility must be verified by user; free tier is not a promise of availability in every jurisdiction.

Proposed conservative defaults: one target per job; 20,000 code points and 100 segments per batch, one concurrent request, pacing under 30,000 code points/minute, 30-second per-request timeout, two retries maximum for transient failures with jitter and Retry-After. Split at sentence boundaries, never split protected tokens or grapheme clusters. Reject a single oversized unsplittable segment. Count all submitted characters including placeholders and retries. Local monthly budget defaults to 1.8M as a safety margin; usage is an estimate, not authoritative billing. Warn at 80%, stop at budget, never switch SKU or provider automatically. Shared resource use outside app may consume quota. Timeouts may already have incurred charges; reserve budget before attempts and mark ambiguous charges conservatively.

HTTP 400/401/403: stop with configuration/input error; 429: honor retry-after within job deadline or stop; 5xx/network timeout: bounded retry; malformed response: reject. No response body or key in logs. Provide settings test with synthetic text only and explicit consent. Check current provider terms and retention policy before release.

## 11. Native offline ONNX feasibility

Candidate: M2M100 418M, multilingual encoder-decoder, MIT model card and Persian language support [R5]. An Optimum ONNX export exists [R6]; this is evidence of export feasibility, not proof of working .NET integration. ONNX Runtime is MIT [R7], SentencePiece Apache-2.0 [R8]. No Python runtime is planned for end users; offline export tooling may use Python during development only.

Required model bundle: encoder graph, decoder graph (and cached decoder if applicable), external weights, vocabulary, SentencePiece model, language-token mapping, generation configuration, manifest, hashes and license notices. Implement tokenizer parity including normalization, source language token, EOS and target forced BOS. Implement autoregressive generation with attention masks, decoder cache, EOS termination, token cap, cancellation and detokenization. Validate graph input/output names, shapes, opset and runtime compatibility. Do not assume ONNX Runtime GenAI supports this architecture. CPU execution provider first; optional acceleration only after separate validation.

Prefer a pinned upstream export or reproducible conversion from pinned original weights; third-party quantized models require provenance review. FP32 weights alone approximate 1.67 GB (418M × 4 bytes); INT8 theoretical weights approximate 418 MB, excluding graph duplication, metadata and working memory. Actual disk and RAM must be measured. Quantization can degrade Persian quality. Optional isolated worker process is preferred if native faults or memory pressure threaten WPF stability; no network access during inference. Load lazily, release on idle, cancel between decode steps and terminate worker on unresponsive cancellation.

Feasibility gate: run a clean Windows x64 .NET 10 machine without Python/GPU/network; compare tokenizer IDs and deterministic greedy outputs against pinned reference on 100 bilingual cases; verify no truncation, Persian correctness, and native dependency loading. Benchmark 8 GB and 16 GB RAM CPU machines, cold/warm startup, 1k/10k/50k character documents, peak working set and disk. Proposed target on reference 4-core/16 GB machine: 10k chars within 120 seconds, peak incremental RAM under 4 GB, cancellation acknowledgement within 2 seconds. These are unmeasured targets, not claims. If missed, optimize, revise with approval, or defer offline provider; do not block ordinary viewing.

Model manager: explicit download/import, pinned HTTPS source, signed release manifest or trusted embedded hashes, verify all files before atomic activation, reject traversal/reparse points, cap disk usage, no executable model scripts, no remote code, rollback on failure. Allow offline import and uninstall. Verify telemetry is disabled or absent via network-denied test.

## 12. Caching and storage

Session-only default. Persistent SQLite opt-in under per-user application data, separate from WebView2 storage. Use Microsoft.Data.Sqlite rather than EF Core unless complexity justifies ORM. Cache key uses canonical length-delimited encoding of source segment text/hash, context hash, source/target language, provider ID, model revision/cache epoch, glossary/options, parser and pipeline versions, and user/account scope. Never key by file path alone. Unknown cloud model version uses configurable epoch and TTL. Validate cached results again before reconstruction.

Proposed persistent schema: CacheEntry(key primary key, encrypted payload, createdUtc, lastAccessUtc, expiryUtc, byteCount, schemaVersion); UsageLedger(period, providerAccountScope, reservedCodePoints, estimatedSubmittedCodePoints). Store no API keys, paths or raw source in ledger. Use parameterized SQL, transactions, bounded LRU (default 100 MiB), 30-day TTL, clear-cache action and corruption recovery. Encrypt persistent translation payloads with Windows user-scoped DPAPI; acknowledge that metadata and same-user malware remain risks. Cache disabled mode bypasses reads/writes. Deletion is logical, not guaranteed forensic erasure. No cross-user sharing. Commit only validated segments; no incomplete document marked complete.

## 13. Security and privacy

Threat model: malicious Markdown, hostile provider response, credential theft, stale messages, model tampering, confidential cache, excessive resource use, unexpected billing and prompt injection in future LLM adapters.

- Validate WebView2 message origin and current exact trusted viewer location, document/revision/operation IDs, schema and size before accepting or replying. Never inject into external pages. JSON serialize bridge arguments; no string-built executable content.
- Keep existing CSP and DOMPurify fail-closed behavior; treat translated Markdown as untrusted. Reject newly introduced raw HTML, external links, image references, directives or executable structures outside approved edits.
- Store credentials in Windows Credential Manager or DPAPI CurrentUser; never JavaScript, localStorage, repository, logs or plaintext settings. Provide remove/rotate controls.
- Explicit cloud consent per document revision/provider/target, with text disclosure, estimated volume and exclusions. No upload on open, preview, cache hit or offline failure. Never silently fall back to cloud. Consent is not a substitute for organizational data policy.
- Bound document size (proposed 1 MiB decoded UTF-8 for translation), segment count (10,000), response expansion, time, concurrency and model resources. Ordinary viewing remains available for larger files. No provider-driven file access, commands or tool calls.
- Keep existing relative image sandbox; translated text cannot introduce asset paths. Saving to a different directory requires explicit copy of allowed assets or safe relative path rebasing with warning; never copy unrelated files.
- Future LLM adapter: no tools, strict structured output, no secrets in prompt, document text treated as data, validate all output. No automatic agent actions.

## 14. UI and export

Toolbar Translate opens settings: provider, source, target, coverage, estimated quota, consent and optional diagram labels. Show phase and completed/total segments, cancel, retry and actionable error. Original/Translated toggle, visible language/provider badge and incomplete coverage warning. Keyboard accessibility, screen reader labels and RTL layout. Side-by-side deferred; preserve scroll position where practical. Disable translation when no file or foreign page active; do not disable original reading during job.

PDF exports the active validated variant using existing snapshot path, waits for figures/diagrams/fonts and uses target direction. Export name includes target language. Save translated Markdown via explicit Save As, default `<name>.<lang>.md`, UTF-8, atomic write and overwrite confirmation; never overwrite original path even through aliases. Preserve original image context and validate destination. Export does not make provider calls.

## 15. Operational behavior and observability

Record operation ID, provider ID, duration, segment counts, cache hits, estimated characters and sanitized error category only; local diagnostics opt-in, no document text, file path, keys or raw responses. Use bounded job deadline (proposed 10 minutes cloud, configurable offline), cancellation tokens throughout, no blocking UI thread. Dispose sessions and temporary buffers. On shutdown cancel and await bounded cleanup. On failure retain original and last validated variant, report reason and allow explicit retry. Offline viewing and PDF export must continue when provider unavailable.

## 16. Dependency and license register

| Component | Role | Published license / status | Release gate |
|---|---|---|---|
| Markdig | AST | BSD-2-Clause; NuGet listing verified [R9] | Pin compatible version, retain notices, parity tests |
| Microsoft.ML.OnnxRuntime | Native inference | MIT upstream [R7] | Verify exact NuGet RID assets, third-party notices, telemetry |
| M2M100 418M | Model | MIT model card [R5] | Pin weights/revision, verify redistribution notices |
| Optimum ONNX export | Candidate graphs | MIT model card [R6] | Verify provenance and all artifacts |
| SentencePiece | Tokenizer | Apache-2.0 upstream [R8] | Choose managed binding or native DLL, verify its own license and parity |
| Microsoft.Data.Sqlite | Cache | MIT upstream [R10] | Audit native SQLite bundle and transitive licenses |
| HttpClient / DPAPI | Transport / protection | Platform APIs; exact package if required pending | Confirm .NET 10 Windows compatibility |
| Azure Translator | Cloud service | Service terms, not an OSS library [R1–R4] | Account, region, privacy and SKU review |
| Google / Ollama | Future adapters | Not approved; service/model-specific terms | Separate review before addition |

No dependency version is approved by this specification. Published upstream licenses were checked, not the exact resolved package graph. Before implementation lock versions and hashes, generate SBOM, audit vulnerabilities and transitive/native licenses, include notices and required attribution in distribution. No noncommercial model admitted for commercial-capable distribution. No claim that model licensing resolves all training-data or jurisdictional questions. Existing dependencies remain unchanged.

## 17. Milestones and gates

| ID | Deliverable | Exit gate |
|---|---|---|
| T0 | Architecture approval and dependency spike | Owner approves ADRs, parser parity, Azure account feasibility, multilingual qualification plan and license inventory |
| T1 | Provider-neutral core and fake provider | Structural fixtures, cancellation, deterministic reconstruction pass |
| T2 | Azure adapter | Dynamic catalog and pair validation, synthetic live EN↔FA and additional qualified-language smoke tests, quota and error tests, no secret leakage |
| T3 | Viewer and exports | Original/translated toggle, qualified multilingual preview/PDF, safe Save As, navigation regression tests |
| T4 | Cache and privacy | Session cache, optional persistent cache, expiry and isolation tests |
| T5 | Native ONNX spike and optional provider | Tokenizer/model parity, quality, CPU and offline gates in section 11 |
| T6 | Structured blocks and supported Mermaid | Schema/topology validation and unsupported coverage tests |
| T7 | Additional providers and side-by-side | Separate provider/license approval and regression gates |

Dependencies: T0→T1→T2→T3; T4 after T1, persistent cache before its release; T5 spike may run after T0, integration after T1; T6 after T1/T3; T7 after stable core. MVP release requires T0–T3 and session cache portion of T4. T5/T6 not implied complete by MVP. No calendar estimates until spike results. Each milestone requires evidence, review and explicit owner acceptance.

## 18. Risk register

| Risk | Severity | Mitigation / release condition |
|---|---|---|
| Syntax corruption | High | AST spans, fingerprints, fail closed |
| Incorrect technical translation | High | Bilingual review, glossary, original toggle |
| Cloud disclosure | Critical | Explicit consent, host-only network, offline option |
| Credential leakage | Critical | OS-backed storage, redacted logs |
| Stale response or foreign page injection | Critical | Origin and operation checks at commit |
| Unexpected charges | High | F0 resource, conservative budget, retry accounting |
| ONNX memory or latency | High | CPU benchmark, optional worker, defer if gate fails |
| Tokenizer mismatch | High | Reference parity tests |
| Model tampering or license violation | High | Pinned hashes, provenance and notices |
| Broken anchors or figures | High | Link map, asset context and export tests |
| Multilingual bidi/font regressions | High | Per-language/script fixtures, visual PDF checks and qualification catalog |
| Stale or unsupported language capabilities | High | Versioned discovery, pair validation, explicit unavailable state; no silent fallback |
| Cache leakage | High | Opt-in encrypted payload, isolation and purge |
| Parser divergence | High | Marked parity fixtures and unsupported reporting |
| Network outage | Medium | Bounded retry, original remains usable |
| Unsupported Mermaid/flattened source | Medium | Preserve and report, no inferred topology |
| Dependency vulnerability | High | SBOM, lockfile, scanning and release review |

## 19. Acceptance criteria and test matrix

All criteria are proposed; no tests have been executed. Use synthetic fixtures, fake providers, mocked HTTP, clean Windows integration tests and explicitly authorized live tests. Keep a reproducible evidence report per milestone.

| ID | Acceptance criterion | Verification |
|---|---|---|
| AC01 | Original file SHA-256 unchanged after success, failure, cancel and export | Integration |
| AC02 | All eligible segments returned exactly once or job fails | Unit/property |
| AC03 | Protected code, URLs, paths, numbers and IDs unchanged | Golden fixtures |
| AC04 | Heading levels, list nesting, table shape and task states unchanged | AST comparison |
| AC05 | Placeholder deletion, duplication or collision rejected | Adversarial fake |
| AC06 | Originally resolvable internal anchors still resolve | Renderer integration |
| AC07 | EN→FA and FA→EN mandatory; all qualified provider pairs selectable; same-language no translation call | Integration |
| AC08 | Persian ZWNJ, mixed code, digits and RTL table order render correctly | Visual fixtures |
| AC09 | No network traffic on open or offline translation | Network-denied test |
| AC10 | Cloud calls only after matching explicit consent | Mock gateway |
| AC11 | Credentials never present in bridge, cache or logs | Security inspection |
| AC12 | Malicious translated markup cannot execute or add unsafe destinations | Security fixtures |
| AC13 | Foreign page receives no document or result | Navigation regression |
| AC14 | Open B while A translating; A result never applied to B | Race test |
| AC15 | Changed source on F5 invalidates previous operation | Lifecycle test |
| AC16 | Cancel stops scheduling new batches and prevents commit | Concurrency test |
| AC17 | UI stays responsive while translating | Windows integration |
| AC18 | Azure batches within request and pacing limits | Mock boundary tests |
| AC19 | Quota exhausted stops job without paid fallback | Mock ledger |
| AC20 | 429 retry-after honored; auth failures not retried | HTTP tests |
| AC21 | Ambiguous timeout conservatively counted | Ledger test |
| AC22 | Cache hit makes no provider request | Unit/integration |
| AC23 | Changed language, model, context or pipeline invalidates cache | Unit |
| AC24 | Disabled cache never reads/writes persistent entries | Integration |
| AC25 | Persistent cache encrypted, expiry and clear function work | Storage tests |
| AC26 | Corrupt cache safely discarded, original available | Fault injection |
| AC27 | Translated PDF retains tables, figures, diagram layout and direction | PDF visual review |
| AC28 | Save As never overwrites source and assets resolve or warning shown | File integration |
| AC29 | Unsupported elements unchanged and coverage warning visible | Golden fixtures |
| AC30 | Priority levels and roadmap IDs unchanged | Structured fixtures, T6 |
| AC31 | Supported Mermaid labels translate without topology changes | Diagram fixtures, T6 |
| AC32 | Unsupported Mermaid remains valid and unchanged | Diagram fixtures, T6 |
| AC33 | Existing diagram keyboard controls and zoom pass | Regression |
| AC34 | ONNX runs without Python/GPU/network | Clean Windows, T5 |
| AC35 | Tokenizer and greedy generation parity on 100 cases | Reference comparison, T5 |
| AC36 | ONNX performance meets approved CPU/RAM targets | Benchmark, T5 |
| AC37 | Tampered model bundle rejected before load | Security, T5 |
| AC38 | All exact dependencies and notices audited | Release checklist |
| AC39 | Offline viewing and existing PDF export unchanged | Regression |
| AC40 | No silent provider fallback or unapproved data transfer | End-to-end |
| AC41 | Dynamic provider catalog handles script variants, pair restrictions, refresh, expiry and discovery failure | Mock/integration |
| AC42 | Unsupported or unqualified pairs cannot submit text; provider changes revalidate selection; Auto requires detection capability | Integration |
| AC43 | Each advertised language passes preview, Unicode, Markdown and PDF qualification with recorded evidence | Visual/golden fixtures |
| AC44 | Additional advertised pairs pass documented synthetic smoke and risk-based semantic review; mandatory EN↔FA quality gate remains intact | Provider/reviewer evidence |

Quality gate for mandatory English ↔ Persian pairs: proposed 100 synthetic technical segments per direction, including negation, numeric values, instructions, terminology and mixed scripts; two bilingual reviewers score adequacy and fluency 1–5. Proposed pass: at least 90% adequacy ≥4, no critical meaning reversals or changed protected values, and all structural criteria pass. Record disagreements and adjudicate. Compare Azure and ONNX independently; do not assume one passes because the other does. Additional pairs follow section 9 qualification and risk-based semantic review, with the evidence and limitations recorded per provider; do not claim the EN↔FA quantitative threshold for untested pairs. Human review remains necessary for consequential translations.

## 20. Approval checklist and unresolved decisions

Owner must approve: Azure-first rollout and BYOK; offline worker vs in-process after spike; session-only default and persistent opt-in; Markdig parser strategy; multilingual qualification policy, initial qualified catalog and construct scope; budget and performance targets; Save As asset policy; model download distribution; supported Mermaid subset; exact dependency versions after audit. Confirm actual source code and AGENTS.md before implementation. Register feature in `../ISSUE_FEATURE_REGISTER.md` only after explicit approval, using its template and next available ID. Do not modify existing documents or code as part of this proposal.

## 21. External verification references

Checked 2026-12-25; provider terms and limits may change.

- R1: [Azure Translator pricing](https://azure.microsoft.com/en-us/pricing/details/translator/)
- R2: [Azure Translator service limits](https://learn.microsoft.com/azure/ai-services/translator/service-limits)
- R3: [Azure Translator FAQ and character accounting](https://learn.microsoft.com/azure/ai-services/translator/faq)
- R4: [Azure Translator language support](https://learn.microsoft.com/azure/ai-services/translator/language-support)
- R5: [Original M2M100 418M model card](https://huggingface.co/facebook/m2m100_418M)
- R6: [Optimum M2M100 ONNX export](https://huggingface.co/optimum/m2m100_418M)
- R7: [ONNX Runtime license](https://github.com/microsoft/onnxruntime/blob/main/LICENSE) and [third-party notices](https://github.com/microsoft/onnxruntime/blob/main/ThirdPartyNotices.txt)
- R8: [SentencePiece license](https://github.com/google/sentencepiece/blob/master/LICENSE)
- R9: [Markdig NuGet and license](https://www.nuget.org/packages/Markdig)
- R10: [Microsoft.Data.Sqlite upstream repository and license](https://github.com/dotnet/efcore)

**End of proposed specification.**

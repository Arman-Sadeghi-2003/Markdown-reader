# API Translation System v2.0 — implementation plan

**Status:** new proposed baseline, 2026-12-28. Documentation reset requested by the owner; implementation is not started. The previous T0–T7 roadmap is superseded, not erased. See the [archived plan](../archive/translation-feature-implementation-v1.md), [archived design](../archive/TRANSLATION_SYSTEM_DESIGN_v1.md), and [active design/gates](../design/TRANSLATION_SYSTEM_DESIGN.md).

## Evidence and scope

- Direct PowerShell on the developer's computer: MyMemory returned status 200 and no quota exhaustion for Hello world plus five technical English→Persian sentences: document structure, dependency injection, asynchronous retrieval/cache, cancellation, and code-block preservation. The cache term was less specific. Source similarity is not accuracy; no production qualification or app integration is implied.
- LibreTranslate Cutie failed/timed out and Fedilab returned 403. Do not depend on these mirrors. VPN status, FA→EN, live quota behavior, full-document performance and privacy review remain unverified.
- Remote develop baseline `2ea665d61a158f8cbd88ba4219095bc307d4c6df` records T1 core, mocked Azure/T3 workflow, session and opt-in encrypted SQLite cache and a deferred M2M100 spike. The developer's supplied newer local documentation also reports Google adapter/workflow and structured translation tests. Those are not independently verified in this remote baseline; inspect the actual newer local revision before reuse. No code or past test rerun in this docs update.

## Milestones

All v2 milestones are pending, even when related v1 code exists. Work incrementally; record commit, fixture, expected/actual result and reviewer. Approval of this documentation does not authorize removal of legacy code or automatic progression past acceptance gates.

| ID | Deliverable | Exit evidence | Status |
| --- | --- | --- | --- |
| AT0 | Discovery and legacy assessment | Exact source inventory, provider/network/terms/quota feasibility, explicit reuse decisions and owner approval | Pending |
| AT1 | System architecture | Approved provider-neutral contracts, lifecycle, threat model, design and test seams | Pending |
| AT2 | API provider | MyMemory transport, UTF-8 segmentation policy, capability manifest, consent/usage policy and mocked HTTP suite | Pending |
| AT3 | Markdown pipeline | Validated span planning, reconstruction, preserved syntax/anchors/assets, cancellation and stale operation tests | Pending |
| AT4 | Caching and performance | Cache isolation, reuse/invalidation/clear, quota/reservation concurrency, measured bounded performance | Pending |
| AT5 | UI integration | Explicit real API provider and source/target; consent, progress/cancel/error and accessible variant switch | Pending |
| AT6 | Export and structured content | Original/derived export, Markdown Save As, RTL/PDF visual review; structured subset only if qualified | Pending |
| AT7 | Release and migration | Bilingual/live/no-VPN tests, terms/privacy, full applicable regressions, rollback and owner sign-off | Pending |

### AT0 — Discovery and legacy assessment

1. Inspect the branch actually used for implementation (including the newer local changes if present). Inventory source, dependencies, tests, current UI and supported formats. Mark each component reuse/adapt/replace/defer with rationale and test evidence.
2. Run separately authorized synthetic MyMemory FA→EN and no-VPN tests, verify byte/character restrictions, quota/accounting and acceptable terms. Do not infer universal access in Iran. Establish target document workload and quota UX, not a promise of unlimited translation.
3. Confirm scope and technical baseline; keep prior implementations untouched during discovery.

| Candidate | Initial disposition (not final) |
| --- | --- |
| Parser, protected spans, reconstruction and structural validation | Reuse if parity and source invariants pass |
| Provider contract, catalog, batch runner and session | Review/adapt at AT1; avoid duplicate coordinator |
| Window cache / encrypted persistent SQLite | Review/adapt at AT4; no cross-provider stale reuse |
| Preview switches, native settings, Markdown Save As, bundled PDF | Reuse/adapt after tests |
| Azure quota/key and Google OAuth | Out of MVP; retain code until approved migration |
| Offline sample mock | Test-only target; keep existing UX labeled until replacement |
| Native M2M100 | Deferred; retain benchmark evidence |

### AT1–AT2 — Contract and transport

Agree boundaries and error/consent model before coding. Use injected `HttpClient`/handler, explicit pair manifest and provider revision; fixed HTTPS GET, one piece ≤500 UTF-8 bytes, strict HTTP/envelope validation, no logged text/URI/email and no contribution calls. Unit-test Unicode boundaries (including ZWNJ and surrogate pairs), encoded query parameters, IDs/order, timeouts, Retry-After, malformed/quota replies and cancellation. Verify explicit consent, daily budget and optional email policy. A fake provider is a test seam, not a live translator.

### AT3–AT4 — Core and cache

Reuse only passing legacy components. Verify immutable original, span mapping, context escaping, headings/anchors, nested lists, tables, links, images, protected code/numbers and unsupported coverage. Separate planning from request and render; test race/reload/cancel and quota exhaustion. Cache validated misses, skip network on full hits and scope by provider/epoch/pair/options/account; leave ledger unaffected by cache purge. Measure request count, duration and memory on representative documents without bypassing service limits.

### AT5–AT6 — User workflow and exports

Design the real online translation controls around selected provider and explicit qualified languages, coverage/uncached estimate, consent, progress/error/cancel and original/translated switch. No mandatory credential or model setup. Preserve basic viewer usability offline. Wire existing exporter and safe separate Markdown Save As; inspect RTL mixed-script PDFs, image base/path conflicts, accessibility and navigation. Structured fields and Mermaid only after their own schema/topology/visual tests; keep the rest intact.

### AT7 — Qualification and migration

Apply V2-01–V2-10 in the design. Run targeted Windows .NET and Edge checks listed in [development](../DEVELOPMENT.md); rerun full relevant regressions for the migration. Retain historical results separately. Run authorized synthetic live cases in both directions and intended network, human bilingual review, quota and privacy/terms review, then owner acceptance. Only then propose removal of superseded production paths and an explicit rollback plan; do not erase old evidence. Update UI/user and architecture documentation with actual shipped behavior.

## Development workflow

Use `feature/api-translation-v2` for the reset. Keep develop/main intact during review. Record documentation and application updates in CHANGELOG Unreleased, and keep [IFR-004](../ISSUE_FEATURE_REGISTER.md#ifr-004-provider-neutral-document-translation) current. No implementation gate is satisfied by this document alone.

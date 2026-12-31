# Markdown Reader — Architecture

Application baseline: 4.0.0.0. Status: current implementation unless explicitly marked proposed.

## Architecture

```mermaid
flowchart LR
    User["Open, drop, or launch a local file"] --> Host["WPF shell"]
    Host -->|"Decoded text and document ID"| Viewer["WebView2 viewer"]
    Viewer -->|"Relative image request"| Host
    Host -->|"Image data URL or unavailable result"| Viewer
    Viewer --> Preview["Sanitized document preview"]
    Preview --> Export["PDF pagination and rendering"]
    Export --> File["Local PDF download"]
```

| Component | Responsibility |
| --- | --- |
| [WPF application](../MarkdownReader/App.xaml.cs) | Starts the window, registers legacy encoding support, and manages consent for Windows file associations. |
| [Window and WebView2 host](../MarkdownReader/MainWindow.xaml.cs) | Reads documents, manages navigation and startup readiness, and validates messages between the viewer and the desktop host. |
| [Local figure loader](../MarkdownReader/DocumentImages.cs) | Resolves supported images within the document folder and returns them as data URLs. |
| [Viewer](../MarkdownReader/Web/viewer.html) and [renderer](../MarkdownReader/Web/js/markdown-renderer.js) | Provide preview and direction controls, prepare document content, sanitize it, and display it. |
| [Compatibility processing](../MarkdownReader/Web/js/compatibility-preview.js) and [structured blocks](../MarkdownReader/Web/js/structured-blocks.js) | Recover recognizable structure from flattened exports and render priority bars and roadmaps. |
| [PDF exporter](../MarkdownReader/Web/js/pdf-export.js) | Takes a preview snapshot and lays it out as a paginated A4 PDF. |

The [project file](../MarkdownReader/MarkdownReader.csproj) copies the web assets into the application output directory. The host maps that directory to `https://app.local/` and opens `viewer.html`. Markdown parsing, sanitization, diagrams, fonts, and PDF generation use files bundled with the application. User-initiated external link navigation uses WebView2's history.

## Document lifecycle

1. The host accepts a path from the startup arguments, the Open File dialog, or drag and drop. It supports `.md`, `.markdown`, `.mdown`, `.mkd`, and `.txt`. A request received before the viewer is ready is held until navigation completes.
2. The host reads the file asynchronously. It honors UTF-8, UTF-16, and UTF-32 byte-order marks, then tries strict UTF-8 for files without a mark. Legacy fallback uses Windows-1256 when the text matches the Arabic-script byte heuristic, otherwise the current ANSI code page. If the requested code page is unavailable, the decoder falls back to Latin-1.
3. Before delivering the text, the host verifies that the request is current and the viewer is active. It assigns an opaque document ID and calls `window.__renderMarkdown(markdown, sameDocument, documentId)` with JSON-serialized arguments.
4. The viewer stores the source in a hidden textarea and renders the selected mode. Opening another file chooses a mode afresh. Reopening the same file within the current viewer keeps the mode selection. Returning to a freshly loaded viewer restores the current document from disk.

The host retains the current path and pending request in memory. The viewer owns its mode, text direction, pending image requests, and diagram controls. File-association consent is stored under the current user's registry settings. A per-user named mutex coordinates consent, registration, and cleanup across processes. Cleanup checks the registered executable path while holding that mutex. WebView2 uses a profile under `%APPDATA%/MarkdownReader`.

### Current experimental translation (legacy implementation)

The host retains a translation session for the active decoded document. The planner identifies eligible source spans, including allowlisted JSON fields and quoted rectangular node labels in simple top-level flowchart fences. It verifies parsed Markdown structure and structured-fence validity before committing a derived variant with source hash and provider provenance. Qualified provider catalogs have explicit refresh and expiry. Opening a document, loading a new page or closing the window invalidates prior work. The native settings dialog and mock preview are available. Live translation qualification is pending.

The internal Azure v3 adapter implements metadata discovery and bounded text translation over HTTP. Its contract is exercised with mocked requests. Cloud jobs obtain document-scoped consent before dispatch. Current-user DPAPI protects credentials and a local usage ledger serializes paced attempts and accounts for retries. The native translation dialog uses an in-memory HTTP handler for the mock workflow. Validated variants are delivered to the viewer with document and operation IDs. A Save As request is checked against the active viewer, document and host-owned variant. Live Azure acceptance is pending.

The native Translation settings window reads an immutable host snapshot and runs the translation planner on a worker thread. Credential management uses the per-user store. Opening the window performs no provider request.


The Google Cloud Translation Advanced v3 adapter implements the shared provider contract. After explicit selection and per-operation document consent, the desktop workflow reads an authorized-user ADC file from `GOOGLE_APPLICATION_CREDENTIALS` or the Windows gcloud default path. It exchanges the refresh token at Google's fixed OAuth endpoint and holds the bearer token for the operation. Discovery and translation use the selected project as the resource and quota project. The session binds dispatch to the approved snapshot and bypasses caches for Google jobs. The workflow is tested with injected HTTP handlers. Live qualification is pending.

The translation session stores validated segment results in a per-window FIFO cache, bounded to 4,096 entries and one million UTF-16 payload characters. Keys include source and adjacent context hashes (up to 128 UTF-16 units on each side), provider revision, account/configuration epoch, options, language direction, mode and parser/pipeline version. The host checks qualification and revalidates the reconstructed document even on a full hit. Only current, successfully committed jobs populate the cache.

The optional persistent tier uses Microsoft.Data.Sqlite.Core and the Windows system SQLite provider. A per-user mutex serializes transactions and cache resets. SQLite indexes hashed keys and stores timestamps alongside DPAPI CurrentUser ciphertext bound to each key. The 100 MiB limit applies to encrypted payload bytes. Opt-in state and the database live in `%LOCALAPPDATA%/MarkdownReader/TranslationCache`. Cache deletion is logical; metadata remains visible to the Windows user. Cache resets leave quota and credentials intact.

### API translation span planning

MyMemory and both Ollama adapters use the API document plan. It selects prose ranges within parsed text spans and leaves recognized numbers, technical tokens and destinations in the source between ranges. Common prose punctuation can travel with the text. Fenced and inline code and protected Markdown constructs retain their source bytes. Reconstruction validates replacements and the Markdown structure before publication. The API planning revision is part of each segment cache key.

### MyMemory API provider, document pipeline and caching (AT2–AT4)

The internal `MyMemoryTranslator` implements `ITranslationProvider` for English/Persian directions and remains available for mocked integration checks. The 4.0.0.0 desktop selector offers Ollama Local, Ollama Cloud, the offline demo and Google Cloud Translation. MyMemory discovery uses a local manifest. After local preflight and caller-supplied consent, the adapter sends eligible pieces to the fixed MyMemory GET endpoint. It bounds response size, rejects redirects and reassembles results by segment. `MyMemoryBudget` reserves each attempt in a separate per-user SQLite database. Session tests cover document-bound consent, publication of structurally validated variants and scoped cache reuse. MyMemory keys include the provider revision, endpoint/options, account digest or anonymous scope, direction, mode, text/context hashes and pipeline version. Both caches expire results after 30 days. A full hit reconstructs locally without consent, HTTP or a quota reservation.

### Ollama Cloud API provider

`OllamaCloudTranslationProvider` implements the same contract and API document pipeline for English ↔ Persian. After document-bound consent, it makes sequential, non-streaming Bearer-authenticated POST requests to the fixed Ollama Cloud endpoint. Each request contains one eligible segment and up to one nearby eligible span on either side. The adapter sends document data in a separate JSON-encoded user message, supplies no tools or response schema and bounds reply size. It accepts a single complete assistant text reply that satisfies the replacement allowlist. Batch correlation, final Markdown reconstruction and validation run before the active session can publish a preview or write cache entries. [Ollama Chat Completions](https://docs.ollama.com/api/openai-chat-completions)

The adapter allows an estimated 4,096 prompt tokens per request and caps generation at up to 2,048 tokens. Preflight estimates prompt usage from UTF-8 bytes plus framing allowance and reserves the completion cap for each miss against the configured per-job budget. Reported usage above that allowance counts toward the budget. A request has a 45-second timeout within the session's ten-minute deadline. Cancellation reaches HTTP and response reads. Auth, payment or quota, throttling and unavailable-model responses stop the job with local status messages. Each request has one attempt and stays with the selected provider. [Ollama API errors](https://docs.ollama.com/api/errors)

The Windows user store keeps the DPAPI-encrypted API key separate from the model and budget preferences under `%LOCALAPPDATA%/MarkdownReader/OllamaCloud`. Ollama cache keys include provider revision, endpoint, chosen model, credential digest and the context sent with the segment. Each job starts a fresh budget estimate for its cache misses. Ollama tracks account usage and billing separately. Preview, PDF and Markdown Save As use the shared validated variant.

### Ollama Local API provider

`OllamaLocalTranslationProvider` shares the Ollama chat prompt, bounded requests, reply validation and contextual document pipeline. Its configured base URL must use HTTP(S) on loopback or a private IP address and end in `/v1`. Both catalog and chat requests bypass proxies and reject redirects. Model discovery uses the sibling native `/api/tags` route. Uncached jobs require consent and verify the selected model against that catalog, excluding cloud tags and entries with remote metadata. The app sends chat requests without credentials to the configured `/v1/chat/completions` route. [Ollama model catalog](https://docs.ollama.com/api/tags)

The local adapter uses per-request timeouts within the existing job deadline and the shared per-request prompt and generation limits. Each local request runs independently of cloud account accounting. Its cache scope includes the local provider ID, normalized chat endpoint, model and revision. Model discovery and settings remain in the desktop host. Preview and export consume the same validated session variant.

### API-first qualification

The [design](design/TRANSLATION_SYSTEM_DESIGN.md) and [roadmap](planning/translation-feature-implementation.md) track planned qualification and migration. Historical Azure and offline inference evidence remains available. [Historical implementation evidence](archive/translation-feature-implementation-v1.md)

## Preview pipeline

- **Markdown** uses Marked with GitHub Flavored Markdown and hard line breaks enabled. The heading renderer generates anchors and disambiguates repeated headings within each document.
- **Compatibility** examines Marked tokens and transforms a copy of the source. It recognizes runs of numbered headings, removes complete known Mermaid stylesheet rules while retaining adjacent text, and converts complete priority and milestone groups into structured blocks. Automatic selection requires a recognized stylesheet with multiple inferred headings, or both kinds of inferred numbered sections. Users can switch modes from the Preview menu.
- **Plain text** sets the source as DOM text and uses wrapping styles to preserve line structure and readable spacing.

Markdown and Compatibility output pass through DOMPurify before insertion. After sanitization, the viewer prepares images, converts recognized structured blocks into labeled DOM elements, wraps tables for horizontal scrolling, and starts Mermaid for fenced diagrams. Each new render clears the previous diagram controls and pending image requests. Mermaid uses strict mode and isolates diagram errors so one failure can leave other diagrams usable.

After Mermaid renders, the viewer uses each SVG's viewBox to size its scrollable viewport. Zoom changes the SVG's layout size, and panning uses the viewport's scroll offsets. The diagram intercepts Ctrl+scroll locally and keeps the point under the pointer anchored where the scroll bounds allow. [Mermaid controls](../MarkdownReader/Web/js/mermaid-controls.js)

LTR and RTL can be selected manually. Auto counts script characters and chooses RTL when RTL characters outnumber their LTR counterparts and reach the configured minimum. Direction affects the reading layout and the PDF rendering path. [Direction detection](../MarkdownReader/Web/js/rtl-detection.js) · [Mermaid configuration](../MarkdownReader/Web/js/config.js)

## Local figures and the host boundary

The [image client](../MarkdownReader/Web/js/document-images.js) groups repeated references within a render. It sends a `document-image` message with the document ID, request ID, and relative path. The host checks both the message source and the current viewer location and matches the document ID before loading an image and again before replying. The viewer uses both IDs to route the response and drops replies for previous renders.

The loader decodes the path and validates its segments before reading. It rejects parent traversal, reparse points along the asset path, and unsupported extensions. Supported files are limited to **16 MiB per figure**. Missing, rejected, and undecodable images show a visible fallback with any supplied alt text.

The viewer's Content Security Policy defaults to denying resources and permits specific sources for local scripts, styles, fonts, and images. Inline scripts and styles remain enabled for the bundled viewer controls. Relative figures go through the scoped image loader. The bundled processing can run offline, while links that the user follows may take WebView2 away from the viewer.

## PDF export

1. The exporter loads jsPDF and html2canvas on demand from the bundle. It waits for the current figures, diagrams, and fonts before cloning the preview at a fixed printable width. The snapshot removes interactive buttons and fits whole diagrams independently of preview zoom and scroll.
2. jsPDF composes an A4 portrait document with 15 mm margins. The LTR path draws text and table cells as selectable PDF text. The RTL path uses browser-rendered images to preserve shaping and reading order. Priority segments and roadmap rows follow the direction-specific rendering path.
3. The exporter puts figures in document order, retains their aspect ratio, and moves whole figures or milestone rows to a new page when they fit there. Figures larger than the printable area are scaled to fit. Table headers repeat on continuation pages. Oversized raster content can span pages.
4. The viewer saves the PDF through jsPDF and removes the temporary snapshot when export finishes or fails.

See PDF implementation details below.

## Component inventory

## C# components

| File | Responsibility |
|---|---|
| [App.xaml.cs](../MarkdownReader/App.xaml.cs) | Starts the app, manages file association consent, and passes the startup document to the window. |
| [MainWindow.xaml](../MarkdownReader/MainWindow.xaml) | Title bar, navigation, Open File, WebView2 host, and drop overlay. |
| [MainWindow.xaml.cs](../MarkdownReader/MainWindow.xaml.cs) | Initializes WebView2, opens documents, and handles navigation. Sends Markdown and per-document image replies only to the viewer page. |
| [DocumentImages.cs](../MarkdownReader/DocumentImages.cs) | Resolves supported relative figures under the document folder and returns them as data URLs. |
| [FileAssociation.cs](../MarkdownReader/FileAssociation.cs) | Registers the shared `MarkdownReader.md` ProgID in per-user OpenWithProgids and Default Apps capabilities for the consented extensions. Persists scope, registration version, extension count, and executable path for upgrades and moves. |

Three ways to open a document: use Explorer’s Open with or double-click a Markdown format assigned to the app, drag & drop onto
the window, or the **Open File** dialog. The reader accepts `.md`, `.markdown`, `.mdown`, `.mkd`, and `.txt`.

## Web layer (`MarkdownReader/Web/`)

### Entry point
[viewer.html](../MarkdownReader/Web/viewer.html) provides preview mode and direction controls, PDF export, and a scrollable reading pane. Its `__renderMarkdown` entry point stores the source, selects a mode for a newly opened document, and calls `renderOutput()`. See the [document format guide](USER_GUIDE.md).

### JavaScript modules

| Module | Role |
|---|---|
| `js/config.js` | Configures `marked` (GFM, `breaks: true`) plus a heading renderer that restores GitHub-style `id` slugs, and Mermaid. `applyMermaidThemeFromCSS()` reads CSS custom properties so diagrams follow the page palette. |
| `js/markdown-renderer.js` | `renderOutput()`: parse Markdown, sanitize via `sanitizeMarkup()` (DOMPurify, fails closed), wrap tables in `.table-wrap` for horizontal scroll, convert `language-mermaid` code blocks into zoom/pan wrappers, run Mermaid, attach copy buttons, fade in. |
| `js/compatibility-preview.js` | Detects flattened exports and restores recognizable headings and structured blocks. |
| `js/structured-blocks.js` | Parses and renders priority bars and milestone roadmaps. |
| `js/document-images.js` | Requests document-relative figures from the host and displays alt text when a figure is unavailable. |
| `js/rtl-detection.js` | Character-class regexes per script; `detectTextDirection()` flips to RTL only when RTL chars outnumber LTR chars **and** exceed 10, avoiding flips on short tokens. `getDetectedLanguage()` names the script family. |
| `js/ui-controls.js` | Direction state (`currentDirection`, `autoDetectEnabled`), `setDirection()`, and clipboard copy buttons with an `execCommand` fallback. |
| `js/mermaid-controls.js` | SVG sizing, button and pointer-centered Ctrl+scroll zoom (0.35×–3×), scroll-based panning, reset, press-and-hold controls, and drag scrolling. |
| `js/pdf-export.js` | Takes a preview snapshot and composes a paginated A4 PDF with jsPDF. |

### Styles
`styles/variables.css` defines the "Luxury Light" palette — warm ivory background
(`#F7F2EA`) with a bronze accent (`#9C7A53`) — as CSS custom properties consumed by
`base.css`, `components.css` and `rtl.css`.

### Bundled libraries
`marked.min.js`, `mermaid.min.js`, `purify.min.js` (DOMPurify 3.1.6), Font Awesome
(CSS + webfonts), and the **Vazir** Persian font family are all vendored under
`Web/libs/` and `Web/fonts/`. jsPDF 2.5.1 and html2canvas 1.4.1 sit alongside them,
loaded from disk on first export rather than at startup. Bundled rendering and export require no network; user-followed external links may use the network.

### Security posture
Markdown files are untrusted input. Parser output is sanitized with DOMPurify before
it enters the live document. The `viewer.html` page declares a Content-Security-Policy
(`default-src 'none'`, script limited to `'self'`, `'unsafe-inline'` for the inline
toolbar handlers, and no external hosts at all).

## Mermaid keyboard implementation

## Activation and boundaries

- Treat the whole Mermaid wrapper, including its viewport and controls, as the
  hover area, consistent with the existing Ctrl+scroll behavior.
- Affect only the diagram currently under the pointer. Moving to another diagram
  immediately changes the shortcut target; leaving all diagrams disables these
  shortcuts.
- Handle Ctrl+0 with Control pressed and no Alt, Shift, or Windows/Meta modifier.
  Handle arrow keys without modifiers, preserving modified keyboard shortcuts.
- Ignore shortcuts when the keyboard event originates in an input, textarea,
  select, or editable content.
- Consume Ctrl+0 over a diagram so WebView2 does not reset page zoom as well.
  Outside diagrams, preserve the normal page shortcut.
- Consume an arrow key only when the hovered diagram can move in that direction.
  At a boundary, or when the diagram fits without scrolling, preserve normal page
  keyboard behavior. Clamp movement to the available scroll range.
- Holding an arrow key uses normal keyboard repeat. Stop targeting a diagram when
  the pointer leaves it or the window loses focus; require a fresh pointer hover
  after focus returns.

## Implementation approach

`MarkdownReader/Web/js/mermaid-controls.js` tracks the hovered wrapper and routes
Ctrl+0 to the existing reset behavior and unmodified arrows to the pan behavior.
Hover listeners use the existing interaction
`AbortController` lifecycle so opening or rendering a document removes old hover
listeners and clears the target. Window blur also clears the target.

The shared pan function clamps each 50-pixel step to the viewport's scroll range
and reports whether it moved. Arrow keys cancel the page's default behavior only
after actual diagram movement. Holding a key uses native keyboard repeat.

The existing zoom buttons, pan buttons, dragging, and Ctrl+scroll remain available.
The Reset View tooltip describes Ctrl+0, and `docs/USER_GUIDE.md` describes
both keyboard shortcuts.

## PDF implementation details

## Flow

```
User clicks PDF button (enabled once a document is open)
        ↓
downloadAsPDF()
        ↓
Guard: is there rendered content?     → alert and stop if empty
        ↓
loadPDFLibraries()                    → jsPDF + html2canvas from libs/ (local)
        ↓
loadPersianFont()                     → fonts/Vazir.ttf → base64 → jsPDF VFS
        ↓
performPDFExport()                    → element-by-element walk of #output
        ↓
doc.save('markdown-export-YYYY-MM-DD.pdf')
        ↓
Button state restored
```

## Font handling

Persian/Arabic text needs an embedded font — jsPDF's built-in Helvetica cannot render
it. `loadPersianFont()`:

1. Fetches the bundled regular and bold Vazir font files over XHR as `ArrayBuffer` values.
2. Converts it to base64 (`arrayBufferToBase64`).
3. Registers regular and bold faces through a jsPDF `addFonts` event handler: `addFileToVFS` +
   `addFont` for the regular and bold faces.

The result is cached in the `persianFontLoaded` flag, so the cost is paid once per
session. If the font can't be loaded the function warns and returns without throwing —
the export continues with **Helvetica** as fallback, which is fine for Latin-only
documents.

## Document setup

```javascript
new jsPDF({
    orientation: 'portrait',
    unit: 'mm',
    format: 'a4',
    compress: true
});
```

| Setting | Value |
|---|---|
| Margin | 15 mm |
| Line height | 7 mm |
| Heading sizes | h1 20, h2 16, h3 14, h4 12, h5 11 |
| Body / code size | 10 / 9 |

A `checkPageBreak(requiredHeight)` helper adds a page and resets `yPosition` whenever
the next block would overflow the bottom margin.

## Element handling

`performPDFExport()` waits for the preview's local images and Mermaid diagrams, then
clones the rendered content at printable width. The snapshot keeps document order
while the user scrolls or switches views. Export removes copy buttons and Mermaid
controls and fits the full diagram to the printable area independently of preview zoom and scroll.

| Element | Treatment |
|---|---|
| `h1`–`h6` | Bold text at the per-level size, with inline markup preserved |
| `p` | Wrapped body text with rich formatting and links. Images are placed between the text that precedes and follows them. |
| `ul` / `ol` | Recursive: one line per `<li>`, prefixed `•`, `1.` or `[ ]`/`[x]` for task items, each level indented a further 6 mm |
| `blockquote` | Vertical rule at the left margin, rich text indented 5 mm |
| `table` | Selectable cells in LTR and browser-rendered cells in RTL. Column headers repeat on continuation pages. |
| Priority bars | Selectable labels and drawn bar segments in LTR. Browser-rendered rows in RTL. |
| Roadmap | Milestone ID, title, and description stay together when the row fits on a page. An oversized row continues on the next page. |
| `hr` | 0.5 mm horizontal rule |
| `pre` | html2canvas raster at 2× scale, paginated when needed. Falls back to plain text on capture failure. |
| Mermaid / `svg` | html2canvas raster at 2× scale; moved to a fresh page rather than shrunk, and scaled down only if taller than a whole page |
| RTL prose | Browser-rendered text preserves bidirectional shaping. Blocks taller than one page are sliced across pages. |
| `img` | Browser-decodes and embeds the figure as PNG. It keeps its aspect ratio and moves to a fresh page when needed. Unsupported images show their alt text. |
| Other elements | Exported as wrapped text with inline styles and figures where present. |

Very tall figures scale to the printable page height. Ordinary figures keep their
intrinsic size up to the printable width and height.

## Known limitations

- **No italic face for Persian.** Vazir ships regular and bold only, so italic runs
  fall back to Helvetica italic — fine for ASCII, but Persian italics render upright.
- **RTL exports are images.** Correct Persian/Arabic output needs bidi reordering and
  contextual shaping, which jsPDF cannot do — so RTL documents take the rasterized
  path (see below). The text is therefore not selectable or searchable, and the files
  are noticeably larger (measured: 262 KB vs 15 KB for a comparable LTR document).

## Design limits

- **Editing is not part of the desktop app** — it is a read-only viewer; the hidden
  `#inputArea` textarea exists only as the plumbing `renderOutput()` reads from.
- **RTL PDF export is rasterized.** jsPDF has no bidi reordering or Arabic shaping, so
  RTL documents are exported as images: correct on the page, but not selectable text.
- **Persian italics render upright**, because Vazir ships regular and bold only. ASCII
  italics fall back to Helvetica.
- **The CSP still allows `'unsafe-inline'` for scripts**, because the toolbar and the
  generated Mermaid controls use inline handlers.

- Compatibility depends on evidence in the source. A flattened export may omit diagram connections, matrix positions, or table column delimiters. Preserve those in the source using the [document format guide](USER_GUIDE.md).
- RTL PDF text is rasterized. It preserves the visual reading order and shaping, with text selection and search limited to content emitted as PDF text.

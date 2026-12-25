# Markdown Reader — Project Overview

A Windows desktop application that renders Markdown files in a styled, offline-first
viewer with first-class RTL (Persian/Arabic/Hebrew) support, Mermaid diagrams, and
PDF export.

- **Solution**: `MarkdownReader.slnx` → `MarkdownReader/MarkdownReader.csproj`
- **Stack**: .NET 10 (`net10.0-windows`), WPF, WebView2
- **Version**: 3.0.3.0
- **Current branch**: `desktop` (other branches: `main`, `API`, `local`)

## Proposed features

- **Translation agent.** Translate the open document into a language the reader chooses, using the reader’s own API key.
- **Briefing agent.** Use the reader’s own API key to generate a short summary of the document’s main points.
- **Text to speech.** Read the open document aloud.

## Architecture

The app is a thin WPF shell hosting a WebView2 control. All rendering, styling and
export logic lives in a bundled static web app; the C# side only handles the window
chrome, file I/O, and OS integration.

```
WPF shell (C#)                         WebView2 content (HTML/CSS/JS)
────────────────                       ─────────────────────────────
App.xaml.cs        ── startup ──────►  https://app.local/viewer.html
MainWindow.xaml.cs ── OpenFile() ───►  window.__renderMarkdown(markdown, sameDocument, documentId)
                                        └─► renderOutput() → marked → DOM
                                                           → mermaid.run()
                                                           → PDF export
```

The `Web/` folder is copied to the output directory (`PreserveNewest`) and mapped to
the virtual host **`app.local`** via
`SetVirtualHostNameToFolderMapping`, so the page loads over `https://` without a
server. Default context menus and DevTools are disabled. WebView2 user data lives in
`%APPDATA%\MarkdownReader`.

## C# components

| File | Responsibility |
|---|---|
| [App.xaml.cs](../MarkdownReader/App.xaml.cs) | Starts the app, manages file association consent, and passes the startup document to the window. |
| [MainWindow.xaml](../MarkdownReader/MainWindow.xaml) | Title bar, navigation, Open File, WebView2 host, and drop overlay. |
| [MainWindow.xaml.cs](../MarkdownReader/MainWindow.xaml.cs) | Initializes WebView2, opens documents, and handles navigation. Sends Markdown and per-document image replies only to the viewer page. |
| [DocumentImages.cs](../MarkdownReader/DocumentImages.cs) | Resolves supported relative figures under the document folder and returns them as data URLs. |
| [FileAssociation.cs](../MarkdownReader/FileAssociation.cs) | Registers the `MarkdownReader.md` ProgID and notifies Windows of association changes. |

Three ways to open a document: double-click a `.md` file in Explorer, drag & drop onto
the window, or the **Open File** dialog. The reader accepts `.md`, `.markdown`, `.mdown`, `.mkd`, and `.txt`.

## Web layer (`MarkdownReader/Web/`)

### Entry point
[viewer.html](../MarkdownReader/Web/viewer.html) provides preview mode and direction controls, PDF export, and a scrollable reading pane. Its `__renderMarkdown` entry point stores the source, selects a mode for a newly opened document, and calls `renderOutput()`. See the [document format guide](document-format.md).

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
loaded from disk on first export rather than at startup. Nothing in the app reaches the
network.

### Security posture
Markdown files are untrusted input. Parser output is sanitized with DOMPurify before
it enters the live document. The `viewer.html` page declares a Content-Security-Policy
(`default-src 'none'`, script limited to `'self'`, `'unsafe-inline'` for the inline
toolbar handlers, and no external hosts at all).

## PDF export

The exporter waits for figures and diagrams, then paginates a snapshot of the preview at A4 width. LTR prose and table text remain selectable. RTL text uses browser rasterization to preserve shaping. Figures keep their aspect ratio, milestone rows stay together when they fit, and table headers repeat on continuation pages. See the [PDF export guide](PDF_FEATURE_GUIDE.md).

## Repository layout

```
/
├── MarkdownReader.slnx           # solution
├── MarkdownReader/
│   ├── App.xaml(.cs)             # WPF application
│   ├── MainWindow.xaml(.cs)      # shell window + WebView2 host
│   ├── DocumentImages.cs        # source-relative image loading
│   ├── FileAssociation.cs        # .md ProgID registration
│   ├── Assets/                   # app icon
│   └── Web/                      # copied to output, served from app.local
│       ├── viewer.html
│       ├── js/  styles/  fonts/  libs/
├── README.md                     # project readme
├── CHANGELOG.md                  # release history
├── markdown_test.md              # sample document for manual testing
└── docs/
    ├── project-overview.md       # this file
    ├── document-format.md        # source documents and figures
    ├── system-design.md          # architecture and document lifecycle
    ├── PDF_FEATURE_GUIDE.md      # PDF export internals
    └── issue-bug.md              # known issues and bugs
```

## Build & run

```bash
dotnet build MarkdownReader/MarkdownReader.csproj
```

Requires the .NET 10 SDK (Windows) and the WebView2 runtime; the only NuGet dependency
is `Microsoft.Web.WebView2` (1.0.4129.50).

## Known gaps

Every issue tracked in [issue-bug.md](docs/issue-bug.md) is fixed. What remains are
design limits rather than defects:

- **Editing is not part of the desktop app** — it is a read-only viewer; the hidden
  `#inputArea` textarea exists only as the plumbing `renderOutput()` reads from.
- **RTL PDF export is rasterized.** jsPDF has no bidi reordering or Arabic shaping, so
  RTL documents are exported as images: correct on the page, but not selectable text.
- **Persian italics render upright**, because Vazir ships regular and bold only. ASCII
  italics fall back to Helvetica.
- **The CSP still allows `'unsafe-inline'` for scripts**, because the toolbar and the
  generated Mermaid controls use inline handlers.

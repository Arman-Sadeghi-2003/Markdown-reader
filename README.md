# Markdown Reader

A Windows desktop app that opens `.md` files in a styled, offline viewer — with
first-class RTL support (Persian, Arabic, Hebrew), Mermaid diagrams, and PDF export.

**Try it on Windows:** Open the [latest release](https://github.com/Arman-Sadeghi-2003/Markdown-reader/releases/latest) and download `Markdown_reader.exe` from **Assets**. To try it with an example, open [markdown_test.md](markdown_test.md).

- **Stack:** .NET 10 (`net10.0-windows`), WPF, WebView2
- **Version:** 3.0.3.0
- **Solution:** `MarkdownReader.slnx`

## How it works

The app is a thin WPF shell hosting a WebView2 control. C# owns the window, file I/O,
and Windows integration; all rendering and styling lives in a bundled static web app
under `MarkdownReader/Web/`.

```
WPF shell (C#)                         WebView2 content (HTML/CSS/JS)
────────────────                       ─────────────────────────────
App.xaml.cs        ── startup ──────►  https://app.local/viewer.html
MainWindow.xaml.cs ── OpenFile() ───►  window.__renderMarkdown(json)
                                        └─► renderOutput() → marked → DOM
                                                           → mermaid.run()
                                                           → PDF export
```

`Web/` is copied to the output directory and mapped to the virtual host **`app.local`**
via `SetVirtualHostNameToFolderMapping`, so the page loads over `https://` with no
local server. Markdown text is JSON-encoded in C# and pushed into the page with
`ExecuteScriptAsync`.

## Opening a file

Open `.md`, `.markdown`, `.mdown`, `.mkd`, or `.txt` documents in three ways.

1. **Double-click a `.md` file in Explorer** — the app registers a `MarkdownReader.md`
   ProgID under `HKCU\SOFTWARE\Classes` on first launch.
2. **Drag & drop** onto the window (a drop overlay appears while dragging).
3. **Open File** button in the title bar.

This is a read-only viewer — there is no editing pane.

## Features

- **GitHub Flavored Markdown** via bundled `marked` (`gfm: true`, `breaks: true`)
- **RTL support** — LTR / RTL / **Auto** toggle. Auto-detection counts characters per
  script and only flips to RTL when RTL characters outnumber LTR *and* exceed 10, so
  short foreign tokens don't flip the whole document.
- **Mermaid diagrams** — rendered inline with readable sizing in narrow previews. While hovering, zoom with Ctrl+scroll, pan with arrow keys, or reset with Ctrl+0. Zoom (0.35×–3×), pan, and reset buttons are also available. See the [diagram viewing guide](docs/document-format.md#viewing-mermaid-diagrams).
- **Code blocks** with a copy button (Clipboard API, `execCommand` fallback)
- **Wide tables** scroll horizontally inside their own container
- **Preview modes** include Markdown, Compatibility, and Plain text. The reader selects Compatibility automatically for recognizable flattened exports.
- **Local figures** load offline from the Markdown document's folder. See the [document format guide](docs/document-format.md).
- **PDF export** — see [docs/PDF_FEATURE_GUIDE.md](docs/PDF_FEATURE_GUIDE.md)
- **Fully offline** — `marked`, `mermaid`, DOMPurify, jsPDF, html2canvas, Font Awesome
  and the Vazir Persian font family are all vendored under `Web/`. The app never makes
  a network request; the PDF libraries are loaded from disk on first export so startup
  does not pay for them.
- **Sanitized rendering** — Markdown files are treated as untrusted input: parser
  output passes through DOMPurify before it reaches the DOM, and the page carries a
  Content-Security-Policy. See [docs/issue-bug.md](docs/issue-bug.md) #2.
- **Link navigation** — following a link inside a document keeps you in the app.
  **←**, **→** and **📄 Document** in the title bar go back, forward, and home to the
  Markdown file.

## Project structure

```
/
├── MarkdownReader.slnx           # solution
├── MarkdownReader/
│   ├── App.xaml(.cs)             # startup, .md association, args[0] handling
│   ├── MainWindow.xaml(.cs)      # title bar, WebView2 host, drag & drop, dialog
│   ├── FileAssociation.cs        # ProgID registration + SHChangeNotify
│   ├── Assets/                   # application icon
│   └── Web/                      # copied to output, served from app.local
│       ├── viewer.html           # entry point: toolbar + output pane
│       ├── js/
│       │   ├── config.js             # marked + mermaid configuration
│       │   ├── markdown-renderer.js  # renderOutput(): parse, wrap, run mermaid
│       │   ├── rtl-detection.js      # script detection + direction heuristic
│       │   ├── ui-controls.js        # direction state, copy buttons, themes
│       │   ├── mermaid-controls.js   # zoom / pan / drag per diagram
│       │   └── pdf-export.js         # jsPDF-based export
│       ├── styles/               # variables, base, components, rtl
│       ├── fonts/                # Vazir family (Persian PDF output)
│       └── libs/                 # marked, mermaid, DOMPurify, Font Awesome
├── docs/
│   ├── project-overview.md       # architecture overview
│   ├── PDF_FEATURE_GUIDE.md      # PDF export internals
│   └── issue-bug.md              # known issues and bugs
├── markdown_test.md              # sample document for manual testing
└── README.md
```

## Build & run

```bash
dotnet build MarkdownReader/MarkdownReader.csproj
```

Requirements: .NET 10 SDK (Windows), the WebView2 runtime, and the sole NuGet
dependency `Microsoft.Web.WebView2` (1.0.4129.50).

WebView2 user data is stored in `%APPDATA%\MarkdownReader`. DevTools and the default
context menu are disabled in the hosted page.

## Theming

`styles/variables.css` defines the "Luxury Light" palette — warm ivory background
(`#F7F2EA`) with a bronze accent (`#9C7A53`) — as CSS custom properties consumed by
the other stylesheets and by the WPF title bar. Change the values there to restyle
the viewer.

The app ships this one palette. A five-theme switcher carried over from the
browser-only build was removed as dead code — see
[docs/issue-bug.md](docs/issue-bug.md) #25.

## Extending

- New styling → the matching file in `styles/`
- New rendering behavior → `js/markdown-renderer.js`
- New RTL script → add a pattern to `RTL_LANGUAGES` in `js/rtl-detection.js`
- New OS integration → the C# side (`MainWindow.xaml.cs`, `FileAssociation.cs`)

Keep the shell/web split intact: C# should stay responsible only for the window, file
access, and OS integration.

## License

See [LICENSE](LICENSE).

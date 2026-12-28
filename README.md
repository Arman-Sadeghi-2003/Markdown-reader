# Markdown Reader

A Windows desktop app that opens `.md` files in a styled, offline viewer — with
first-class RTL support (Persian, Arabic, Hebrew), Mermaid diagrams, and PDF export.

**Try it on Windows:** Open the [latest release](https://github.com/Arman-Sadeghi-2003/Markdown-reader/releases/latest) and download `Markdown_reader.exe` from **Assets**. To try it with an example, open [markdown_test.md](markdown_test.md).

- **Stack:** .NET 10 (`net10.0-windows`), WPF, WebView2
- **Version:** 3.0.3.1
- **Solution:** `MarkdownReader.slnx`

## Features

- **Experimental translation settings (Unreleased, legacy workflow)** — try a limited offline English/Persian sample mock, optionally reuse encrypted translations, switch previews, export PDF and save derived Markdown. Not a general online translator. API-first v2 is planned, not implemented. [User guide](docs/USER_GUIDE.md#translation-settings)

- **Windows file associations** — choose Markdown Reader in Explorer for `.md`, `.markdown`, `.mdown`, and `.mkd`. See [Opening a file](docs/USER_GUIDE.md#opening-a-file).

- **GitHub Flavored Markdown** via bundled `marked` (`gfm: true`, `breaks: true`)
- **RTL support** — LTR / RTL / **Auto** toggle. Auto-detection counts characters per
  script and only flips to RTL when RTL characters outnumber LTR *and* exceed 10, so
  short foreign tokens don't flip the whole document.
- **Mermaid diagrams** — rendered inline with readable sizing in narrow previews. While hovering, zoom with Ctrl+scroll, pan with arrow keys, or reset with Ctrl+0. Zoom (0.35×–3×), pan, and reset buttons are also available. See the [diagram viewing guide](docs/USER_GUIDE.md#viewing-mermaid-diagrams).
- **Code blocks** with a copy button (Clipboard API, `execCommand` fallback)
- **Wide tables** scroll horizontally inside their own container
- **Preview modes** include Markdown, Compatibility, and Plain text. The reader selects Compatibility automatically for recognizable flattened exports.
- **Local figures** load offline from the Markdown document's folder. See the [document format guide](docs/USER_GUIDE.md).
- **PDF export** — see [docs/USER_GUIDE.md#pdf-export](docs/USER_GUIDE.md#pdf-export)
- **Fully offline** — `marked`, `mermaid`, DOMPurify, jsPDF, html2canvas, Font Awesome
  and the Vazir Persian font family are all vendored under `Web/`. Bundled rendering and export need no network; external links may use it; the PDF libraries are loaded from disk on first export so startup
  does not pay for them.
- **Sanitized rendering** — Markdown files are treated as untrusted input: parser
  output passes through DOMPurify before it reaches the DOM, and the page carries a
  Content-Security-Policy. See [docs/archive/LEGACY_ISSUES.md](docs/archive/LEGACY_ISSUES.md) #2.
- **Link navigation** — following a link inside a document keeps you in the app.
  **←**, **→** and **📄 Document** in the title bar go back, forward, and home to the
  Markdown file.

## Documentation

- [Architecture](docs/ARCHITECTURE.md)
- [User guide](docs/USER_GUIDE.md)
- [Development](docs/DEVELOPMENT.md)
- [Issue and feature register](docs/ISSUE_FEATURE_REGISTER.md)
- [API translation v2 design (proposed)](docs/design/TRANSLATION_SYSTEM_DESIGN.md)
- [API translation v2 roadmap](docs/planning/translation-feature-implementation.md)
- [Historical translation design](docs/archive/TRANSLATION_SYSTEM_DESIGN_v1.md) and [implementation evidence](docs/archive/translation-feature-implementation-v1.md)
- [Historical issues](docs/archive/LEGACY_ISSUES.md)

## Proposed features

API-based document translation v2 is a fresh proposal using MyMemory as the first online candidate, with English ↔ Persian qualification and later additional languages. Existing experimental translation components are reuse candidates, not v2 completion evidence. Ordinary viewing remains offline; no local AI model or mandatory key is planned. Briefing and text to speech remain proposals.

## License

See [LICENSE](LICENSE).

# Markdown Reader — User Guide

Application baseline: 3.0.3.1. Status: current implementation unless explicitly marked proposed.

## Opening a file

Open `.md`, `.markdown`, `.mdown`, `.mkd`, or `.txt` documents in three ways.

1. **Explorer** — accept the first-launch prompt to add Markdown Reader to **Open with** for the four Markdown extensions. To open one of them by double-click, choose Markdown Reader for that extension in **Settings → Apps → Default apps**. The app offers to open Settings after registration.
   Opening several documents at first launch shows one consent prompt across the reader windows. Earlier declines are remembered. If you previously accepted for `.md`, you can add the other three formats or keep only `.md`. Open `.txt` using either method below.
2. **Drag & drop** onto the window (a drop overlay appears while dragging).
3. **Open File** button in the title bar.

This is a read-only viewer — there is no editing pane.

## Translation settings

MyMemory, Ollama Cloud, and Ollama Local preserve fenced diagrams, code and structured data in their original language. PDF uses the selected preview. Switch to Translated to save a separate Markdown copy. Exporting either format is local.

For online translation, select **MyMemory (online API)** and choose English → Persian or Persian → English. Leave the optional email blank for anonymous use. **Translate** shows the document, destination, estimated uncached text, request count and any email to be sent. Declining sends no text. A full cache hit opens locally. MyMemory requires no cloud credentials.

The local quota estimate counts UTF-16 units over a rolling 24-hour window. Each submitted attempt counts locally, and MyMemory can report exhaustion sooner. Use **Cancel translation** to stop or **Translate** to retry. The preview identifies the provider and changed segment count. Live qualification remains pending.

To use **Ollama Cloud (online API)**, create an Ollama API key, enter it in **Translation settings** and select **Save key**. Windows encrypts the key for your account. Use **Remove key** to delete it. Enter a hosted model ID and a **Token budget per translation**, then choose English → Persian or Persian → English. The model and budget are remembered when you select **Translate** with a saved key. [Ollama API keys](https://ollama.com/settings/keys) · [Cloud model library](https://ollama.com/search?c=cloud)

Ollama Cloud consent lists the document, direction, model, request count and estimated tokens for uncached segments. Nearby eligible prose may be included for context. Declining sends no text. A full cache hit opens locally. The default budget is 100,000 estimated prompt and completion tokens per job. It is a local preflight allowance. Ollama applies its own account limits and charges. If a segment exceeds the prompt allowance, try a copy with shorter paragraphs. Live provider and bilingual quality qualification remain pending. [Ollama Cloud](https://docs.ollama.com/cloud)

For **Ollama Local**, start Ollama and install a model on the server. Select **Find local models** or enter the installed model ID. The API base URL defaults to `http://localhost:11434/v1` and accepts HTTP or HTTPS on loopback or private IP addresses. A custom path must end in `/v1`. The request timeout defaults to 120 seconds and accepts 1–600 seconds. Translation settings remember the endpoint, model and timeout when you select **Translate**. Standard Ollama Local works without an API key or account quota. [Ollama local setup](https://docs.ollama.com/quickstart)

Before sending document text, Markdown Reader shows the endpoint and model for consent and checks the installed model list. It rejects redirects and cloud models. A full cache hit opens without contacting the server. Use a server you control and set `OLLAMA_NO_CLOUD=1` on that server if you require server-wide local-only operation. [Ollama local-only settings](https://docs.ollama.com/faq#how-do-i-disable-ollamas-cloud-features)

The provider selector defaults to **Offline demo (sample phrases only)**. To use **Google Cloud Translation**, enable the Cloud Translation API in a billing-enabled project and sign in on Windows with `gcloud auth application-default login`. Your account needs translation and service usage access to the project. Enter its ID or number in Translation settings, choose English → Persian or Persian → English, then select **Translate**. The confirmation identifies the document, direction, estimated text volume and billing project. Choosing **No** cancels before authentication or upload. Google jobs bypass the translation caches and can incur charges on each run. [Google user credential setup](https://cloud.google.com/docs/authentication/application-default-credentials)

In Markdown mode, the preview can translate labels in fenced JSON priority bars, titles and descriptions in fenced JSON roadmaps, and quoted rectangular node labels such as `A["Hello"] --> B["World"]` in simple Mermaid flowcharts. Ratings and milestone IDs keep their original values. Diagrams with other syntax, including styles and click actions, retain their original text. If two translated priority labels would become identical, the translation fails validation.

Open **Translation settings** in the title bar. With a document open, the dialog estimates eligible segments, Unicode characters and preserved source ranges from the host snapshot. The estimate runs locally. Use **Save key** to store or replace an Azure Translator key for your Windows account, or **Remove key** to delete it. Press Escape to close. For an offline trial, open a document containing **Hello world** or **Guide**, select English → Persian, then choose **Translate** and confirm for that document. The reverse direction also works. The demo matches whole sample phrases. If none match, the viewer keeps the original text and reading direction and shows a sample to try. Cancel during processing or retry in the dialog. Compatibility mode requires switching to Markdown or Plain text first.

Use the **Document** selector to switch between Original and Translated. **PDF** exports the active preview; translated filenames include the target language. **Save Markdown as…** saves the translated text separately. When saving elsewhere, confirm copying referenced images or save beside the source. Conflicting image files are preserved. The offline preview operates without a key. **Reuse cached translations** is enabled by default and uses window memory. Select **Reuse encrypted translations across sessions** to keep validated results for your Windows account. Entries expire after 30 days and are pruned on cache access. Turning off cross-session reuse leaves saved entries on disk. **Clear cached translations** deletes the saved database and clears the current window’s cache. Unchecking **Reuse cached translations** bypasses reads and writes.

## Document format

Use UTF-8 Markdown with standard headings and pipe-delimited tables. Put Mermaid source in a fenced `mermaid` block. For other diagrams and figures, keep the original file beside the document or in a subfolder.

~~~markdown
# Example report

| Item | Status |
| --- | --- |
| Draft | Ready |

```mermaid
graph LR
    A[Draft] --> B[Review]
```

![Review workflow summary](figures/review%20workflow.svg)
~~~

Copy the Markdown file and its figures together. Use forward slashes and encode spaces as `%20`. PNG, JPEG, GIF, WebP, SVG, AVIF, and BMP files up to 16 MiB load offline. Missing or unsupported figures show their alt text. Supported file paths stay inside the document folder and its subfolders.

## Viewing Mermaid diagrams

The preview uses the diagram's SVG proportions to choose its starting size. Wide diagrams use the available width. When the window is too narrow, scroll or drag within the diagram to reach the rest.

- Hold **Ctrl** and scroll up or down over a diagram to zoom around the pointer. Ctrl+scroll outside a diagram controls page zoom.
- Use **Reset View** to restore the diagram's starting scale and scroll position.
- Press **Ctrl+0** while the pointer is over a diagram or its controls to reset its zoom to **1×** and its scroll position to the top-left. No click is required. Outside diagrams, Ctrl+0 keeps its normal page zoom behavior.
- Press the **arrow keys** without modifiers while hovering over a diagram or its controls to pan by up to **50 pixels** per press. Hold a key to repeat. No click is required. At a diagram boundary or outside diagrams, normal page keyboard behavior applies. Shortcuts leave editable controls unaffected.
- PDF export fits the whole diagram to the printable page independently of the preview's zoom and scroll. A very wide diagram can have smaller labels on an A4 page.

The [sample document](../markdown_test.md) includes wide and compact diagrams for comparing the behavior.

## Priority bars and roadmaps

Both Markdown and Compatibility views render these fenced blocks under any heading. Each fence contains a JSON array with one object per row. Priority labels and milestone IDs must be unique within their block. Invalid blocks remain readable as code.

```priority-bars
[
  { "label": "Planning", "rating": "High", "level": 3 },
  { "label": "Review", "rating": "Very high", "level": 4 }
]
```

The `level` field fills one to five segments. Compatibility maps flattened Low, Medium, High, Very high, and Critical ratings to levels 1 through 5.

```roadmap
[
  { "id": "M0", "title": "Plan", "description": "Agree on scope and owners." },
  { "id": "M1", "title": "Review", "description": "Collect feedback on the first draft." }
]
```

## Preview modes

**Markdown** renders the document as authored. **Compatibility** restores recognizable numbered headings, priority bars, and milestone rows and removes stray exported Mermaid CSS while preserving text that follows it. The reader selects Compatibility automatically when it detects clear signs of flattening. **Plain text** preserves line breaks, blank lines, and punctuation.

For diagrams, matrices, or table columns missing from a flattened export, re-export the source with the figure, Mermaid definition, or explicit table delimiters.


## Shortcut behavior

| Shortcut | Action |
| --- | --- |
| Ctrl+0 | Reset the hovered diagram to its default zoom (1×) and return its viewport to the top-left, matching the existing Reset View button. |
| Up arrow | Scroll the diagram viewport upward by up to 50 pixels when content is available above. |
| Down arrow | Scroll the diagram viewport downward by up to 50 pixels when content is available below. |
| Left arrow | Scroll the diagram viewport left by up to 50 pixels when content is available to the left. |
| Right arrow | Scroll the diagram viewport right by up to 50 pixels when content is available to the right. |

Arrow directions describe movement through the diagram, consistent with the
existing pan buttons: Right reveals content farther to the right, and Down
reveals content farther below. Panning does not change zoom.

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

## PDF export

Click PDF to export the current preview to `markdown-export-YYYY-MM-DD.pdf`. LTR prose and tables are selectable; RTL text is rasterized to preserve shaping and is not generally selectable. Code and diagrams are rasterized. Export fits diagrams independently of preview zoom. Persian italics may render upright.

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| "No content to export" | No document is open — open a `.md` file first |
| Export fails to start | `libs/jspdf.umd.min.js` or `libs/html2canvas.min.js` is missing from the output directory |
| Persian text renders as boxes or Latin fallback | `fonts/Vazir.ttf` was not found in the output directory — confirm `Web/**` is being copied (`PreserveNewest`) |
| Diagrams missing or blank | html2canvas failed on that node; the console logs the error and a `[Diagram]` placeholder is inserted |

## Privacy

All processing happens locally in the WebView2 process. Document content is never
uploaded, and the export path makes no network requests at all — every library is
loaded from `Web/libs/`.

## Getting started

See the [latest release](https://github.com/Arman-Sadeghi-2003/Markdown-reader/releases/latest) and [sample document](../markdown_test.md). Use LTR, RTL or Auto to select direction; use Back, Forward and Document to navigate links and return to the local file. External links may require network access. Code blocks have copy buttons; wide tables scroll horizontally.

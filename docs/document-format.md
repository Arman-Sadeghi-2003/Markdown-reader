# Document format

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

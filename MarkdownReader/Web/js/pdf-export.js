/**
 * PDF Export Module - Persian Support Only
 * Simplified version for Persian/English content with offline fonts
 */

// ============================================================================
// FONT CONFIGURATION
// ============================================================================

const PERSIAN_FONT = {
    name: 'Vazir',
    // Both weights are registered so bold inline markup stays bold in Persian
    faces: [
        { path: 'fonts/Vazir.ttf', file: 'Vazir.ttf', style: 'normal' },
        { path: 'fonts/Vazir-Bold.ttf', file: 'Vazir-Bold.ttf', style: 'bold' }
    ],
    fallback: 'Helvetica'
};

let persianFontLoaded = false;
let pdfExportRunning = false;

// ============================================================================
// MAIN PDF EXPORT FUNCTION
// ============================================================================

async function downloadAsPDF() {
    if (pdfExportRunning) return;
    const outputEl = document.getElementById('output');

    if (!outputEl || !outputEl.innerHTML.trim()) {
        alert('No content to export. Please render markdown first.');
        return;
    }

    const btn = document.querySelector('.pdf-download-btn');

    // Captured before the button is touched, so every exit path — including a
    // failure — puts the toolbar back exactly as it was
    const originalText = btn ? btn.innerHTML : '';
    pdfExportRunning = true;

    try {
        if (btn) {
            btn.innerHTML = '⏳ Generating PDF...';
            btn.disabled = true;
        }

        // Load required libraries
        await loadPDFLibraries();

        // Try to load Persian font
        await loadPersianFont();

        // Perform export
        await performPDFExport(outputEl);

    } catch (error) {
        console.error('PDF Export Error:', error);
        alert('Failed to export PDF: ' + error.message);
    } finally {
        pdfExportRunning = false;
        if (btn) {
            btn.innerHTML = originalText;
            btn.disabled = !outputEl.firstChild || Boolean(outputEl.querySelector(':scope > .empty-state'));
        }
    }
}

// ============================================================================
// LIBRARY LOADING
// ============================================================================

// Vendored locally so export works with no network — loaded on first use rather
// than at startup, since together they are well over half a megabyte.
async function loadPDFLibraries() {
    // Load jsPDF
    if (!window.jspdf) {
        await loadScript('libs/jspdf.umd.min.js');
    }

    // Load html2canvas for diagrams and code blocks
    if (!window.html2canvas) {
        await loadScript('libs/html2canvas.min.js');
    }
}

function loadScript(src) {
    return new Promise((resolve, reject) => {
        if (document.querySelector(`script[src="${src}"]`)) {
            resolve();
            return;
        }

        const script = document.createElement('script');
        script.src = src;
        script.onload = resolve;
        script.onerror = () => reject(new Error(`Failed to load ${src}`));
        document.head.appendChild(script);
    });
}

// ============================================================================
// PERSIAN FONT LOADING
// ============================================================================

async function loadPersianFont() {
    // Skip if already loaded
    if (persianFontLoaded) {
        console.log('Persian font already loaded');
        return;
    }

    try {
        const loaded = [];

        for (const face of PERSIAN_FONT.faces) {
            try {
                const fontBase64 = await fetchFontAsBase64(face.path);
                registerPersianFont(fontBase64, face);
                loaded.push(face.style);
            } catch (faceError) {
                // A missing bold face is survivable — jsPDF falls back to regular
                console.warn(`Could not load ${face.path}:`, faceError.message);
            }
        }

        // Regular is the one we cannot do without
        persianFontLoaded = loaded.includes('normal');

        if (persianFontLoaded) {
            console.log(`✓ Persian font (Vazir) loaded: ${loaded.join(', ')}`);
        } else {
            console.warn('⚠ Vazir regular missing — falling back to', PERSIAN_FONT.fallback);
        }
    } catch (error) {
        console.warn('⚠ Could not load Persian fonts:', error.message);
        console.warn('Will use system font as fallback');
        // Don't throw - will use fallback
    }
}

async function fetchFontAsBase64(fontPath) {
    return new Promise((resolve, reject) => {
        const xhr = new XMLHttpRequest();
        xhr.open('GET', fontPath, true);
        xhr.responseType = 'arraybuffer';

        xhr.onload = function() {
            if (xhr.status === 200) {
                const fontBase64 = arrayBufferToBase64(xhr.response);
                resolve(fontBase64);
            } else {
                reject(new Error(`Font not found: HTTP ${xhr.status}`));
            }
        };

        xhr.onerror = () => {
            reject(new Error(`Network error loading font`));
        };

        xhr.send();
    });
}

function registerPersianFont(fontBase64, face) {
    const { jsPDF } = window.jspdf;

    const callAddFont = function() {
        this.addFileToVFS(face.file, fontBase64);
        this.addFont(face.file, PERSIAN_FONT.name, face.style);
    };

    jsPDF.API.events.push(['addFonts', callAddFont]);
}

function arrayBufferToBase64(buffer) {
    let binary = '';
    const bytes = new Uint8Array(buffer);
    const len = bytes.byteLength;

    for (let i = 0; i < len; i++) {
        binary += String.fromCharCode(bytes[i]);
    }

    return btoa(binary);
}

// ============================================================================
// PDF GENERATION
// ============================================================================

async function performPDFExport(outputEl) {
    const targetLanguage = outputEl.lang;
    let preview;
    try {
        const { jsPDF } = window.jspdf;

        // Use Vazir if loaded, otherwise Helvetica
        const fontToUse = persianFontLoaded ? PERSIAN_FONT.name : PERSIAN_FONT.fallback;
        console.log(`Using font: ${fontToUse}`);

        // Create PDF document
        const doc = new jsPDF({
            orientation: 'portrait',
            unit: 'mm',
            format: 'a4',
            compress: true
        });

        // Set font
        doc.setFont(fontToUse, 'normal');

        // Page dimensions
        const pageWidth = doc.internal.pageSize.getWidth();
        const pageHeight = doc.internal.pageSize.getHeight();
        const margin = 15;
        const maxWidth = pageWidth - (2 * margin);
        const usableHeight = pageHeight - 2 * margin;
        const pxPerMm = 96 / 25.4;
        const rasterScale = 2;
        let yPosition = margin;
        const lineHeight = 7;

        // Font sizes
        const fontSize = {
            h1: 20,
            h2: 16,
            h3: 14,
            h4: 12,
            h5: 11,
            body: 10,
            code: 9
        };

        // Take a stable snapshot after the current preview has resolved its
        // figures. Capture at the page width independently of the window size.
        let firstChild;
        do {
            firstChild = outputEl.firstChild;
            await Promise.all([waitForDocumentImages(), previewDiagramsReady, document.fonts.ready]);
        } while (firstChild !== outputEl.firstChild);

        preview = outputEl.cloneNode(true);
        preview.removeAttribute('id');
        preview.classList.add('pdf-preview');
        preview.setAttribute('aria-hidden', 'true');
        preview.inert = true;
        preview.style.width = `${maxWidth * pxPerMm}px`;
        preview.querySelectorAll('.copy-btn, .mermaid-controls').forEach(control => control.remove());
        document.body.appendChild(preview);

        // Reads a CSS custom property as an [r, g, b] triple
        function cssColor(name, fallback) {
            const raw = getComputedStyle(document.documentElement)
                .getPropertyValue(name).trim();

            const hex = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(raw);
            if (hex) {
                const digits = hex[1].length === 3
                    ? hex[1].split('').map(c => c + c).join('')
                    : hex[1];
                return [0, 2, 4].map(i => parseInt(digits.slice(i, i + 2), 16));
            }

            const rgb = /^rgba?\(([^)]+)\)$/i.exec(raw);
            if (rgb) {
                const parts = rgb[1].split(',').map(v => parseInt(v.trim(), 10));
                if (parts.length >= 3 && parts.every(Number.isFinite)) return parts.slice(0, 3);
            }

            return fallback;
        }

        // Helper: Check page break
        function checkPageBreak(requiredHeight) {
            if (yPosition + requiredHeight > pageHeight - margin) {
                doc.addPage();
                yPosition = margin;
                return true;
            }
            return false;
        }

        // Helper: Get clean text
        function getCleanText(element) {
            return element.textContent.replace(/\s+/g, ' ').trim();
        }

        // Helper: Add wrapped text
        function addWrappedText(text, size, fontStyle = 'normal', indent = 0) {
            if (!text || text.trim().length === 0) return;

            doc.setFontSize(size);
            doc.setFont(fontToUse, fontStyle);

            const lines = doc.splitTextToSize(text, maxWidth - indent);
            for (let i = 0; i < lines.length; i++) {
                checkPageBreak(lineHeight);
                doc.text(lines[i], margin + indent, yPosition);
                yPosition += lineHeight;
            }
        }

        // Colors taken from the stylesheet so exports match the app's palette
        const ACCENT = cssColor('--primary', [156, 122, 83]);
        const LINK_COLOR = ACCENT;
        const CODE_COLOR = cssColor('--inline-code-text', [115, 86, 59]);
        const CODE_BG = cssColor('--inline-code-bg', [233, 217, 200]);

        // Which styles the active font actually has. Vazir ships regular and bold;
        // asking jsPDF for a face it does not know throws, so anything missing
        // quietly degrades to normal.
        function fontStyleFor(run) {
            if (run.code) return { font: 'courier', style: run.bold ? 'bold' : 'normal' };

            const available = (doc.getFontList()[fontToUse] || []).map(s => s.toLowerCase());
            let wanted = 'normal';
            if (run.bold && run.italic) wanted = 'bolditalic';
            else if (run.bold) wanted = 'bold';
            else if (run.italic) wanted = 'italic';

            if (wanted !== 'normal' && !available.includes(wanted)) {
                // Vazir has no italic face. For text the built-in fonts can render
                // (ASCII), borrow Helvetica's italic rather than losing the emphasis.
                if (run.italic && /^[\x00-\x7F]*$/.test(run.text)) {
                    return { font: 'helvetica', style: run.bold ? 'bolditalic' : 'italic' };
                }
                // Otherwise prefer bold over italic when only one of the two exists
                wanted = run.bold && available.includes('bold') ? 'bold' : 'normal';
            }
            return { font: fontToUse, style: wanted };
        }

        // Flattens an element into styled runs, so bold / italic / code / links
        // survive into the PDF instead of being collapsed to plain textContent.
        function collectRuns(node, inherited = {}) {
            const runs = [];

            node.childNodes.forEach(child => {
                if (child.nodeType === Node.TEXT_NODE) {
                    const text = child.textContent.replace(/\s+/g, ' ');
                    if (text) runs.push({ ...inherited, text });
                    return;
                }
                if (child.nodeType !== Node.ELEMENT_NODE) return;

                const tag = child.tagName.toLowerCase();

                // Nested lists are walked by addList; UI chrome never belongs here
                if (tag === 'ul' || tag === 'ol') return;
                if (child.classList?.contains('copy-btn')) return;
                if (child.classList?.contains('mermaid-controls')) return;

                if (tag === 'br') {
                    runs.push({ ...inherited, text: '\n' });
                    return;
                }

                const style = { ...inherited };
                if (tag === 'strong' || tag === 'b') style.bold = true;
                if (tag === 'em' || tag === 'i') style.italic = true;
                if (tag === 'code') style.code = true;
                if (tag === 'a') style.href = child.getAttribute('href') || inherited.href;

                runs.push(...collectRuns(child, style));
            });

            return runs;
        }

        // Draws styled runs with word wrapping, keeping links clickable
        function addRichText(element, size, baseStyle = {}, indent = 0, step = lineHeight) {
            const runs = collectRuns(element, baseStyle);
            if (!runs.length) return;

            const left = margin + indent;
            const limit = margin + maxWidth;
            let x = left;
            let atLineStart = true;

            const nextLine = () => {
                yPosition += step;
                checkPageBreak(step);
                x = left;
                atLineStart = true;
            };

            doc.setFontSize(size);
            checkPageBreak(step);

            for (const run of runs) {
                if (run.text === '\n') { nextLine(); continue; }

                const { font, style } = fontStyleFor(run);

                for (const token of run.text.split(/(\s+)/)) {
                    if (!token) continue;

                    doc.setFont(font, style);
                    doc.setFontSize(run.code ? size - 1 : size);

                    if (/^\s+$/.test(token)) {
                        if (!atLineStart) x += doc.getTextWidth(' ');
                        continue;
                    }

                    let width = doc.getTextWidth(token);

                    // A single token wider than the column has to be broken up
                    if (width > limit - left) {
                        for (const piece of doc.splitTextToSize(token, limit - left)) {
                            if (!atLineStart) nextLine();
                            drawToken(piece, run, font, style, doc.getTextWidth(piece));
                        }
                        continue;
                    }

                    if (!atLineStart && x + width > limit) nextLine();
                    drawToken(token, run, font, style, width);
                }
            }

            yPosition += step;

            function drawToken(token, run, font, style, width) {
                doc.setFont(font, style);

                if (run.code) {
                    doc.setFillColor(...CODE_BG);
                    doc.rect(x - 0.4, yPosition - size * 0.32, width + 0.8, size * 0.46, 'F');
                    doc.setTextColor(...CODE_COLOR);
                } else if (run.href) {
                    doc.setTextColor(...LINK_COLOR);
                } else {
                    doc.setTextColor(0, 0, 0);
                }

                doc.text(token, x, yPosition);

                if (run.href) {
                    doc.setDrawColor(...LINK_COLOR);
                    doc.setLineWidth(0.2);
                    doc.line(x, yPosition + 0.8, x + width, yPosition + 0.8);
                    doc.link(x, yPosition - size * 0.32, width, size * 0.46, { url: run.href });
                }

                doc.setTextColor(0, 0, 0);
                x += width;
                atLineStart = false;
            }
        }

        // Helper: Add a list, one level at a time.
        // Only direct children are walked — a flat querySelectorAll('li') would emit
        // nested items twice: once inside the parent item's text, once on their own.
        async function addList(listEl, depth = 0) {
            const ordered = listEl.tagName.toLowerCase() === 'ol';

            let counter = parseInt(listEl.getAttribute('start') ?? '1', 10);
            if (Number.isNaN(counter)) counter = 1;

            for (const item of listEl.querySelectorAll(':scope > li')) {
                const sublists = Array.from(item.children).filter(child =>
                    ['ul', 'ol'].includes(child.tagName.toLowerCase()));

                // This item's own text, with any nested list removed
                const ownText = item.cloneNode(true);
                Array.from(ownText.children).forEach(child => {
                    if (['ul', 'ol'].includes(child.tagName.toLowerCase())) child.remove();
                });

                // GFM task lists carry their state in a checkbox, which has no text
                const checkbox = item.querySelector(':scope > input[type="checkbox"]');
                const marker = checkbox
                    ? (checkbox.checked ? '[x]' : '[ ]')
                    : (ordered ? `${counter++}.` : '•');

                const listIndent = 5 + depth * 6;

                doc.setFont(fontToUse, 'normal');
                doc.setFontSize(fontSize.body);
                checkPageBreak(lineHeight);
                doc.text(marker, margin + listIndent, yPosition);

                await addTextAndFigures(
                    ownText, fontSize.body, {},
                    listIndent + doc.getTextWidth(`${marker} `));

                for (const sublist of sublists) await addList(sublist, depth + 1);
            }
        }

        async function addCodeBlock(element) {
            try {
                await addElementAsImage(element);
            } catch (error) {
                console.error('Error rendering code block:', error);
                addWrappedText(getCleanText(element), fontSize.code, 'normal', 5);
            }
        }

        function capture(element) {
            return html2canvas(element, {
                scale: rasterScale,
                backgroundColor: '#ffffff',
                logging: false
            });
        }

        function placeRaster(canvas, width, height, gap = 3) {
            checkPageBreak(height);
            const left = isRtlDocument ? pageWidth - margin - width : margin;
            doc.addImage(canvas.toDataURL('image/png'), 'PNG', left, yPosition, width, height);
            yPosition += height + gap;
        }

        function sliceCanvas(canvas, top, height) {
            const slice = document.createElement('canvas');
            slice.width = canvas.width;
            slice.height = height;
            slice.getContext('2d').drawImage(canvas, 0, top, canvas.width, height, 0, 0, canvas.width, height);
            return slice;
        }

        async function addDiagram(element) {
            try {
                const canvas = await capture(element);
                if (!canvas.width || !canvas.height) throw new Error('Empty diagram');
                const scale = Math.min(maxWidth / canvas.width, usableHeight / canvas.height);
                placeRaster(canvas, canvas.width * scale, canvas.height * scale);
            } catch (error) {
                console.error('Error rendering diagram:', error);
                addWrappedText('[Diagram]', fontSize.body);
            }
        }

        // Preserve the browser's contextual shaping and bidi layout for RTL
        // text. Split oversized raster content across pages without distortion.
        async function addElementAsImage(element) {
            const canvas = await capture(element);
            if (!canvas.width || !canvas.height) return;

            const mmPerPixel = Math.min(1 / (pxPerMm * rasterScale), maxWidth / canvas.width);
            const width = canvas.width * mmPerPixel;
            if (canvas.height * mmPerPixel <= usableHeight) {
                placeRaster(canvas, width, canvas.height * mmPerPixel);
                return;
            }

            let top = 0;
            while (top < canvas.height) {
                checkPageBreak(lineHeight);
                const room = pageHeight - margin - yPosition;
                const count = Math.min(canvas.height - top, Math.floor(room / mmPerPixel));
                placeRaster(sliceCanvas(canvas, top, count), width, count * mmPerPixel, 0);
                top += count;
            }
            yPosition += 3;
        }

        function* figureParts(element) {
            const range = document.createRange();
            range.selectNodeContents(element);
            for (const image of element.querySelectorAll('img')) {
                range.setEndBefore(image);
                const text = element.cloneNode(false);
                text.append(range.cloneContents());
                if (text.textContent.trim()) yield text;
                yield image;
                range.setEnd(element, element.childNodes.length);
                range.setStartAfter(image);
            }
            const text = element.cloneNode(false);
            text.append(range.cloneContents());
            if (text.textContent.trim()) yield text;
        }

        async function addFigure(image, indent = 0) {
            try {
                await image.decode();
                const naturalWidth = image.naturalWidth;
                const naturalHeight = image.naturalHeight;
                if (!naturalWidth || !naturalHeight) throw new Error('Empty image');

                const mmPerPixel = Math.min(1 / pxPerMm, (maxWidth - indent) / naturalWidth,
                    usableHeight / naturalHeight);
                const width = naturalWidth * mmPerPixel;
                const height = naturalHeight * mmPerPixel;
                // Canvas normalizes SVG, WebP and other browser-readable formats
                // to PNG without depending on jsPDF's image decoders.
                const canvas = document.createElement('canvas');
                canvas.width = Math.max(1, Math.round(width * pxPerMm * rasterScale));
                canvas.height = Math.max(1, Math.round(height * pxPerMm * rasterScale));
                canvas.getContext('2d').drawImage(image, 0, 0, canvas.width, canvas.height);

                checkPageBreak(height);
                const left = isRtlDocument ? pageWidth - margin - width : margin + indent;
                doc.addImage(canvas.toDataURL('image/png'), 'PNG', left, yPosition, width, height);
                yPosition += height + 5;
            } catch {
                const fallback = document.createElement('p');
                fallback.textContent = image.alt.trim() ? 'Image unavailable - ' + image.alt.trim() : 'Image unavailable';
                if (isRtlDocument) {
                    preview.appendChild(fallback);
                    try {
                        await addElementAsImage(fallback);
                    } finally {
                        fallback.remove();
                    }
                } else {
                    addWrappedText(fallback.textContent, fontSize.body, 'normal', indent);
                }
            }
        }

        async function addTextAndFigures(element, size, style = {}, indent = 0, step = lineHeight) {
            if (!element.querySelector('img')) {
                addRichText(element, size, style, indent, step);
                return;
            }
            for (const part of figureParts(element)) {
                if (part.tagName === 'IMG') await addFigure(part, indent);
                else addRichText(part, size, style, indent, step);
            }
        }

        async function addRtlContent(element) {
            if (!element.querySelector('img')) {
                await addElementAsImage(element);
                return;
            }
            for (const part of figureParts(element)) {
                if (part.tagName === 'IMG') {
                    await addFigure(part);
                } else {
                    element.before(part);
                    try {
                        await addElementAsImage(part);
                    } finally {
                        part.remove();
                    }
                }
            }
        }

        function addStructuredRow(row, roadmap) {
            const titleElement = row.querySelector(roadmap ? 'strong' : '.priority-labels');
            const id = row.querySelector('.milestone-id');
            const detailsElement = row.querySelector('.milestone-description');
            if (!titleElement || (roadmap && (!id || !detailsElement))) {
                addRichText(row, fontSize.body);
                return;
            }
            const title = roadmap
                ? id.textContent + '  ' + titleElement.textContent : getCleanText(titleElement);
            const description = roadmap ? detailsElement.textContent : '';
            const size = fontSize.body;
            doc.setFontSize(size);
            doc.setFont(fontToUse, 'bold');
            const titleLines = doc.splitTextToSize(title, maxWidth);
            doc.setFont(fontToUse, 'normal');
            const details = description ? doc.splitTextToSize(description, maxWidth) : [];
            const rowHeight = (titleLines.length + details.length) * lineHeight + (roadmap ? 2 : 5);
            if (rowHeight <= usableHeight) checkPageBreak(rowHeight);

            function drawLines(lines, style) {
                doc.setFont(fontToUse, style);
                doc.setTextColor(0, 0, 0);
                for (const line of lines) {
                    checkPageBreak(lineHeight);
                    doc.text(line, margin, yPosition);
                    yPosition += lineHeight;
                }
            }
            drawLines(titleLines, 'bold');
            drawLines(details, 'normal');
            if (roadmap) {
                yPosition += 2;
                return;
            }

            const bars = Array.from(row.querySelectorAll('.priority-track span'));
            if (!bars.length) return;
            const gap = 1;
            const width = (maxWidth - gap * (bars.length - 1)) / bars.length;
            checkPageBreak(5);
            bars.forEach((bar, index) => {
                const color = getComputedStyle(bar).backgroundColor.match(/[\d.]+/g)?.slice(0, 3).map(Number) ?? ACCENT;
                doc.setFillColor(...color);
                doc.roundedRect(margin + index * (width + gap), yPosition - 2, width, 2, 0.6, 0.6, 'F');
            });
            yPosition += 5;
        }

        async function addRtlTable(table) {
            const canvas = await capture(table);
            if (!canvas.width || !canvas.height) return;
            const top = table.getBoundingClientRect().top;
            const width = Math.min(canvas.width / (pxPerMm * rasterScale), maxWidth);
            const mmPerPixel = width / canvas.width;
            const bottomOf = node => Math.min(canvas.height, Math.round(
                (node.getBoundingClientRect().bottom - top) * canvas.height / table.getBoundingClientRect().height));
            const headerEnd = table.tHead ? bottomOf(table.tHead) : 0;
            const rows = Array.from(table.rows).filter(row => !table.tHead?.contains(row));
            const repeatHeader = headerEnd > 0 && headerEnd * mmPerPixel <= usableHeight - lineHeight;
            const header = repeatHeader ? sliceCanvas(canvas, 0, headerEnd) : null;
            const drawHeader = () => {
                if (header) placeRaster(header, width, header.height * mmPerPixel, 0);
            };
            let offset = repeatHeader ? headerEnd : 0;
            if (header) {
                const firstRowHeight = rows.length ? (bottomOf(rows[0]) - headerEnd) * mmPerPixel : 0;
                checkPageBreak(headerEnd * mmPerPixel + Math.min(firstRowHeight, usableHeight - headerEnd * mmPerPixel));
                drawHeader();
            }

            // Use row boundaries so ordinary rows stay whole and repeat the
            // rasterized header on continuation pages.
            const boundaries = rows.map(bottomOf);
            if (!repeatHeader && headerEnd) boundaries.unshift(headerEnd);
            if (boundaries.length) boundaries[boundaries.length - 1] = canvas.height;
            for (const end of boundaries) {
                if (end <= offset) continue;
                const freshRoom = usableHeight - (header ? header.height * mmPerPixel : 0);
                const rowHeight = (end - offset) * mmPerPixel;
                if (rowHeight <= freshRoom && checkPageBreak(rowHeight)) drawHeader();
                while (offset < end) {
                    if (checkPageBreak(mmPerPixel)) drawHeader();
                    const count = Math.min(end - offset, Math.floor((pageHeight - margin - yPosition) / mmPerPixel));
                    if (count < 1) {
                        doc.addPage();
                        yPosition = margin;
                        drawHeader();
                        continue;
                    }
                    placeRaster(sliceCanvas(canvas, offset, count), width, count * mmPerPixel, 0);
                    offset += count;
                }
            }
            yPosition += 4;
        }

        function addTextTable(table) {
            const headerRow = table.tHead?.rows[0];
            const rows = Array.from(table.rows).filter(row => row !== headerRow);
            const columns = Math.max(1, headerRow?.cells.length ?? 0, ...rows.map(row => row.cells.length));
            const width = maxWidth / columns;
            const size = 8;
            const step = 3.8;
            const pad = 1.4;
            const rowHeight = lineCount => lineCount * step + 2 * pad;

            function measure(row, heading) {
                doc.setFont(fontToUse, heading ? 'bold' : 'normal');
                doc.setFontSize(size);
                const cells = Array.from({ length: columns }, (_, index) =>
                    doc.splitTextToSize(row.cells[index] ? getCleanText(row.cells[index]) : '', Math.max(1, width - 2 * pad)));
                return { cells, count: Math.max(1, ...cells.map(cell => cell.length)) };
            }

            function draw(row, from, count, heading, stripe) {
                const height = rowHeight(count);
                doc.setFont(fontToUse, heading ? 'bold' : 'normal');
                doc.setFontSize(size);
                const fill = heading ? ACCENT : stripe ? [249, 249, 249] : [255, 255, 255];
                doc.setDrawColor(225, 225, 225);
                doc.setLineWidth(0.2);
                for (let column = 0; column < columns; column++) {
                    const x = margin + column * width;
                    doc.setFillColor(...fill);
                    doc.rect(x, yPosition, width, height, 'FD');
                    doc.setTextColor(heading ? 255 : 0);
                    row.cells[column].slice(from, from + count).forEach((line, index) => {
                        doc.text(line, x + pad, yPosition + pad + (index + 0.8) * step);
                    });
                }
                yPosition += height;
                doc.setTextColor(0, 0, 0);
            }

            const heading = headerRow ? measure(headerRow, true) : null;
            const measured = rows.map(row => measure(row, false));
            const repeatHeading = heading && rowHeight(heading.count) + rowHeight(1) <= usableHeight;
            const headingHeight = repeatHeading ? rowHeight(heading.count) : 0;
            const drawHeading = () => {
                if (repeatHeading) draw(heading, 0, heading.count, true, false);
            };

            function placeRow(row, isHeading, stripe) {
                const height = rowHeight(row.count);
                if (height <= usableHeight - headingHeight && checkPageBreak(height)) drawHeading();
                let offset = 0;
                while (offset < row.count) {
                    if (checkPageBreak(rowHeight(1))) drawHeading();
                    const room = pageHeight - margin - yPosition;
                    const count = Math.min(row.count - offset, Math.floor((room - 2 * pad + 0.0001) / step));
                    draw(row, offset, count, isHeading, stripe);
                    offset += count;
                }
            }

            if (repeatHeading) {
                const firstHeight = measured.length ? rowHeight(measured[0].count) : 0;
                checkPageBreak(headingHeight + Math.min(firstHeight, usableHeight - headingHeight));
                drawHeading();
            } else if (heading) {
                placeRow(heading, true, false);
            }
            measured.forEach((row, index) => placeRow(row, false, index % 2 === 1));
            yPosition += 4;
        }

        // Treat figure and row boundaries as blocks even when the preview
        // places them inside paragraphs or compound components.
        const children = Array.from(preview.children).flatMap(element =>
            element.classList.contains('table-wrap') ? Array.from(element.children) : [element]);
        const isRtlDocument = preview.classList.contains('rtl');

        for (const element of children) {
            const tagName = element.tagName.toLowerCase();
            if (tagName === 'img') {
                await addFigure(element);
                continue;
            }

            if (element.classList.contains('structured-block')) {
                const roadmap = element.classList.contains('roadmap');
                for (const row of element.children) {
                    if (isRtlDocument) await addElementAsImage(row);
                    else addStructuredRow(row, roadmap);
                }
                continue;
            }

            if (tagName === 'table') {
                if (isRtlDocument) await addRtlTable(element);
                else addTextTable(element);
                continue;
            }

            if (element.classList.contains('mermaid-wrapper') || tagName === 'svg' || element.querySelector('svg')) {
                await addDiagram(element);
                continue;
            }

            if (isRtlDocument || element.classList.contains('plain-text')) {
                try {
                    await addRtlContent(element);
                } catch (error) {
                    console.error('Error rendering PDF content:', error);
                    addWrappedText(getCleanText(element), fontSize.body);
                }
                continue;
            }

            if (tagName.match(/^h[1-6]$/)) {
                const level = Number(tagName[1]);
                checkPageBreak(15);
                yPosition += 3;
                await addTextAndFigures(element, fontSize['h' + level], { bold: true }, 0, lineHeight * 1.3);
                yPosition += 2;
            } else if (tagName === 'ul' || tagName === 'ol') {
                await addList(element);
                yPosition += 3;
            } else if (tagName === 'pre') {
                await addCodeBlock(element);
            } else if (tagName === 'blockquote') {
                checkPageBreak(15);
                doc.setDrawColor(...ACCENT);
                doc.setLineWidth(1);
                doc.line(margin, yPosition, margin, yPosition + 10);
                await addTextAndFigures(element, fontSize.body, {}, 5);
                yPosition += 3;
            } else if (tagName === 'hr') {
                checkPageBreak(5);
                doc.setDrawColor(...ACCENT);
                doc.setLineWidth(0.5);
                doc.line(margin, yPosition, pageWidth - margin, yPosition);
                yPosition += 5;
            } else {
                await addTextAndFigures(element, fontSize.body);
                yPosition += 2;
            }
        }

        // Generate filename with timestamp
        const timestamp = new Date().toISOString().split('T')[0];
        const filename = `markdown-export${targetLanguage ? '-' + targetLanguage : ''}-${timestamp}.pdf`;

        // Save the PDF
        doc.save(filename);

        console.log(`✓ PDF exported successfully: ${filename}`);

    } catch (error) {
        console.error('PDF Export Error:', error);
        // downloadAsPDF owns the button state and restores it in its finally block
        throw error;
    } finally {
        preview?.remove();
    }
}

// ============================================================================
// EXPORT
// ============================================================================

window.downloadAsPDF = downloadAsPDF;

console.log('PDF Export module (Persian support) loaded');
console.log('Persian font path: fonts/Vazir.ttf');

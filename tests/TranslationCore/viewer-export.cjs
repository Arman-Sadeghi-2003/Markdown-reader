const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const os = require('node:os');
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const {spawn, execFileSync} = require('node:child_process');
const {once} = require('node:events');
const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

async function main() {
  const providerFixtures = {
    '--ollama-local': 'Ollama Local',
    '--ollama-cloud': 'Ollama Cloud',
    '--mymemory-ui': 'MyMemory (online API)'
  };
  const providerFlag = Object.keys(providerFixtures).find(flag => process.argv.includes(flag));
  const temp = await fs.mkdtemp(path.join(os.tmpdir(), 'reader-pdf-'));
  const edge = spawn(process.env.EDGE_PATH || 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
    ['--headless=new','--remote-debugging-port=0','--disable-extensions','--no-first-run',
     '--allow-file-access-from-files','--user-data-dir=' + temp,'about:blank'], {windowsHide:true,stdio:'ignore'});
  const closed = once(edge,'exit');
  let socket;
  try {
    let port;
    for (let i=0; i<100 && !port; i++) {
      try { port = (await fs.readFile(path.join(temp,'DevToolsActivePort'),'utf8')).split('\n')[0]; }
      catch { await wait(100); }
    }
    const pages = await (await fetch('http://127.0.0.1:' + port + '/json/list')).json();
    socket = new WebSocket(pages.find(p => p.type === 'page').webSocketDebuggerUrl);
    await once(socket,'open');
    let id = 0;
    const pending = new Map();
    socket.onmessage = ({data}) => {
      const msg = JSON.parse(data);
      if (pending.has(msg.id)) { pending.get(msg.id)(msg); pending.delete(msg.id); }
    };
    async function call(method, params = {}) {
      const key = ++id;
      const response = new Promise(resolve => pending.set(key, resolve));
      socket.send(JSON.stringify({id:key, method, params}));
      const msg = await response;
      if (msg.error) throw Error(msg.error.message);
      return msg.result;
    }
    async function evaluate(expression) {
      const r = await call('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true});
      if (r.exceptionDetails) throw Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
      return r.result.value;
    }
    await call('Page.enable');
    await call('Emulation.setFocusEmulationEnabled',{enabled:true});
    await call('Page.addScriptToEvaluateOnNewDocument',{source:
      "window.chrome ??= {}; window.chrome.webview = new EventTarget(); window.chrome.webview.postMessage = () => {}; window.alert = s => {throw Error(s)};"});
    await call('Page.setDownloadBehavior',{behavior:'allow', downloadPath:temp});
    await call('Page.navigate',{url:pathToFileURL(path.resolve(__dirname,'../../MarkdownReader/Web/viewer.html')).href});
    for (let i=0; i<100 && !await evaluate("typeof window.__renderMarkdown === 'function' && document.readyState === 'complete'");i++) await wait(100);
    if (providerFlag) {
      const result = JSON.parse(execFileSync('dotnet', ['run', '--no-build', '--project', __dirname, '--', providerFlag], {encoding:'utf8'}));
      await evaluate(`window.__renderMarkdown(${JSON.stringify(result.original)},false,'test')`);
      await evaluate(`chrome.webview.dispatchEvent(new MessageEvent('message',{data:${JSON.stringify(result)}}))`);
      const status = await evaluate("document.querySelector('#variantStatus').textContent");
      assert.ok(status.startsWith(providerFixtures[providerFlag] + ' · '));
      assert.match(status, /2\/2 segments changed/);
      await evaluate("chrome.webview.postMessage = msg => window.lastSaveRequest = msg");
      await evaluate("document.querySelector('#saveTranslation').click()");
      assert.equal(await evaluate("lastSaveRequest.type"), 'save-translation');
      assert.equal(await evaluate("lastSaveRequest.documentId"), result.documentId);
      for (const [view, expected] of [['original', result.original], ['translated', result.markdown]]) {
        await evaluate(`document.querySelector('#variant').value='${view}'; switchVariant()`);
        assert.equal(await evaluate("document.querySelector('#inputArea').value"), expected);
        if (process.argv.includes('--export')) {
          await evaluate('previewDiagramsReady');
          assert.equal(await evaluate("document.querySelector('#output').classList.contains(currentDirection) && currentDirection"),view === 'original' ? 'ltr' : 'rtl');
          assert.equal(await evaluate("Boolean(document.querySelector('#output #guide') && document.querySelector('#output a[href=\"#guide\"]'))"),true);
          assert.equal(await evaluate("document.querySelectorAll('#output .mermaid .node').length"),2);
          await evaluate("zoomMermaid('mermaid-0','in')");
          assert.equal(await evaluate("document.querySelector('.mermaid-content').style.getPropertyValue('--mermaid-zoom')"),'1.12');
          await evaluate('downloadAsPDF()');
        }
      }
      if (process.argv.includes('--export')) {
        let pdfs = [];
        for (let i=0;i<100 && pdfs.length!==2;i++) {
          pdfs = (await fs.readdir(temp)).filter(name => name.endsWith('.pdf'));
          if (pdfs.length!==2) await wait(100);
        }
        assert.equal(pdfs.length,2);
        assert.equal(pdfs.filter(name=>name.includes('-fa-')).length,1);
        for (const pdf of pdfs) assert.match((await fs.readFile(path.join(temp,pdf))).toString('latin1'), /^%PDF-/);
        assert.match(await evaluate("document.querySelector('#variantStatus').textContent"),/Fenced content preserved/);
      }
      console.log(`Mocked ${providerFixtures[providerFlag]} translation, provider label and both previews passed.`);
      return;
    }
    const fixture = JSON.parse(execFileSync('dotnet', ['run', '--no-build', '--project', __dirname, '--', '--viewer-fixture'], {encoding:'utf8'}));
    const google = JSON.parse(execFileSync('dotnet', ['run', '--no-build', '--project', __dirname, '--', '--google-viewer-fixture'], {encoding:'utf8'}));
    async function inspect(labels) {
      await evaluate('previewDiagramsReady');
      assert.deepEqual(await evaluate(`['.priority-labels strong','.priority-labels span','.milestone-id','.roadmap strong','.milestone-description', '.mermaid .nodeLabel','.mermaid .node:last-child .nodeLabel'].map(s=>document.querySelector('#output '+s)?.textContent)`),labels);
      assert.equal(await evaluate("document.querySelectorAll('#output .priority-track .filled').length"),4);
      assert.equal(await evaluate("document.querySelectorAll('#output .mermaid .node').length"),2);
      assert.equal(await evaluate("document.querySelectorAll('#output .mermaid path.flowchart-link').length"),1);
      await evaluate("zoomMermaid('mermaid-0','in')");
      assert.equal(await evaluate("document.querySelector('.mermaid-content').style.getPropertyValue('--mermaid-zoom')"),'1.12');
      assert.equal(await evaluate(`(() => {
        const viewport = document.querySelector('.mermaid-viewport');
        viewport.style.width = '80px';
        viewport.scrollLeft = 0;
        document.querySelector('.mermaid-wrapper').dispatchEvent(new PointerEvent('pointerenter'));
        document.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',cancelable:true}));
        const moved = viewport.scrollLeft > 0;
        document.dispatchEvent(new KeyboardEvent('keydown',{key:'0',ctrlKey:true,cancelable:true}));
        viewport.style.removeProperty('width');
        return moved && !document.querySelector('.mermaid-content').style.getPropertyValue('--mermaid-zoom');
      })()`),true);
    }
    await evaluate(`window.__renderMarkdown(${JSON.stringify(fixture.original)},false,'test')`);
    await inspect(['Hello','Very high','M1','Introduction','Hello world','Hello','World']);
    await evaluate(`chrome.webview.dispatchEvent(new MessageEvent('message',{data:{type:'translation-preview', documentId:'test',operationId:'op',markdown:${JSON.stringify(fixture.translated)},target:'fa',source:'en',changed:6,total:6}}))`);
    await inspect(['سلام','Very high','M1','مقدمه','سلام جهان','سلام','جهان']);
    assert.equal(await evaluate("document.querySelector('#output h1').textContent"),'راهنما');
    assert.equal(await evaluate("document.querySelector('#output').lang"),'fa');
    await evaluate('downloadAsPDF()');
    await evaluate("document.querySelector('#variant').value='original'; switchVariant()");
    assert.equal(await evaluate("document.querySelector('#output h1').textContent"),'Guide');
    await evaluate('downloadAsPDF()');
    let pdfs = [];
    for (let i=0;i<100 && pdfs.length!==2;i++) {
      pdfs = (await fs.readdir(temp)).filter(name=>name.endsWith('.pdf'));
      if (pdfs.length!==2) await wait(100);
    }
    assert.equal(pdfs.length,2);
    assert.ok(pdfs.some(name=>name.includes('-fa-')));
    for (const pdf of pdfs) {
      const content = (await fs.readFile(path.join(temp,pdf))).toString('latin1');
      assert.ok(content.startsWith('%PDF-'));
      assert.match(content,/\/Subtype\s*\/Image/);
      assert.ok(!content.includes('[Diagram]'));
    }
    await evaluate(`window.__renderMarkdown(${JSON.stringify(google.original)},false,'google-doc')`);
    const message = {...google, type:'translation-preview', documentId:'google-doc', operationId:'google-op',
      target:'fa', source:'en', changed:2, total:2};
    await evaluate(`chrome.webview.dispatchEvent(new MessageEvent('message',{data:${JSON.stringify(message)}}))`);
    assert.equal(await evaluate("document.querySelector('#output h1').textContent"),'سلام');
    assert.match(await evaluate("document.querySelector('#variantStatus').textContent"),/^Google Cloud Translation/);
    await evaluate("window.__renderMarkdown('hello this is test',false,'demo-doc'); setDirection('ltr')");
    const unmatched = {...message, documentId:'demo-doc', provider:'offline-preview', changed:0, total:1,
      markdown:'hello this is test'};
    await evaluate(`chrome.webview.dispatchEvent(new MessageEvent('message',{data:${JSON.stringify(unmatched)}}))`);
    assert.deepEqual(await evaluate(`[document.querySelector('#output p').textContent, currentDirection,
      document.querySelector('#output').lang, document.querySelector('#variant').value,
      document.querySelector('#saveTranslation').disabled, document.querySelector('#variantStatus').hidden]`),
      ['hello this is test','ltr','','original',true,false]);
    assert.match(await evaluate("document.querySelector('#variantStatus').textContent"),/No offline demo phrases matched/);
    console.log('Bundled viewer displayed the mocked Google result and exported original and Persian fixture PDFs.');
  } finally {
    socket?.close(); edge.kill(); await closed;
    await fs.rm(temp,{recursive:true,force:true,maxRetries:10,retryDelay:200});
  }
}
main().catch(e=>{ console.error(e);process.exitCode=1; });


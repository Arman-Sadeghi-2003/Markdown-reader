const assert = require('node:assert/strict');
const fs = require('node:fs/promises');
const os = require('node:os');
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const {spawn, execFileSync} = require('node:child_process');
const {once} = require('node:events');
const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

async function main() {
  const myMemoryOnly = process.argv.includes('--mymemory-ui');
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
    await call('Page.addScriptToEvaluateOnNewDocument',{source:
      "window.chrome ??= {}; window.chrome.webview = new EventTarget(); window.chrome.webview.postMessage = () => {}; window.alert = s => {throw Error(s)};"});
    await call('Page.setDownloadBehavior',{behavior:'allow', downloadPath:temp});
    await call('Page.navigate',{url:pathToFileURL(path.resolve(__dirname,'../../MarkdownReader/Web/viewer.html')).href});
    for (let i=0; i<100 && !await evaluate("typeof window.__renderMarkdown === 'function' && document.readyState === 'complete'");i++) await wait(100);
    if (myMemoryOnly) {
      const result = JSON.parse(execFileSync('dotnet', ['run', '--no-build', '--project', __dirname, '--', '--mymemory-ui'], {encoding:'utf8'}));
      await evaluate(`window.__renderMarkdown(${JSON.stringify(result.original)},false,'test')`);
      await evaluate(`chrome.webview.dispatchEvent(new MessageEvent('message',{data:${JSON.stringify(result)}}))`);
      assert.match(await evaluate("document.querySelector('#variantStatus').textContent"), /^MyMemory .*2\/2/);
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
      console.log('Mocked WPF translation, MyMemory label and both preview selections passed.');
      return;
    }
    await evaluate("window.__renderMarkdown('# Guide',false,'test')");
    await evaluate("chrome.webview.dispatchEvent(new MessageEvent('message',{data:{type:'translation-preview', documentId:'test',operationId:'op',markdown:'# راهنما',target:'fa',source:'en',changed:1,total:1}}))");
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
    for (const pdf of pdfs) assert.equal((await fs.readFile(path.join(temp,pdf))).subarray(0,5).toString(),'%PDF-');
    console.log('Bundled viewer switched variants and exported original and Persian PDFs.');
  } finally {
    socket?.close(); edge.kill(); await closed;
    await fs.rm(temp,{recursive:true,force:true,maxRetries:10,retryDelay:200});
  }
}
main().catch(e=>{ console.error(e);process.exitCode=1; });


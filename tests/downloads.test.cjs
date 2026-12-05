const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync(require('node:path').join(__dirname, '../docs/downloads.js'), 'utf8');

async function run(pages) {
  const elements = Object.fromEntries(['download', 'download-count', 'download-mac-arm64', 'download-mac-x64', 'mac-download-status'].map(id => [id, {
    href: id === 'download' ? 'original-windows-link' : undefined,
    hidden: true, textContent: '', attrs: { 'aria-disabled': 'true', tabindex: '-1' },
    removeAttribute(name) { delete this.attrs[name]; },
  }]));
  let calls = 0;
  const context = vm.createContext({ URL, Intl, AbortSignal, fetch: async () => {
    const page = pages[calls++];
    if (page instanceof Error) throw page;
    return { ok: true, json: async () => page.data, headers: { get: () => page.next || null } };
  } });
  vm.runInContext(source, context);
  context.document = { getElementById: id => elements[id] };
  await context.showDownloadCount();
  return { elements, calls };
}
const asset = (name, count, tag = 'v1') => ({ name, download_count: count, state: 'uploaded', browser_download_url: `https://github.com/luccadfoli/SpeechRestruct/releases/download/${tag}/${name}` });
(async () => {
  const full = await run([
    { data: [{ assets: [asset('SpeechRestruct-Setup.exe', 10), asset('SpeechRestruct-macOS-arm64.dmg', 4), asset('SpeechRestruct-macOS-x64.dmg', 3)] }], next: '<https://api.github.com/repos/luccadfoli/SpeechRestruct/releases?page=2>; rel="next"' },
    { data: [{ assets: [asset('SpeechRestruct-Setup.exe', 5, 'v0'), asset('SpeechRestruct-macOS-arm64.dmg', 2, 'v0'), asset('source.zip', 1000)] }] },
  ]);
  assert.equal(full.calls, 2);
  assert.match(full.elements['download-count'].textContent, /^24 total installer downloads/);
  assert.match(full.elements['download-mac-arm64'].href, /\/v1\//);
  assert.equal(full.elements['download-mac-arm64'].attrs['aria-disabled'], undefined);
  const pending = await run([{ data: [{ assets: [asset('SpeechRestruct-Setup.exe', 7)] }] }]);
  assert.equal(pending.elements['download-mac-arm64'].href, undefined);
  assert.equal(pending.elements['download-mac-arm64'].attrs['aria-disabled'], 'true');
  const offline = await run([new Error('offline')]);
  assert.equal(offline.elements.download.href, 'original-windows-link');
  assert.match(offline.elements['download-count'].textContent, /unavailable/);
  assert.equal(offline.elements['download-count'].hidden, false);
  console.log('PASS: aggregate platform counts, pagination, newest assets, pending Mac release, and offline fallback');
})().catch(error => { console.error(error); process.exitCode = 1; });

// #170 — V8 CDP CPU profiler for a wasm-boot publish directory.
//
// Captures a 200 µs V8 sampling profile in headless Chrome. Build with `-p:WasmNativeStrip=false
// -p:WasmNativeDebugSymbols=true` so V8 reads the embedded WASM `name` section directly (or pass
// `--symbols <dotnet.native.js.symbols>` if unstripped).
//
// Usage: node profile.mjs --dir <publish/wwwroot> [--symbols <file>] [--port 8810] [--frames 1400]

import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';

const options = {};
for (let i = 2; i < process.argv.length; i++) {
  const t = process.argv[i];
  if (!t.startsWith('--')) continue;
  const k = t.slice(2);
  const n = process.argv[i + 1];
  if (n === undefined || n.startsWith('--')) options[k] = true;
  else { options[k] = n; i++; }
}

const root = options.dir;
if (!root) {
  console.error('profile: --dir <publish/wwwroot> is required');
  process.exit(2);
}

const port = Number(options.port ?? 8810);
const frames = Number(options.frames ?? 1400);
const types = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8', '.json': 'application/json; charset=utf-8',
  '.wasm': 'application/wasm', '.img': 'application/octet-stream',
};

const server = createServer(async (req, res) => {
  try {
    let path = decodeURIComponent(new URL(req.url, 'http://127.0.0.1').pathname);
    if (path.endsWith('/')) path += 'index.html';
    const file = join(root, normalize(path));
    if (!file.startsWith(normalize(root))) {
      res.writeHead(403).end();
      return;
    }
    const body = await readFile(file);
    res.writeHead(200, {
      'content-type': types[extname(file)] ?? 'application/octet-stream',
      'content-length': body.length,
      'cache-control': 'no-store',
    }).end(body);
  } catch { res.writeHead(404).end('not found'); }
});
await new Promise(r => server.listen(port, '127.0.0.1', r));

const symbols = new Map();
if (options.symbols) {
  const txt = await readFile(options.symbols, 'utf8');
  for (const line of txt.split('\n')) {
    const idx = line.indexOf(':');
    if (idx > 0) symbols.set(Number(line.slice(0, idx)), line.slice(idx + 1).trim());
  }
}

const { chromium } = await import(process.env.PLAYWRIGHT ?? 'playwright');
const browser = await chromium.launch({ headless: true });
const context = await browser.newContext();
const page = await context.newPage();
const cdp = await context.newCDPSession(page);

page.on('console', m => {
  const t = m.text();
  if (t.startsWith('MEASURE\tframe_mean') || t.startsWith('MEASURE\tframes_to_desktop') || t.startsWith('DRIVER') || t.startsWith('BENCH: Run')) {
    console.log(t);
  }
});
page.on('pageerror', e => console.log('PAGEERROR:', e.message));

await cdp.send('Profiler.enable');
await cdp.send('Profiler.setSamplingInterval', { interval: 200 });
await cdp.send('Profiler.start');

await page.goto(`http://127.0.0.1:${port}/?frames=${frames}&rom=etos256uk.img`, { waitUntil: 'load', timeout: 60_000 });
await page.waitForFunction('globalThis.__benchDone === true', null, { timeout: 600_000, polling: 200 });

const { profile } = await cdp.send('Profiler.stop');
await browser.close();
server.close();

const nodes = new Map();
for (const n of profile.nodes) nodes.set(n.id, n);
const parentOf = new Map();
for (const n of profile.nodes) {
  for (const c of (n.children ?? [])) parentOf.set(c, n.id);
}

const selfHits = new Map();
const totalHits = new Map();
let totalSamples = 0;

function resolveName(fn) {
  const m = /^wasm-function\[(\d+)\]$/.exec(fn);
  if (m && symbols.size > 0) {
    return symbols.get(Number(m[1])) ?? fn;
  }
  return fn || '(anonymous)';
}

for (const sampleId of (profile.samples ?? [])) {
  totalSamples++;
  const node = nodes.get(sampleId);
  if (!node) continue;
  const selfName = resolveName(node.callFrame.functionName);
  selfHits.set(selfName, (selfHits.get(selfName) ?? 0) + 1);
  const seen = new Set();
  let cur = sampleId;
  while (cur !== undefined) {
    const cn = nodes.get(cur);
    if (!cn) break;
    const name = resolveName(cn.callFrame.functionName);
    if (!seen.has(name)) {
      seen.add(name);
      totalHits.set(name, (totalHits.get(name) ?? 0) + 1);
    }
    cur = parentOf.get(cur);
  }
}

console.log(`\n=== CPU PROFILE (${totalSamples} samples) ===`);
console.log('--- TOP 35 SELF TIME ---');
for (const [name, hits] of [...selfHits.entries()].sort((a, b) => b[1] - a[1]).slice(0, 35)) {
  console.log(`${(100 * hits / totalSamples).toFixed(2).padStart(6)}%  ${String(hits).padStart(6)}  ${name}`);
}

console.log('\n--- TOP 30 TOTAL (INCLUSIVE) TIME ---');
const sortedTot = [...totalHits.entries()].sort((a, b) => b[1] - a[1]);
for (const [name, hits] of sortedTot.slice(0, 30)) {
  console.log(`${(100 * hits / totalSamples).toFixed(2).padStart(6)}%  ${String(hits).padStart(6)}  ${name}`);
}

console.log('\n--- INTERPRETER / GSHAREDVT / TRAMPOLINE HITS (INCLUSIVE) ---');
for (const [name, hits] of sortedTot) {
  if (/interp|gshared|trampoline|rgctx|vcall|jit_call|llvmonly/i.test(name)) {
    console.log(`${(100 * hits / totalSamples).toFixed(2).padStart(6)}%  ${String(hits).padStart(6)}  ${name}`);
  }
}

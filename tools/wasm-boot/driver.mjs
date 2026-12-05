// #170's browser driver — a static server on 127.0.0.1, headless Chrome, and the page's console.
//
// A `file://` page cannot load a wasm module (CORS), so the publish output is served; the port is
// pinned by `--port` so a stale tab or a second run cannot be mistaken for a slow boot. Every console
// line is printed verbatim and kept, so a MEASURE line is copied from the run and never retyped.
//
// Playwright is resolved from $PLAYWRIGHT (a module path) or from the current NODE_PATH, because the
// browser package is fetched once and never committed:
//
//   npm --prefix ~/wasm-tools install playwright && npx --prefix ~/wasm-tools playwright install chromium
//
// Usage: node driver.mjs --dir <publish/wwwroot> [--port 8770] [--frames 1400] [--timeout-ms 3600000]
//                         [--isolated] [--rom etos256uk.img]

import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';

const options = {};
for (let index = 2; index < process.argv.length; index++) {
  const token = process.argv[index];
  if (!token.startsWith('--')) continue;
  const key = token.slice(2);
  const next = process.argv[index + 1];
  if (next === undefined || next.startsWith('--')) {
    options[key] = true;
  } else {
    options[key] = next;
    index++;
  }
}

const root = options.dir;
if (!root) {
  console.error('driver: --dir <publish/wwwroot> is required');
  process.exit(2);
}

const port = Number(options.port ?? 8770);
const frames = Number(options.frames ?? 1400);
const timeoutMs = Number(options['timeout-ms'] ?? 3_600_000);
const rom = options.rom ?? 'etos256uk.img';
const isolated = options.isolated === true;
const cacheable = options.cache === true;
const reload = options.reload === true;
const canvas = options.canvas === true;
// The WebAssembly SDK ships brotli/gzip siblings for every file; serving them as
// `Content-Encoding` is what a static host does, and it makes `transferSize` the number a CDN
// would send rather than the uncompressed one.
const precompressed = options['no-precompressed'] !== true;

const types = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.wasm': 'application/wasm',
  '.dat': 'application/octet-stream',
  '.img': 'application/octet-stream',
  '.dll': 'application/octet-stream',
  '.pdb': 'application/octet-stream',
  '.css': 'text/css; charset=utf-8',
  '.txt': 'text/plain; charset=utf-8',
};

const server = createServer(async (request, response) => {
  try {
    let path = decodeURIComponent(new URL(request.url, 'http://127.0.0.1').pathname);
    if (path.endsWith('/')) path += 'index.html';
    const file = join(root, normalize(path));
    if (!file.startsWith(normalize(root))) {
      response.writeHead(403).end();
      return;
    }
    const body = await readFile(file);
    const accepts = request.headers['accept-encoding'] ?? '';
    let payload = body;
    let encoding;
    if (precompressed && accepts.includes('br')) {
      payload = await readFile(`${file}.br`).catch(() => body);
      encoding = payload === body ? undefined : 'br';
    } else if (precompressed && accepts.includes('gzip')) {
      payload = await readFile(`${file}.gz`).catch(() => body);
      encoding = payload === body ? undefined : 'gzip';
    }

    const headers = {
      'content-type': types[extname(file)] ?? 'application/octet-stream',
      'content-length': payload.length,
      'cache-control': cacheable ? 'public, max-age=31536000, immutable' : 'no-store',
      vary: 'accept-encoding',
    };
    if (encoding) {
      headers['content-encoding'] = encoding;
    }
    if (isolated) {
      headers['cross-origin-opener-policy'] = 'same-origin';
      headers['cross-origin-embedder-policy'] = 'require-corp';
    }
    response.writeHead(200, headers).end(payload);
  } catch {
    response.writeHead(404).end('not found');
  }
});

await new Promise(resolve => server.listen(port, '127.0.0.1', resolve));

const { chromium } = await import(process.env.PLAYWRIGHT ?? 'playwright');
const browser = await chromium.launch({
  headless: true,
  args: [
    '--disable-background-timer-throttling',
    '--disable-backgrounding-occluded-windows',
    '--disable-renderer-backgrounding',
  ],
});

const context = await browser.newContext();
const page = await context.newPage();

const lines = [];
let failed = false;

page.on('console', message => {
  const text = message.text();
  lines.push(text);
  console.log(text);
});
page.on('pageerror', error => {
  failed = true;
  console.log(`DRIVER: page error — ${error.message}`);
});
page.on('requestfailed', request => {
  failed = true;
  console.log(`DRIVER: request failed — ${request.url()} (${request.failure()?.errorText})`);
});

const url = `http://127.0.0.1:${port}/?frames=${frames}&rom=${encodeURIComponent(rom)}${options.observer ? `&observer=${encodeURIComponent(options.observer)}` : ''}`;
console.log(`DRIVER: chromium ${browser.version()}, isolated ${isolated}, ${url}`);

const started = Date.now();
const loadavg = await readFile('/proc/loadavg', 'utf8').then(text => text.trim()).catch(() => 'n/a');
console.log(`DRIVER: loadavg ${loadavg}`);
try {
  await page.goto(url, { waitUntil: 'load', timeout: 60_000 });
  await page.waitForFunction('globalThis.__benchDone === true', null, { timeout: timeoutMs, polling: 500 });
} catch (error) {
  failed = true;
  console.log(`DRIVER: did not finish — ${error.message}`);
}

const measured = lines.filter(line => line.startsWith('MEASURE\t')).length;
console.log(`DRIVER: ${measured} MEASURE line(s), ${((Date.now() - started) / 1000).toFixed(1)} s wall, ${failed ? 'FAILED' : 'complete'}`);

// A second load in the same context: with `--cache` the server sends a one-year immutable
// Cache-Control, so this is the cached visit's wire cost (the first one's is in the page's own
// MEASURE line).
if (reload && !failed) {
  const before = lines.length;
  await page.reload({ waitUntil: 'load' });
  await page.waitForFunction('globalThis.__benchDone === true', null, { timeout: timeoutMs, polling: 500 });
  const reloaded = await page.evaluate(() => {
    const resources = performance.getEntriesByType('resource');
    return {
      count: resources.length,
      transfer: resources.reduce((total, entry) => total + entry.transferSize, 0),
      decoded: resources.reduce((total, entry) => total + entry.decodedBodySize, 0),
    };
  });
  void before;
  console.log(`MEASURE\treload_transfer_bytes\t${reloaded.transfer}\tbytes\t${reloaded.count}\tresource timing, the cached load`);
  console.log(`MEASURE\treload_decoded_bytes\t${reloaded.decoded}\tbytes\t${reloaded.count}\tresource timing, the cached load`);
}

// What a presenter would add: the browser's own cost of handing a 320×200 RGBA buffer to a canvas.
// This is not the machine's frame — the shifter's output path is #12's — it is the floor a blit
// would sit on, measured in this browser on this host.
if (canvas) {
  const blit = await page.evaluate(() => {
    const element = document.createElement('canvas');
    element.width = 320;
    element.height = 200;
    const context = element.getContext('2d');
    const image = context.createImageData(320, 200);
    for (let index = 0; index < image.data.length; index++) {
      image.data[index] = (index * 31) & 0xff;
    }

    const passes = 200;
    const began = performance.now();
    for (let pass = 0; pass < passes; pass++) {
      image.data[0] = pass & 0xff;
      context.putImageData(image, 0, 0);
    }

    return (performance.now() - began) / passes;
  });
  console.log(`MEASURE\tcanvas_blit_ms\t${blit.toFixed(3)}\tms\t200\tputImageData 320x200 RGBA, the browser's own cost`);
}

await browser.close();
server.close();
process.exit(failed ? 1 : 0);

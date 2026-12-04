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
    const headers = {
      'content-type': types[extname(file)] ?? 'application/octet-stream',
      'content-length': body.length,
      'cache-control': 'no-store',
    };
    if (isolated) {
      headers['cross-origin-opener-policy'] = 'same-origin';
      headers['cross-origin-embedder-policy'] = 'require-corp';
    }
    response.writeHead(200, headers).end(body);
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

const url = `http://127.0.0.1:${port}/?frames=${frames}&rom=${encodeURIComponent(rom)}`;
console.log(`DRIVER: chromium ${browser.version()}, isolated ${isolated}, ${url}`);

const started = Date.now();
try {
  await page.goto(url, { waitUntil: 'load', timeout: 60_000 });
  await page.waitForFunction('globalThis.__benchDone === true', null, { timeout: timeoutMs, polling: 500 });
} catch (error) {
  failed = true;
  console.log(`DRIVER: did not finish — ${error.message}`);
}

const measured = lines.filter(line => line.startsWith('MEASURE\t')).length;
console.log(`DRIVER: ${measured} MEASURE line(s), ${((Date.now() - started) / 1000).toFixed(1)} s wall, ${failed ? 'FAILED' : 'complete'}`);

await browser.close();
server.close();
process.exit(failed ? 1 : 0);

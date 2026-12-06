// #170 slice 3 — what a first visit costs, with no browser in the loop.
//
// `du -sh` is not the number: a publish directory carries files a browser never fetches (the
// precompressed siblings, the staticwebassets manifest) and an uncompressed total overstates what a
// CDN sends by 3–6×. This walks the publish directory, counts the files the page's manifest names,
// and compresses each one the way the server will (brotli quality 11, gzip level 9) so the table is
// the payload a first visit actually pays.
//
// Usage: node payload.mjs --dir <publish/wwwroot> [--skip etos256uk.img] [--label interpreter]
//
// One line per file for the ten largest, then a summary line per class. Every figure is printed, so
// the page copies it and never retypes it.

import { readdir, readFile, stat } from 'node:fs/promises';
import { join, extname, basename } from 'node:path';
import { brotliCompressSync, gzipSync, constants } from 'node:zlib';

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
const label = options.label ?? basename(root ?? 'publish');
if (!root) {
  console.error('payload: --dir <publish/wwwroot> is required');
  process.exit(2);
}

// Files the server never sends as their own response: the SDK emits brotli/gzip siblings for static
// hosting, but a CDN compresses on the fly, so counting both would double the payload.
const derived = /\.(br|gz)$/;
const notFetched = new Set(['web.config', 'WasmBoot.staticwebassets.endpoints.json']);

const files = [];
async function walk(directory) {
  for (const entry of await readdir(directory, { withFileTypes: true })) {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      await walk(path);
    } else if (!derived.test(entry.name) && !notFetched.has(entry.name)) {
      files.push(path);
    }
  }
}
await walk(root);

const rows = [];
for (const path of files) {
  const body = await readFile(path);
  const brotli = brotliCompressSync(body, {
    params: {
      [constants.BROTLI_PARAM_QUALITY]: 11,
      [constants.BROTLI_PARAM_SIZE_HINT]: body.length,
    },
  }).length;
  const gzip = gzipSync(body, { level: 9 }).length;
  rows.push({
    name: path.slice(root.length + 1),
    raw: body.length,
    brotli,
    gzip,
    ext: extname(path),
  });
}

rows.sort((a, b) => b.raw - a.raw);

const sum = key => rows.reduce((total, row) => total + row[key], 0);
const classOf = row => {
  if (row.name.endsWith('.wasm') && row.name.includes('dotnet.native')) return 'runtime (dotnet.native.wasm)';
  if (row.name.endsWith('.wasm')) return 'managed code (webcil)';
  if (row.name.endsWith('.js')) return 'javascript (dotnet.js, dotnet.native.js, dotnet.runtime.js)';
  if (row.name.endsWith('.img')) return 'app data (the ROM image)';
  return 'page (html, manifests)';
};

const classes = new Map();
for (const row of rows) {
  const name = classOf(row);
  const entry = classes.get(name) ?? { raw: 0, brotli: 0, gzip: 0, files: 0 };
  entry.raw += row.raw;
  entry.brotli += row.brotli;
  entry.gzip += row.gzip;
  entry.files++;
  classes.set(name, entry);
}

const line = (name, raw, brotli, gzip, files) =>
  console.log(`PAYLOAD\t${label}\t${name}\t${raw}\t${brotli}\t${gzip}\t${files}`);

console.log(`PAYLOAD: ${label}, ${rows.length} fetched files under ${root}`);
console.log('PAYLOAD: the ten largest, raw / brotli-11 / gzip-9');
for (const row of rows.slice(0, 10)) {
  console.log(`  ${String(row.raw).padStart(9)} ${String(row.brotli).padStart(9)} ${String(row.gzip).padStart(9)}  ${row.name}`);
}

for (const [name, entry] of classes) {
  line(name, entry.raw, entry.brotli, entry.gzip, entry.files);
}
line('TOTAL', sum('raw'), sum('brotli'), sum('gzip'), rows.length);
line('brotli-ratio', sum('brotli') / sum('raw'), 0, 0, 0);

const wasm = rows.filter(row => row.name.endsWith('.wasm'));
const native = rows.find(row => row.name.includes('dotnet.native') && row.name.endsWith('.wasm'));
console.log(`PAYLOAD: ${label} .wasm total ${sum('raw') ? wasm.reduce((t, r) => t + r.raw, 0) : 0} raw, ` +
  `${wasm.reduce((t, r) => t + r.brotli, 0)} brotli; dotnet.native.wasm alone ${native?.raw ?? 0} raw / ${native?.brotli ?? 0} brotli`);

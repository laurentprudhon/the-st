// #170's page: fetch the image, start the runtime, hand the machine its inputs, run the loop.
//
// The ROM is fetched as an array (the runner's `bench.rom` import) rather than through
// `System.Net.Http`, so the publish carries no HTTP stack the machine does not use. The query string
// carries the run's shape, because the same page serves both lowerings and every re-take.

import { dotnet } from './_framework/dotnet.js';

const moduleStarted = globalThis.performance.now();

const query = new URLSearchParams(globalThis.location.search);
const romUrl = query.get('rom') ?? 'etos256uk.img';
const frames = Number(query.get('frames') ?? 1400);
const deskstart = Number(query.get('deskstart') ?? 0x00e2b394);
const observer = query.get('observer') ?? 'on';

console.log(`BENCH: page loaded — image ${romUrl}, frames ${frames}, deskstart 0x${deskstart.toString(16)}`);

const response = await fetch(romUrl);
if (!response.ok) {
  throw new Error(`${romUrl}: HTTP ${response.status}`);
}

const rom = new Uint8Array(await response.arrayBuffer());
console.log(`BENCH: image ${rom.length} bytes`);

const { setModuleImports, getAssemblyExports, getConfig } = await dotnet.create();

setModuleImports('main.js', {
  bench: {
    rom: () => rom,
    frames: () => frames,
    deskstart: () => deskstart,
    now: () => globalThis.performance.now(),
    observer: () => observer,
  },
});

const config = getConfig();
const exports = await getAssemblyExports(config.mainAssemblyName);

// JSExport nests by namespace in .NET 11: the runner is TheST.WasmBoot.Bench.Run.
const bench = exports.Bench ?? exports.TheST?.WasmBoot?.Bench;
if (!bench) {
  console.log(`BENCH: no exports — ${JSON.stringify(Object.keys(exports))} / ${JSON.stringify(Object.keys(exports.TheST ?? {}))}`);
  throw new Error('Bench is not exported');
}

// What the browser adds, measured from the page: the fetch of the payload and the start of the
// runtime are not the machine's cost, so they are named as their own facts.
console.log(`MEASURE\tmodule_to_runtime_ms\t${(globalThis.performance.now() - moduleStarted).toFixed(1)}\tms\tn/a\tthe module's own start to the runtime being ready (download + start)`);

const started = globalThis.performance.now();
bench.Run();
console.log(`BENCH: Run returned after ${(globalThis.performance.now() - started).toFixed(1)} ms`);

// Resource Timing: the wire bytes this load transferred (transferSize is headers + compressed body).
const resources = globalThis.performance.getEntriesByType('resource');
console.log(`MEASURE\tpage_transfer_bytes\t${resources.reduce((total, entry) => total + entry.transferSize, 0)}\tbytes\t${resources.length}\tresource timing, this load`);
console.log(`MEASURE\tpage_decoded_bytes\t${resources.reduce((total, entry) => total + entry.decodedBodySize, 0)}\tbytes\t${resources.length}\tresource timing, uncompressed`);
console.log(`MEASURE\tnavigation_to_complete_ms\t${globalThis.performance.now().toFixed(1)}\tms\tn/a\tmodule start to the end of the run, in the page`);

globalThis.__benchDone = true;
console.log('BENCH: complete');

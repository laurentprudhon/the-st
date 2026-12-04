// #170's page: fetch the image, start the runtime, hand the machine its inputs, run the loop.
//
// The ROM is fetched as an array (the runner's `bench.rom` import) rather than through
// `System.Net.Http`, so the publish carries no HTTP stack the machine does not use. The query string
// carries the run's shape, because the same page serves both lowerings and every re-take.

import { dotnet } from './_framework/dotnet.js';

const query = new URLSearchParams(globalThis.location.search);
const romUrl = query.get('rom') ?? 'etos256uk.img';
const frames = Number(query.get('frames') ?? 1400);
const deskstart = Number(query.get('deskstart') ?? 0x00e2b394);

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

const started = globalThis.performance.now();
bench.Run();
console.log(`BENCH: Run returned after ${(globalThis.performance.now() - started).toFixed(1)} ms`);

globalThis.__benchDone = true;
console.log('BENCH: complete');

# The boot-to-desktop in a WebAssembly build — #170

Date: 2026-12-05. Part of [#1](https://github.com/laurentprudhon/the-st/issues/1), ticket
[#170](https://github.com/laurentprudhon/the-st/issues/170). A measurement, not a build: nothing here
promises a WebAssembly target, and ADR 0002's *"WebAssembly leaves the map"* (line 86) stands until
the owner re-cuts it.

Every figure below is labelled **measured** (printed by the runner, by `payload.mjs`, or by a
`stat`) or **derived** (arithmetic on measured figures). The runner and its scripts are
`tools/wasm-boot/`, and every table can be re-taken from them.

---

## 1. The answer

**The same machine runs in a browser, and it is the same machine.** A Debug publish for
`browser-wasm` reaches `frames_to_desktop = 787` and reproduces **both** folds byte for byte —
`78e5823b580f61b6c400d0a893dbe34a63366733fbebcd5f78d37dc7df4a50ab` /
`040b1316f18d9efb458951d28cee69df805c68caba722db0ceb477b5dc05d442` — with the native boot's own
`instructions`, `bus_cycles` and `pops_per_frame`. Not one line of `src/TheST.Machine` changed.

**It does not hold 50 Hz, and the gap is a factor, not a few percent.**

| Release, same 936 measured frames, quiet host (`loadavg` ~1.0) | mean frame | desktop window | ratio to 20 ms | first visit, brotli-11 / raw |
|---|---:|---:|---:|---:|
| native, CoreCLR JIT (`#169`) | **5.60 ms** | **5.87 ms** | 0.28 / 0.29 | nothing (desktop app) |
| WebAssembly, **Mono AOT** | **20.57 ms** | **24.29 ms** | **1.03 / 1.21** | **2.07 MB / 8.99 MB** |
| WebAssembly, Mono **interpreter** | **182.14 ms** | **208.49 ms** | **9.11 / 10.42** | **1.18 MB / 3.78 MB** |

Read from the three alternating passes of §4: AOT **21.102 / 19.997 / 20.622 ms** overall
(mean 20.57) and **24.993 / 23.083 / 24.794 ms** on the desktop (mean 24.29); interpreter
**182.877 / 181.083 / 182.467** and **207.624 / 209.080 / 208.760**.

**What that means, in the units the question was asked in.** AOT is **3.67× the native frame**
overall and **4.14×** on the desktop, executing the same 6 203 510 instructions and the same
14 730 748 bus cycles. The whole-run mean sits exactly on the 20 ms line (0.57 ms over); the desktop
window — the phase a user would actually sit in — is **4.29 ms short**. A 50 Hz browser build is not
one flag away: it needs the machine's per-frame cost cut by a fifth on the desktop, in the AOT
lowering, with no browser feature left to spend.

The interpreter is not a candidate at any budget and is in the table as the evidence that a browser
target needs AOT at all: **182 ms a frame, 32.5× native**.

**The trade, one line each.** AOT ships **1.76× the interpreter's brotli bytes** (2.07 MB against
1.18 MB) and buys **8.85× the speed** — and still lands outside the frame. Compared with what the
project asks a user to download for the native build (nothing, it is a desktop app) the number is
real but not absurd; compared with a typical web page (~2 MB) the interpreter fits and AOT is at the
edge.

**Two levers were tested and refused.** Compiling the AOT bitcode with `-O3` instead of the SDK
default `-Oz` measured no gain (two alternating pairs: 21.934/21.742 against 22.426/22.541 — the
"optimised" build is 0.5 ms *slower*, i.e. host noise). And the harness's per-instruction observer,
which was the obvious suspect for inflating a wasm frame, costs **nothing measurable**: the same AOT
build reads 20.57 ms a frame with it and 20.56 ms without (§6).

---

## 2. The runner, and why its numbers are comparable

`tools/wasm-boot/` is a `browser-wasm` project (`Microsoft.NET.Sdk.WebAssembly`, not Blazor) that
references `src/TheST.Machine` unchanged, plus a page (`wwwroot/`) and a Node driver (`driver.mjs`:
Playwright, a static server on a pinned port, every console line kept).

It copies `BootCommand`'s loop **exactly**, because a frame mean from a different loop is a different
number:

- 1400 frames asked; the loop calls `Engine.Run(frame * Ticks.Frame)` from frame 1;
- frame 1 is excluded from the mean (the warm-up, FINDINGS §23), so `frame_n = 936`;
- the desktop is detected in the **instruction observer** — the first instruction executed inside
  `[_deskstart, _deskstart + 0x20000)` = `[0x00E2B394, 0x00E4B394)` for `etos256uk.img` — and the run
  stops 150 frames later;
- the desktop window's mean starts on the frame *after* the detection, as `BootCommand` accumulates it.

The image is fetched by the page and hash-checked in the runner against the manifest (`3bfdc561…`),
so a wrong or truncated ROM fails loudly instead of measuring a different machine.

**Toolchain (one-time, on a networked host; CI is offline by ADR 0010):**

```bash
dotnet workload install wasm-tools                     # 11.0.100
npm --prefix "$HOME/wasm-tools" install playwright
npx --prefix "$HOME/wasm-tools" playwright install chromium
export PLAYWRIGHT="$HOME/wasm-tools/node_modules/playwright/index.mjs"
export PLAYWRIGHT_BROWSERS_PATH="$HOME/wasm-tools/browsers"

tools/wasm-boot/run.sh Debug                      # the correctness build: the folds
tools/wasm-boot/run.sh Release                    # the interpreter
tools/wasm-boot/run.sh Release -p:WasmAot=true    # Mono AOT
```

The browser, the publish output and the ROM stay out of the tree (`tools/wasm-boot/artifacts/` is
gitignored); the ROM is copied into the publish directory at run time and never committed.

**Three traps that cost this spike time, now in the scripts:**

1. **SDK 11.0.100 stopped setting `SelfContained` for `browser-wasm` projects**
   (dotnet/runtime#137310). Without it the publish dies in `WasmApp.Common.targets` with an empty
   `MicrosoftNetCoreAppRuntimePackDir` — a build error that reads like a broken install. The project
   sets `<SelfContained>true</SelfContained>`.
2. **Two lowerings may not share `obj/`.** Publishing the interpreter and then the AOT build from the
   same tree re-uses the interpreter's assemblies and skips `WasmStripILAfterAOT` silently: the
   webcil kept the interpreter's content hash, and the "AOT" payload was the interpreter's. Each
   publish here starts from a cleaned `obj/`; that is why the AOT webcil is 67 741 bytes brotli
   against the interpreter's 90 592.
3. **`RunAOTCompilation` refuses `-c Debug`** ("AOT is not supported in debug configuration"), so the
   fold check (§3) is necessarily the interpreter's, and AOT's correctness witness is the counters.

---

## 3. The machine is the same machine — the folds (Debug publish)

`digest_sha256` and `stream_sha256` are hashed **incrementally**, over the words exactly as
`DigestArtifacts.WriteWords` writes them (`word.ToString("x16")` + `"\n"`, lowercase hex, UTF-8). A
937-frame Debug run holds 21 790 369 and 19 722 524 words; materialising two 425 MB `StringBuilder`s
in a 32-bit linear memory would measure the browser's heap, not the machine. The run peaked at
~615 MB of RSS at frame 500 and completed in 445 s.

| fact | native Debug (`#169`) | wasm Debug (interpreter) |
|---|---|---|
| `frames_to_desktop` | 787 | **787** |
| `frame_n` | 936 | **936** |
| `instructions` | 6 203 510 | **6 203 510** |
| `bus_cycles` | 14 730 748 | **14 730 748** |
| `pops_per_frame` | 39 077.2 | **39 077.2** |
| `machine_time` | 937.0 frames | **937.0 frames** |
| `digest_sha256` | `78e5823b…4a50ab` | **`78e5823b…4a50ab`** (21 790 369 words) |
| `stream_sha256` | `040b1316…5d442` | **`040b1316…5d442`** (19 722 524 words) |

A different desktop frame with the same folds would have been a runner bug (the observer's window); a
different fold would have been a machine finding, to be bisected to the first differing batch. Neither
happened: the wasm build reproduced the blessed pair on the first run.

**AOT's own witness.** The digest exists only in Debug (ADR 0008 §6), so an AOT build cannot print
it. What it prints is the workload — `frames_to_desktop = 787`, `instructions = 6 203 510`,
`bus_cycles = 14 730 748`, `pops_per_frame = 39 077.2` — the same four figures a **native Release**
boot reads on this tree (`validation-harness boot --frames 1400`, re-read here to be sure the counters
are configuration-independent). The AOT run walks the same machine; only the clock differs.

---

## 4. Frame time (Release, three alternating passes each)

| pass | order | `loadavg` at start | interpreter | AOT |
|---|---|---:|---:|---:|
| 1 | interpreter → AOT | 0.26 | 182.877 / 207.624 | 21.102 / 24.993 |
| 2 | AOT → interpreter | 0.98 | 181.083 / 209.080 | 19.997 / 23.083 |
| 3 | interpreter → AOT | 1.04 | 182.467 / 208.760 | 20.622 / 24.794 |
| **mean** | | | **182.14 / 208.49** | **20.57 / 24.29** |

(each cell is `mean frame / desktop window` in ms, `frame_n = 936`, 150 desktop frames)

**How it was taken.** Each pass is its own browser (nothing carried in a cache), the order alternates
(`interpreter, AOT, AOT, interpreter, …`) because a laptop host drifts within a session, and
`loadavg` is printed beside every pass by `driver.mjs`. `dotnet build-server shutdown` preceded the
series; the `loadavg` of ~1.0 in rows 2–3 is this run's own single-threaded browser, not a foreign
consumer (the process table was read: no other `validation-harness` or build was alive).

**The first series was discarded, and kept as evidence.** It was taken while two other sessions'
Debug boots held the box (`loadavg` 2.2–3.1): interpreter 226.572 / 230.391 / 268.287 and AOT
24.799 / 23.750 / 29.673 — the same binaries, up to 27 % slower, tracking the load average rather
than the code. On this host a browser row is a host observation; the ratio to 20 ms is the claim.

**What the numbers say.** AOT is 3.67× the native frame overall, 4.14× in the desktop window, and the
desktop window is where the gap bites: 20.57 ms is on the line, 24.29 ms is 4.29 ms past it. The
interpreter is 32.5× native and 8.85× AOT — its share of the answer is only that AOT is mandatory.

**Warm-up.** Frame 1 of the AOT run costs 55.7 ms (54.5 and 55.7 in the other two passes); the first
fifty completed frames average 22.67 ms against the ~20.6 ms steady state — a short Tier-0-style
warm-up, not a standing cost. It is excluded by the same rule that excludes it natively (FINDINGS
§23), so the table is comparable with 5.60/5.87. The page's own JS clock around the loop agrees with
the sum of the per-frame Stopwatch pairs to 0.04 % (per pass 1: 936 × 21.102 + 55.7 = 19 807 ms
against `frame_wall_ms` 19 815.6).

---

## 5. The payload — what a first visit costs

Measured with **no browser**: every file the publish emits, brotli quality 11 and gzip level 9
computed per file and summed (`tools/wasm-boot/payload.mjs`). Then the browser's own `transferSize`
from a cold load and a cached reload, with the server sending the SDK's precompressed `.br` siblings
as a static host does.

| class | interpreter raw | interpreter brotli-11 | AOT raw | AOT brotli-11 |
|---|---:|---:|---:|---:|
| `dotnet.native.wasm` (the runtime; **the AOT lowering carries the machine here**) | 1 565 696 | 467 350 | **6 772 526** | **1 478 416** |
| managed code, webcil (8 assemblies) | 1 520 840 | 479 621 | 1 520 840 | **360 163** |
| the ROM image (`etos256uk.img`) | 262 144 | 134 079 | 262 144 | 134 079 |
| JavaScript (`dotnet.js`, `dotnet.native.js`, `dotnet.runtime.js`) | 429 628 | 99 370 | 431 397 | 99 546 |
| page (`index.html`, manifest) | 371 | 174 | 371 | 174 |
| **total, 15 files** | **3 778 679** | **1 180 594** | **8 987 278** | **2 072 378** |
| gzip-9 total | | 1 447 469 | | 2 883 047 |
| **cold visit, `transferSize` sum (14 resources)** | | **1 312 685** | | **2 204 469** |
| **cached reload, `transferSize` sum** | | **0** | | **0** |

The ten largest files (raw / brotli-11 / gzip-9), interpreter:

```
1565696   467350   587738  _framework/dotnet.native.x5mzafm80w.wasm
1091865   348437   425337  _framework/System.Private.CoreLib.m3ryk18jpo.wasm
 326937    90592   115002  _framework/TheST.Machine.2mrn7b4p2x.wasm
 262144   134079   153946  etos256uk.img
 197545    47485    57024  _framework/dotnet.runtime.uyfhwbfd13.js
 187443    39101    46668  _framework/dotnet.native.h7y45qrxgk.js
  41555    11681    13012  _framework/dotnet.js
  34585    13819    16101  _framework/System.Runtime.InteropServices.JavaScript.2z8z77mn5n.wasm
  20249     7934     9338  _framework/System.Security.Cryptography.y0tddeqyta.wasm
  15129     5959     6775  _framework/WasmBoot.3s7nc7g6tu.wasm
```

and AOT:

```
6772526  1478416  2160211  _framework/dotnet.native.vxab7bls9n.wasm
1091865   258435   322159  _framework/System.Private.CoreLib.founxmpysb.wasm
 326937    67741    88806  _framework/TheST.Machine.3x8n8zs0i8.wasm
 262144   134079   153946  etos256uk.img
 197545    47485    57024  _framework/dotnet.runtime.uyfhwbfd13.js
 189216    39271    46902  _framework/dotnet.native.nvm8ezuthe.js
  41551    11687    12997  _framework/dotnet.js
  34585    11400    13195  _framework/System.Runtime.InteropServices.JavaScript.crbsytyfk9.wasm
  20249     5508     6393  _framework/System.Security.Cryptography.cuc6kjln97.wasm
  15129     4766     5459  _framework/WasmBoot.vxp4v9pxbx.wasm
```

**Reading it.**

- **`dotnet.native.wasm` is the AOT download**: 6.77 MB raw, 1.48 MB brotli, **71 % of the AOT total
  compressed** — the machine's compiled code plus the runtime, in one file. In the interpreter it is
  1.57 MB raw / 467 KB brotli, because the code stays as webcil.
- **`WasmStripILAfterAOT` earns its name**: `TheST.Machine`'s webcil drops 90 592 → 67 741 brotli,
  and `System.Private.CoreLib`'s 348 437 → 258 435, while the file sizes stay the same (the IL is
  zeroed, not removed).
- **The cold `transferSize` is the SDK's compression, not this page's** — the server sends the `.br`
  siblings the publish ships, which are 10 % and 6 % looser than brotli-11 on the same files
  (1 312 685 against 1 180 594; 2 204 469 against 2 072 378). A CDN doing brotli-11 on the fly sends
  the smaller number; the table quotes both so neither is mistaken for the other.
- **The ROM counts.** 262 144 bytes raw / 134 079 brotli — a real deployment ships it, so it is in
  the total.
- **Cold and cached differ by the whole payload.** Both lowerings transfer **0 bytes** on a reload
  with a one-year `immutable` cache: the first visit is the cost, the second is free.
- **The managed assemblies ship as webcil**, `.wasm` wrappers around IL — not `.dll`; the
  "managed assemblies" row is that, and `TheST.Machine` alone is 326 937 bytes of it.

---

## 6. The instrument, and what the browser adds

| fact | value | where |
|---|---|---|
| `Stopwatch.Frequency` in the wasm runtime | 1 000 000 000 | printed by the runner |
| clock resolution, `performance.now()` without COOP/COEP | **0.100 ms** | spinning until the reading changes |
| module start → runtime ready (interpreter, cold) | 104.6 ms | the page |
| module start → runtime ready (AOT, cold) | 130.8 ms | the page |
| module start → end of a 937-frame AOT run | 19 815.6 ms | the page (`frame_wall_ms`) |
| module start → end of a 937-frame Debug run (interpreter, with the instruments) | 445 245.6 ms | the page |
| `putImageData` of a 320×200 RGBA buffer | **0.011–0.012 ms** | 200 passes, in the page |
| the harness's per-instruction observer, as a frame cost | **~0.0 ms** | 20.57 ms with it, 20.56 without (2+2 alternating passes) |

- **The clock's clamp is the only caveat.** Chrome quantises `performance.now()` to 0.100 ms without
  cross-origin isolation: 0.5 % of a 20 ms frame, and a per-frame delta list at that granularity is
  noise. The mean over 936 frames is not a sum of clamped deltas, and the JS clock around the whole
  loop (`frame_wall_ms`) agrees with the sum of the Stopwatch pairs to 0.04 % (§4).
- **A presenter is not what stands between AOT and 50 Hz.** A 320×200 RGBA blit costs ~0.012 ms in
  this browser — a thousandth of a frame — and #12 owns the real blit anyway. A canvas is not the
  missing 4.3 ms.
- **The observer is not either.** `?observer=off` drops the harness's callback once the desktop is
  found: AOT reads 20.450 / 20.676 ms (desktop 23.978 / 23.996) against 20.57 (24.29) with it. The
  comparison with the native row stays apples to apples, because `BootCommand` keeps its observer for
  the whole run.
- **`-O3` for the AOT bitcode** (`-p:WasmBitcodeCompileOptimizationFlag=-O3`, verified in the build
  log: "Compiling assembly bitcode files with -O3") is a measured no: 21.934 / 21.742 against
  22.426 / 22.541, desktop 25.109 / 25.753 against 24.899 / 25.416. The SDK's `-Oz` default costs the
  machine nothing measurable, and the build grows the module by 0.6 % (6 809 645 against 6 772 526
  bytes).

---

## 7. What this does not say

- **Not a product decision.** ADR 0002's line 86 still reads "WebAssembly leaves the map". This page
  prices a reopening; it does not perform one.
- **Not a fidelity change.** No `#if WASM`, no browser code, no `System.IO` in the machine (ADR 0016).
  The runner is a harness, like `tools/suspension-bench`.
- **Not the whole host.** No presenter, no input, no audio, no PWA packaging, no download
  optimisation. A blit is priced (§6), not built.
- **Not a browser census.** One browser (Chromium 159.0.8154.6, headless shell), one host
  (12th Gen i7-12700H, WSL2). Firefox's and Safari's wasm tiering are different machines; the ratio
  would need re-taking there.
- **Not an AOT code-quality study.** The obvious suspect for the remaining 3.67× is that
  `SimTask`'s `Box<TStateMachine>.MoveNext()` is a *shared generic* instance, which Mono AOT does not
  compile — it would fall back to the interpreter at run time, on the hot path. That is a hypothesis
  with one supporting fact (the interpreter/AOT gap is far worse than a pure code-size argument
  predicts) and one against it (`-O3` changes nothing, so the AOT'd code is not size-crippled). **It
  is not a measurement**, and it is the first thing a follow-up would price — on the machine side, not
  the browser side.

---

## 8. The ruling this ticket cannot make

Either **WebAssembly rejoins the map** as a dated revision of ADR 0002 line 86 — the number that
justifies it is §1's pair, not an impression of browsers — or **#170 closes `not_planned`** with its
reopening condition written down. The conditions that would change today's answer, in order of size:

1. **A cheaper coroutine lowering under AOT**, i.e. the shared-generic fallback above. It is the only
   candidate in sight that could move 3.67× toward 1×, it is a machine-side design question, and this
   runner prices it in one series.
2. **A different runtime.** Browser CoreCLR (`-p:UseMonoRuntime=false`) is .NET 11's own answer to
   this question; on 11.0.100 with this project shape it **does not link** (`undefined symbol:
   SystemJS_ExecuteTimerCallback`, required by `BrowserHost_*` in
   `Microsoft.NETCore.App.Runtime.browser-wasm` 11.0.0's CoreCLR-WASM bring-up). When it links, §4's
   method prices it in one series.
3. **Nothing else on the browser side.** AOT is the fast lowering, IL stripping is on, SIMD is on,
   `-O3` is a no-op, the clocks are clean and a blit is free. The remaining cost is the machine's.

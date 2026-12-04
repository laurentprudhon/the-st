# Async Performance Optimization Study — Cycle-Accurate STE Simulation on .NET 11

Date: 2026-12-04. Part of [#65](https://github.com/laurentprudhon/the-st/issues/65).
Follow-up tickets: [#166](https://github.com/laurentprudhon/the-st/issues/166) (`BootCommand --ring` bug), [#167](https://github.com/laurentprudhon/the-st/issues/167) (tradeoffs grilling), [#168](https://github.com/laurentprudhon/the-st/issues/168) (`SimTask` + Engine fast paths), [#169](https://github.com/laurentprudhon/the-st/issues/169) (`M68000` depth + device hot-path cleanup).
Baseline commit: `140f21f` (`main`). Verified R&D reference prototype: isolated worktree branch `rd-async-perf`, commit `5a9f8e6` (`main` untouched).

Every figure below is labelled **measured** (from prebuilt Release binaries run in alternating A/B pairs on this host) or **derived** (arithmetic on measured figures).

---

## 1. Executive Summary

Simulating all Atari STE chips simultaneously at clock-cycle resolution via `async`/`await` coroutines cost **11.17 ms/frame overall** and **11.90 ms/frame on desktop** on `main` (`140f21f`, `.NET 11.0.100`, `Features=runtime-async=on`), allocating **11.00 MB/frame** across ~62,674 chip wakes/frame. While under the 20 ms real-time frame budget today, that left tight margin for upcoming Blitter (`#164`/`#165`), DMA Sound (`#158`–`#161`), and Avalonia host rendering.

By profiling every wake and allocation and testing 6 distinct optimization families — while **preserving `async`/`await` readability and 100% cycle-accurate fidelity** — we achieved:

| Build (Release, 6 alternating A/B pairs, `boot --frames 1400`, `frame_n=936`) | Overall mean | Desktop mean | Alloc / frame | GC / frame | Speedup |
|---|---:|---:|---:|---:|---:|
| **`main` (`140f21f`, .NET 11 Runtime Async)** | **11.17 ms** | **11.90 ms** | **11.00 MB** | 0.16 ms | 1.00× |
| **`rd-async-perf` (`5a9f8e6`, stock `BootCommand`)** | **6.85 ms** | **6.69 ms** | **0.41 MB** | 0.01 ms | **1.63× overall (−4.32 ms, 6/6)** / **1.78× desktop (−5.20 ms, 6/6)** |
| **`main` + `BootCommand --ring` fix** *(true baseline emulator cost)* | **10.04 ms** | **11.10 ms** | **10.56 MB** | 0.14 ms | 1.00× *(true emulator)* |
| **`rd-async-perf` + `BootCommand --ring` fix** *(true optimized emulator cost)* | **5.45 ms** | **5.55 ms** | **0.00 MB** | **0.00 ms** | **1.84× overall (−4.59 ms, 6/6)** / **2.00× desktop (−5.55 ms, 6/6)** |

At **5.45 ms/frame** (and **5.55 ms/frame on desktop**) with **0.00 MB/frame** allocated and **0.00 ms** GC, the emulator runs at **3.7× real-time** with **~14.5 ms of headroom** per 20 ms frame.

**Zero fidelity degradation (all verified on `rd-async-perf` `5a9f8e6`):**
- **Debug 1400-frame boot folds:** `digest_sha256 = 78e5823b580f61b6c400d0a893dbe34a63366733fbebcd5f78d37dc7df4a50ab`, `stream_sha256 = 040b1316f18d9efb458951d28cee69df805c68caba722db0ceb477b5dc05d442`, `frames_to_desktop = 787`, `instructions = 6,203,510`, `bus_cycles = 14,730,748`, `pops_per_frame = 39,077.2` — **100% byte-identical to `main`**.
- **MAME 68000 corpus (Debug):** **317,500 / 317,500 passed, 0 failed, 100.0% exact clocks**.
- **Chip witnesses & gates:** `check-scu-trace` (4,035,452 wakes, `feae75a3…`), `check-mfp-trace` (129,801 wakes, `fe64fec2…`), `check-video`, `check-disk`, `check-fdc`, `check-controllers`, `check-acia`, `check-sound`, `G1/G2` synthetic determinism, `G9` typing (`dir` → `20/64,17/69,13/72`), `cpu-surface` (0 divergences), and Release `Digest`/`ASSERTION` symbol scan (0 hits) all pass.

---

## 2. Environment & Measurement Discipline

| Item | Value |
|---|---|
| Host CPU | 12th Gen Intel Core i7-12700H (20 logical cores, WSL2 Linux x64) |
| Runtime / SDK | `.NET 11.0.100` (`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`) |
| Build flags | `dotnet build -c Release` (`Optimize=true`, Tiered PGO enabled, `Features=runtime-async=on` on `main`) |
| Workload | `validation-harness boot --frames 1400` (runs 937 frames: 1 warmup + `frame_n=936` measured, desktop reached at frame 787, 150 desktop frames) |
| A/B protocol | Prebuild each variant once, copy output trees aside, run 6 alternating pairs (`AB, BA, AB, BA, AB, BA`) with no builds between runs, recording `loadavg` beside every run |
| Stopwatch calibration | Measured null-bracket pair cost on this host: **17.69 ns** (`Stopwatch.Frequency = 1,000,000,000 Hz`), subtracted from all per-chip bracket timings |

---

## 3. Phase 1 — Where Frame Time & Allocations Go on `main` (`140f21f`)

### 3.1 Per-Chip & Engine Attribution (`main` `140f21f`, Release)

Measured with calibrated per-chip `Stopwatch` brackets and `GC.GetAllocatedBytesForCurrentThread()` (closes to within `0.15 ms` of uninstrumented wall time and `0.01 MB` of total allocation):

| Component | Wakes / frame | Net ms / frame | ns / wake | Own alloc / frame | Breakdown / Observations |
|---|---:|---:|---:|---:|---|
| **CPU (`M68000`)** | 20,093.9 *(desk: 23,134)* | **6.72 ms** *(desk: 7.65)* | 334.6 ns | **8.00 MB** *(+1.37 MB SCU Resumes)* | 15,721 `Cycle` + 4,271 `ClocksAsync` + 101 `STOP`; **417 B/suspend**; includes `1.65 ms` / `0.41 MB` from `BootCommand --ring` bug |
| **SystemControlUnit** | 36,877.8 *(desk: 42,951)* | **4.05 ms** *(desk: 4.64)* | 109.7 ns | **0.00 MB** *(+1.60 MB other Resumes)* | 17,977 bus/wire + 18,901 date wakes |
| **Video** | 3,994.0 | **0.74 ms** | 184.6 ns | 0.00 MB | 3,994 group deliveries |
| **TimersAndEvents** | 1,253.4 | **0.22 ms** | 177.4 ns | 0.00 MB | `MFPCS` + `DE` + timer expiries |
| **Controllers (IKBD)** | 454.6 | **0.10 ms** | 221.8 ns | 0.00 MB | 454 matrix column scans |
| **Disk / Floppy / ACIAs** | < 1 | **0.004 ms** | — | 0.00 MB | Idle during EmuTOS boot |
| **Engine dispatch & scans** | 23,256 instants | **1.29 ms** | — | *(2.98 MB `Resume` @ 80 B)* | `NextInstant` 0.29 ms + `DrainInstant` 9-chip scan 0.40 ms + PQ/loop 0.60 ms |

### 3.2 Four Root Causes Identified

1. **Runtime Async suspension overhead at both shallow and deep call stacks:**
   - **Shallow loops (Depth 1 — `SCU`, `Video`, `Timers`, `Controllers` = 42,580 wakes/frame):** Under `.NET 11` Runtime Async, awaiting a custom struct awaiter (`ICriticalNotifyCompletion`) costs **45.3 ns/suspend** (vs **22.1 ns** for a custom zero-box `[AsyncMethodBuilder]`).
   - **Deep stacks (Depth 5–9 — `M68000` = 20,094 wakes/frame):** Stack sampling (1-in-20,000 wakes) showed `M68000` routinely suspends **5 to 9 async frames deep** (`Run → ExecuteAsync → MoveAsync → MoveScriptAsync → ReadLongSourceAsync → ReadLongEaAsync → FetchAsync → Cycle`, `RefillAsync → RefillFromAsync → ReadProgramAsync → Cycle`, etc.). Every nested frame allocates a fresh Runtime Async `Continuation` object on the heap on every suspension (**~417 B/wake = 8.00 MB/frame**; **164.5 ns** at Depth 6).
2. **`Resume` object inflation (+67% in Release):** `#132` added `WakeReason Reason` unconditionally to `Engine.Resume` even though `WakeDispatch` is `#if DEBUG`, growing `Resume` from 48 B to **80 B** in Release (**2.98 MB/frame** across 39,077 resumes/frame).
3. **Avoidable Engine scheduling work:**
   - `NextInstant()` and `DrainInstant()` linearly scanned all **9 chips twice per instant** (418,608 chip checks/frame = **0.69 ms/frame**).
   - Queue-depth instrumentation over **21,790,369 instants** revealed: `q0 = 21,759,287 (99.9%)`, `q1 = 31,082 (0.1%)`, `q2+ = 0 (0.0%)`. Virtually all 39,077 wire-fired `Resume`s/frame are **same-instant FIFO entries** that were unnecessarily pushed through `PriorityQueue<Entry, Key>`.
   - `WaitForAwaiter` was an **88-byte** 4-channel struct even though 98% of awaits wait on 0 or 1 channel; `M68000.ClocksAsync` subscribed to `Wires.Answer` 4,271×/frame unnecessarily; `SCU.Run()` evaluated `NextEvent()` twice per wake; `AppendRecordAndFire` looked up each channel table twice (`Log(channel)` + `SubscribersFor(channel)`).
4. **Hidden Release harness bug in `tools/validation-harness/BootCommand.cs:263` (`#166`):**
   - When `SimTask` + Engine pooling cut allocations from `11.00 MB/f → 0.41 MB/f`, per-chip allocation profiling localized **100.0% of the remaining 0.412 MB/f** (`21.5 B/wake`) to `CPU` wakes (`0.000 MB/f` on every other chip).
   - Root cause: `BootCommand.cs:263` unconditionally executed `ring.Enqueue($"{instant} {pc:x6} {opcode:x4}")` on all **6,203,510 instructions** even when `--ring` (`ringAtEnd`) was `false` — costing **1.65 ms/frame overall**, **1.47 ms/frame desktop**, and **0.41 MB/frame** in Release G8 runs.

---

## 4. Phase 2 — Coroutine Mechanism Microbenchmark

Standalone Release microbenchmark (`.NET 11.0.100`, 200k warmup, 2M measured suspend+resume ops, `Stopwatch.Frequency = 1 GHz`):

| Coroutine Mechanism | Depth 1 | Depth 3 | Depth 6 | Alloc / suspend (D1 / D3 / D6) | Verdict |
|---|---:|---:|---:|---|---|
| **Synchronous calls (no coroutine, floor)** | — | — | 6.3 ns | 0 / 0 / 0 B | Reference floor |
| **.NET 11 Runtime Async** (`ValueTask` + struct awaiter, `main`) | 45.3 ns | 124.9 ns | 164.5 ns | 0 / 162 / 352 B | Baseline |
| **.NET 11 Runtime Async + reusable `IValueTaskSource`** | 66.5 ns | — | 212.6 ns | 0 / — / 344 B | **Rejected** (slower at every depth, still allocates deep frames) |
| **Custom `SimTask` (`[AsyncMethodBuilder]`, zero-box `ISimAwaiter`, pooled `Box<T>`)** | **22.1 ns** | **74.3 ns** | **127.2 ns** | **0 / 0 / 0 B** | **Adopted** (2.05× faster at D1, 1.29× faster at D6, 0 B alloc) |
| **Flattened 1-frame `SimTask`** *(ceiling of a Roslyn coroutine-splicing Source Generator)* | 22.1 ns | **24.1 ns** | **24.1 ns** | **0 / 0 / 0 B** | **Deferred** (ceiling < 0.75 ms on top of `rd-async-perf`) |
| **Dedicated Spin-Thread Stackful Coroutine** *(cross-core volatile handoff)* | ~156 ns | ~156 ns | **156.1 ns** | **0 / 0 / 0 B** | **Rejected** (7× slower at D1, slower even at D6, burns cores) |

**Other runtime options evaluated:**
- **User-mode raw stack-swapping fibers (`swapcontext` / Boost.Context / assembly):** Unsafe and unsupported on CoreCLR. The GC stack walker, safe points, and EH unwind tables assume one stack per managed OS thread (Microsoft shelved .NET 8 Green Threads for the same architectural reason).
- **NativeAOT (`PublishAot`):** Not testable offline on this host (no `Microsoft.DotNet.ILCompiler` packages in local NuGet cache). In steady-state tight loops, CoreCLR Tiered PGO generally matches or beats static NativeAOT without PGO profiles; NativeAOT's main benefit would be removing the ~0.15 s cold-start Tier-0 warmup (see §5.3).

---

## 5. Phase 3 — Full-Emulator A/B Experiment Ladder

### 5.1 Summary of All Experiments (`boot --frames 1400`, `frame_n=936`, 6 alternating pairs unless noted)

| Experiment | What Changed | Overall Δ vs `main` | Desktop Δ vs `main` | Alloc / frame | GC / frame | Folds & MAME |
|---|---|---:|---:|---:|---:|:---:|
| **Exp A — Engine only** | Cached `_minDateInstant` + dense `_datedList`, inline 1-sub `SubscriberSet`, `#if DEBUG WakeReason`, pooled `Resume`, `[AggressiveInlining]` `Log(Channel)` | **−0.20 ms** (6/6) | −0.26 ms (4/6) | 11.00 → **8.13 MB** | 0.14 ms | Identical |
| **Exp B2 — Hybrid `SimTask`** | `SimTask` on device chips only (`SCU`/`Video`/`Timers`/`Controllers`), Runtime Async kept on `M68000` | **−1.12 ms** (6/6) | **−1.28 ms** (6/6) | 11.00 → 11.48 MB *(adapter)* | 0.16 ms | Identical |
| **Exp B1 — `SimTask` all chips (`[ThreadStatic]` pool)** | `ValueTask` → `SimTask` (`ISimContinuation`, zero `Action`, `[ThreadStatic]` pool), stock Engine | **−1.82 ms** (6/6) | **−2.27 ms** (6/6) | 11.00 → **3.40 MB** | 0.04 ms | Identical |
| **Exp A+B1 (`SimTask` TLS + Engine)** | Combine Exp A + Exp B1 (121 `Box<T>` instances allocated once over 58.7M wakes = 0.00 MB/f machine!) | **−2.44 ms** (6/6) *(9.44 ms)* | **−3.07 ms** (6/6) *(9.65 ms)* | 11.00 → **0.41 MB** | 0.01 ms | Identical |
| **Exp B3 — Remove `[ThreadStatic]`** | Plain `static` pool/slot in `SimTask` (removes Linux x64 TLS helper on every suspend/resume) | **+0.41 ms more** vs A+B1 (6/6) *(8.58 ms)* | **+0.37 ms more** (5/6) | 0.41 MB | 0.01 ms | Identical |
| **Exp C — CPU depth + `WaitUntil` + SCU** | Split `Cycle` into `BeginCycle`/`EndCycle`; non-async `ExecuteAsync`/`Move`/`Line6`; `WaitUntil` for `ClocksAsync`; 32 B `WaitForOneAwaiter`; `SCU.NextEvent()` once/wake | **−3.96 ms** (6/6) *(7.57 ms)* | **−4.73 ms** (6/6) *(7.54 ms)* | 0.41 MB | 0.01 ms | Identical |
| **Exp D — Final (`rd-async-perf` `5a9f8e6`)** | Exp C + **same-instant FIFO ring** + `SubscriberSet` on `ValueLog` + non-async `Line0/4/5/9/B/D/E` tail dispatchers + cached `ValueLog`s + `SimNode.Version` | **−4.32 ms** (6/6) *(**6.85 ms**)* | **−5.20 ms** (6/6) *(**6.69 ms**)* | 0.41 MB *(0.00 machine)* | 0.01 ms | Identical + **317.5k MAME** |
| **Exp C vs Exp C + `--ring` fix** *(4 pairs)* | Guard `BootCommand.cs:263` behind `if (ringAtEnd)` | **−1.65 ms** (4/4) *(7.48 → 5.83 ms)* | **−1.47 ms** (4/4) | 0.41 → **0.00 MB** | 0.01 → **0.00 ms** | Identical |
| **`base` + `--ring` vs Exp D + `--ring`** *(true emulator-only, 6 pairs)* | Apples-to-apples machine comparison without harness `--ring` bug | **−4.59 ms** (6/6) *(10.04 → **5.45 ms**)* | **−5.55 ms** (6/6) *(11.10 → **5.55 ms**)* | 10.56 → **0.00 MB** | 0.14 → **0.00 ms** | Identical |

### 5.2 Raw Alternating A/B Pair Data (Headline Runs)

**Run 1 — `main` (`140f21f`) vs `rd-async-perf` (`5a9f8e6`), stock `BootCommand` (6 pairs):**

| Pair | Order | `main` mean / desk | `5a9f8e6` mean / desk | Δ overall | Δ desktop | Alloc (A → B) | Load |
|---|---|---:|---:|---:|---:|---|---:|
| 1 | AB | 11.51 / 12.20 ms | 6.87 / 6.64 ms | +4.64 ms | +5.56 ms | 11.00 → 0.42 MB | 0.80 / 0.91 |
| 2 | BA | 11.02 / 11.60 ms | 6.90 / 6.90 ms | +4.12 ms | +4.70 ms | 11.00 → 0.41 MB | 0.93 / 0.92 |
| 3 | AB | 11.09 / 12.19 ms | 6.73 / 6.66 ms | +4.36 ms | +5.53 ms | 11.00 → 0.41 MB | 0.94 / 0.95 |
| 4 | BA | 10.86 / 11.62 ms | 6.68 / 6.63 ms | +4.18 ms | +4.99 ms | 11.00 → 0.41 MB | 1.03 / 0.95 |
| 5 | AB | 11.21 / 11.88 ms | 7.05 / 6.57 ms | +4.16 ms | +5.31 ms | 10.99 → 0.42 MB | 1.03 / 1.03 |
| 6 | BA | 11.34 / 11.89 ms | 6.86 / 6.76 ms | +4.48 ms | +5.13 ms | 11.00 → 0.42 MB | 1.08 / 1.10 |
| **Mean** | **6/6** | **11.17 / 11.90 ms** | **6.85 / 6.69 ms** | **+4.32 ms** | **+5.20 ms** | **11.00 → 0.41 MB** | — |

**Run 2 — `base-noring` vs `exp-d-noring`, true emulator-only (`--ring` guarded on both, 6 pairs):**

| Pair | Order | `base-noring` mean / desk | `exp-d-noring` mean / desk | Δ overall | Δ desktop | Alloc (A → B) | Load |
|---|---|---:|---:|---:|---:|---|---:|
| 1 | AB | 10.18 / 11.03 ms | 5.52 / 5.67 ms | +4.66 ms | +5.36 ms | 10.57 → 0.00 MB | 0.63 / 0.66 |
| 2 | BA | 9.93 / 11.09 ms | 5.39 / 5.56 ms | +4.54 ms | +5.53 ms | 10.56 → 0.00 MB | 0.81 / 0.77 |
| 3 | AB | 10.05 / 11.09 ms | 5.43 / 5.47 ms | +4.62 ms | +5.62 ms | 10.56 → 0.00 MB | 0.84 / 0.85 |
| 4 | BA | 10.00 / 11.20 ms | 5.41 / 5.51 ms | +4.59 ms | +5.69 ms | 10.56 → 0.00 MB | 0.88 / 0.86 |
| 5 | AB | 9.90 / 10.97 ms | 5.43 / 5.48 ms | +4.47 ms | +5.49 ms | 10.56 → 0.00 MB | 0.90 / 0.91 |
| 6 | BA | 10.15 / 11.22 ms | 5.50 / 5.63 ms | +4.65 ms | +5.59 ms | 10.56 → 0.00 MB | 0.93 / 0.92 |
| **Mean** | **6/6** | **10.04 / 11.10 ms** | **5.45 / 5.55 ms** | **+4.59 ms** | **+5.55 ms** | **10.56 → 0.00 MB** | — |

### 5.3 Cold-Start Warmup Tradeoff (`--frames 60`, `n=59` frames, 4 alternating pairs)

Measuring only the first 60 frames (both with `--ring` guarded):
- `base-noring`: **16.12 ms/frame** (alloc `12.52 MB/f`, `pops = 42,698.5`)
- `exp-d-noring`: **14.70 ms/frame** (**−1.42 ms**, 4/4, alloc `0.00 MB/f`)

**Why the early delta is smaller (−1.42 ms vs −4.59 ms steady state):** Under `SimTask`, Roslyn generates ~121 distinct state-machine struct types (`Box<TStateMachine>.MoveNext()`) across `M68000.Scripts.cs` and the device chips. During the first ~0.8 s (frames 1–50), CoreCLR Tier-0 → Tier-1 JIT compilation of those newly hit state machines adds ~0.15 s one-time warmup. Once compiled, steady-state frame time drops cleanly to **5.45 ms/frame**.

---

## 6. Phase 4 — Where the Remaining 5.45 ms Goes

Measured per-chip net timings on `exp-d-prof` (`--ring` guarded, calibrated `17.69 ns` bracket subtracted):

| Component | `main` (net, w/o `--ring`) | `rd-async-perf` (w/o `--ring`) | Reduction | Remaining Cost Breakdown |
|---|---:|---:|---:|---|
| **CPU (`M68000`)** | 5.07 ms (252.3 ns/w) | **2.55 ms** (126.7 ns/w) | **−50%** | ~1.30 ms actual 68000 decode/ALU/bus work + ~1.20 ms nested `SimTask` frames (depth ~3–4) |
| **SystemControlUnit** | 4.05 ms (109.7 ns/w) | **1.90 ms** (51.4 ns/w) | **−53%** | ~0.81 ms `SimTask` Depth-1 floor (`22.1 ns/w`) + ~1.08 ms beam/bus/RAM work |
| **Video** | 0.74 ms (184.6 ns/w) | **0.42 ms** (104.6 ns/w) | **−43%** | 4-plane pixel decode & palette rotation + 0.09 ms Depth-1 floor |
| **TimersAndEvents** | 0.22 ms (177.4 ns/w) | **0.09 ms** (71.0 ns/w) | **−59%** | Near floor |
| **Controllers (IKBD)** | 0.10 ms (221.8 ns/w) | **0.07 ms** (146.0 ns/w) | **−30%** | Matrix column scan |
| **Engine residual** | 1.29 ms | **0.43 ms** | **−67%** | ~6.8 ns per wake across 62,674 wakes/frame |
| **Total** | **10.04 ms** | **5.45 ms** | **−45.7%** | **0.00 MB/frame allocated, 0.00 ms GC** |

**Derived ceiling of a Roslyn Coroutine-Flattening Source Generator:**
- `SystemControlUnit` is already Depth 1 (51.4 ns/wake = 22.1 ns coroutine floor + 29.3 ns real hardware work).
- `M68000` spends ~1.20 ms (~60 ns/wake) on remaining nested `SimTask` frames (depth ~3–4). Flattening all of `M68000.Scripts.cs` to Depth 1 (`22.1 ns/wake`) could save at most `(60 − 22) ns × 20,094 wakes` ≈ **0.75 ms/frame** (`5.45 → ~4.7 ms`), at high compiler/debugging complexity.

---

## 7. Phase 5 — Tradeoffs & Decision Matrix (Ticket `#167`)

| # | Decision | Recommended Option | Alternative | Measurable Delta | Readability / Design Impact |
|---|---|---|---|---|---|
| **1** | Coroutine lowering | **Adopt `SimTask` on all chips** | Hybrid (`SimTask` devices + Runtime Async CPU) or keep Runtime Async | **−1.82 ms** vs Runtime Async (−0.70 ms + −7.6 MB over Hybrid) | **Positive:** chips stay standard `async`/`await` (`async SimTask`); `SimTask.cs` (287 LOC) is a clean educational artefact; drops dependency on preview `runtime-async=on`. Tradeoff: ~0.15 s cold-start JIT warmup. |
| **2** | `SimTask` pool scope | **Decide: `static` vs `[ThreadStatic]`** | Plain `static` (single machine/process) vs `[ThreadStatic]` (parallel tests) | **0.41 ms/frame** (`5.45` vs `5.86 ms`) | Identical readability; pure single-threaded assumption vs multi-thread test isolation tradeoff. |
| **3** | `M68000` depth reduction | **`BeginCycle`/`EndCycle` + non-async tail dispatchers + `WaitUntil`** | Tail dispatchers + `WaitUntil` only (keep `async Cycle`) | **~−1.5 ms/frame** (vs ~−0.8 ms without `BeginCycle`/`EndCycle`) | **Clear:** 3-phase bus cycle (`BeginCycle → await WaitFor → EndCycle`) is explicit; `M68000.Scripts.cs` body stays intact. Critical invariant: preserve exact predicate order in `Line0/4/5/9/B/D` (especially `ADDX`/`SUBX` before `AluLong`!). |
| **4** | Deeper levers & G8 budget | **Defer Roslyn Source Generator; reject Stackful Fibers** | Build Source Generator for last ~0.75 ms | ≤ 0.75 ms ceiling (SG); **regression** (fibers) | Keeps debugging and educational clarity intact; 14.5 ms headroom remains for Blitter + DMA Sound + UI. |

### Pitfalls Caught During Prototyping (Must Be Preserved When Landing)
1. **`SimNode.Version` for polled `SimTask` handles (`CpuTestsCommand` / MAME corpus):** Because `SimTask` is a `readonly struct` wrapping a pooled `SimNode`, external callers that store `SimTask step = StepAsync(cpu); engine.Run(...);` and later check `step.IsCompleted` see a stale non-null `_node` unless `SimNode.Version` is incremented when `Box<T>` returns to the freelist and `IsCompleted` checks `_node is null || _node.Version != _version`. Without this 4-line check, all 317,500 MAME tests execute to 100.0% exact clocks yet report `stalled`!
2. **Exact predicate order in `M68000.Instructions.cs` tail dispatchers:** Hoisting `IsScriptedAluLong(op)` above `Line9`/`LineD` routes `ADDX.l` (`0xD180`) and `SUBX.l` (`0x9180`) into `AluLongAsync` instead of `ExchangeLongAsync`, moving the Debug boot digest immediately (`78e5823b → 7af9867e`). Always keep each `LineXAsync` dispatcher's checks in exact original order.
3. **`BootCommand --ring` separation:** Never mix harness changes into machine perf A/B pairs; land `#166` as its own commit so machine A/B series stay apples-to-apples.

---

## 8. Phase 6 — Complete Code Before/After Diffs

Every diff below is taken verbatim from `git diff 140f21f..5a9f8e6` on the verified `rd-async-perf` worktree (except Change 1, which is the standalone 1-line `BootCommand.cs` fix for `#166`).

### Change 1 (`#166`) — Harness `BootCommand.cs` `--ring` guard (−1.65 ms, −0.41 MB/frame)

```diff
diff --git a/tools/validation-harness/BootCommand.cs b/tools/validation-harness/BootCommand.cs
--- a/tools/validation-harness/BootCommand.cs
+++ b/tools/validation-harness/BootCommand.cs
@@ -260,10 +260,13 @@ static class BootCommand
         {
             instructions++;
-            ring.Enqueue($"{instant} {pc:x6} {opcode:x4}");
-            while (ring.Count > 40)
+            if (ringAtEnd)
             {
-                ring.Dequeue();
+                ring.Enqueue($"{instant} {pc:x6} {opcode:x4}");
+                while (ring.Count > 40)
+                {
+                    ring.Dequeue();
+                }
             }
             if (trace is not null)
             {
```

### Change 2 (`#168`) — New File `src/TheST.Machine/SimTask.cs` (287 LOC, zero-allocation `[AsyncMethodBuilder]`)

```csharp
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace TheST.Machine;

/// <summary>
/// A zero-allocation, single-threaded deterministic coroutine continuation.
/// Replaces <see cref="Action"/> inside <see cref="Engine"/> so no delegate is ever allocated.
/// </summary>
public interface ISimContinuation
{
    void MoveNext();
}

/// <summary>Adapter allowing external <c>async ValueTask</c> test chips to await the same awaiters.</summary>
internal sealed class ActionContinuation(Action action) : ISimContinuation
{
    public void MoveNext() => action();
}

/// <summary>Awaiter interface used by <see cref="SimTaskBuilder"/> with zero struct boxing.</summary>
public interface ISimAwaiter : ICriticalNotifyCompletion
{
    void Register(ISimContinuation continuation);
}

internal static class SimResultSlot<T>
{
    public static T Value = default!;
}

public abstract class SimNode : ISimContinuation
{
    public ISimContinuation? Parent;
    public bool Done;
    public int Version;
    public abstract void MoveNext();
}

[AsyncMethodBuilder(typeof(SimTaskBuilder))]
public readonly struct SimTask : ISimAwaiter
{
    internal readonly SimNode? _node;
    readonly int _version;

    internal SimTask(SimNode? node)
    {
        _node = node;
        _version = node is null ? 0 : node.Version;
    }

    public SimTask GetAwaiter() => this;

    public bool IsCompleted => _node is null || _node.Version != _version;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void GetResult() { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Register(ISimContinuation continuation) => _node!.Parent = continuation;

    public void OnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);

    public void UnsafeOnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);
}

[AsyncMethodBuilder(typeof(SimTaskBuilder<>))]
public readonly struct SimTask<T> : ISimAwaiter
{
    internal readonly SimNode? _node;
    readonly int _version;
    readonly T _result;

    internal SimTask(T result)
    {
        _node = null;
        _version = 0;
        _result = result;
    }

    internal SimTask(SimNode node)
    {
        _node = node;
        _version = node.Version;
        _result = default!;
    }

    public SimTask<T> GetAwaiter() => this;

    public bool IsCompleted => _node is null || _node.Version != _version;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T GetResult() => _node is null ? _result : SimResultSlot<T>.Value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Register(ISimContinuation continuation) => _node!.Parent = continuation;

    public void OnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);

    public void UnsafeOnCompleted(Action continuation) => _node!.Parent = new ActionContinuation(continuation);
}

public struct SimTaskBuilder
{
    SimNode? _node;

    public static SimTaskBuilder Create() => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Start<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
        => stateMachine.MoveNext();

    public void SetStateMachine(IAsyncStateMachine stateMachine) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetResult()
    {
        if (_node is not null)
        {
            _node.Done = true;
        }
    }

    public void SetException(Exception exception) => ExceptionDispatchInfo.Capture(exception).Throw();

    public SimTask Task => new(_node);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    SimNode EnsureBox<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
    {
        if (_node is null)
        {
            var box = Box<TStateMachine>.Rent();
            _node = box;
            box.StateMachine = stateMachine;
        }

        return _node;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    sealed class Box<T> : SimNode where T : IAsyncStateMachine
    {
            static Box<T>? s_free;

        Box<T>? _nextFree;
        public T StateMachine = default!;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Box<T> Rent()
        {
            Box<T>? b = s_free;
            if (b is not null)
            {
                s_free = b._nextFree;
                b._nextFree = null;
                return b;
            }

            return new Box<T>();
        }

        public override void MoveNext()
        {
            StateMachine.MoveNext();
            if (Done)
            {
                Done = false;
                Version++;
                ISimContinuation? parent = Parent;
                Parent = null;
                _nextFree = s_free;
                s_free = this;
                parent?.MoveNext();
            }
        }
    }
}

public struct SimTaskBuilder<TResult>
{
    SimNode? _node;
    TResult _result;

    public static SimTaskBuilder<TResult> Create() => default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Start<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
        => stateMachine.MoveNext();

    public void SetStateMachine(IAsyncStateMachine stateMachine) { }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetResult(TResult result)
    {
        if (_node is not null)
        {
            SimResultSlot<TResult>.Value = result;
            _node.Done = true;
        }
        else
        {
            _result = result;
        }
    }

    public void SetException(Exception exception) => ExceptionDispatchInfo.Capture(exception).Throw();

    public SimTask<TResult> Task => _node is not null ? new(_node) : new(_result);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    SimNode EnsureBox<TStateMachine>(ref TStateMachine stateMachine)
        where TStateMachine : IAsyncStateMachine
    {
        if (_node is null)
        {
            var box = Box<TStateMachine>.Rent();
            _node = box;
            box.StateMachine = stateMachine;
        }

        return _node;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
        where TAwaiter : ISimAwaiter
        where TStateMachine : IAsyncStateMachine
        => awaiter.Register(EnsureBox(ref stateMachine));

    sealed class Box<T> : SimNode where T : IAsyncStateMachine
    {
            static Box<T>? s_free;

        Box<T>? _nextFree;
        public T StateMachine = default!;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Box<T> Rent()
        {
            Box<T>? b = s_free;
            if (b is not null)
            {
                s_free = b._nextFree;
                b._nextFree = null;
                return b;
            }

            return new Box<T>();
        }

        public override void MoveNext()
        {
            StateMachine.MoveNext();
            if (Done)
            {
                Done = false;
                Version++;
                ISimContinuation? parent = Parent;
                Parent = null;
                _nextFree = s_free;
                s_free = this;
                parent?.MoveNext();
            }
        }
    }
}
```

### Change 3 (`#168`) — `Engine.cs`, `Engine.Debug.cs`, `ValueLog.cs`, `ValueLog.Debug.cs`

Includes: cached `_minDateInstant` + dense `_datedList`, same-instant FIFO ring (`_imm`), `ValueLog.Subscribers` direct slot, single-subscriber inline `SubscriberSet`, intrusive `Resume` freelist + `#if DEBUG WakeReason`, and `[AggressiveInlining]` wire fast-path on `Log(Channel)`.

```diff
diff --git a/src/TheST.Machine/Engine.Debug.cs b/src/TheST.Machine/Engine.Debug.cs
index e6c9e2c..a03d74e 100644
--- a/src/TheST.Machine/Engine.Debug.cs
+++ b/src/TheST.Machine/Engine.Debug.cs
@@ -361,7 +361,7 @@ public sealed partial class Engine
 
         foreach (SubscriberSet set in SubscriberSets())
         {
-            foreach (Subscriber subscriber in set.Pending)
+            foreach (Subscriber subscriber in set.AllPending())
             {
                 if (subscriber.Token == subscriber.Chip.WakeToken)
                 {
@@ -423,7 +423,7 @@ public sealed partial class Engine
 
         foreach (SubscriberSet set in SubscriberSets())
         {
-            foreach (Subscriber subscriber in set.Pending)
+            foreach (Subscriber subscriber in set.AllPending())
             {
                 if (ReferenceEquals(subscriber.Chip, chip))
                 {
diff --git a/src/TheST.Machine/Engine.cs b/src/TheST.Machine/Engine.cs
index 03876ca..60b3f1b 100644
--- a/src/TheST.Machine/Engine.cs
+++ b/src/TheST.Machine/Engine.cs
@@ -110,14 +110,36 @@ public sealed partial class Engine
     public void Add(Chip chip) => _chips.Add(chip);
 
     /// <summary>The append-only log of a wire or of a chip's internal register. Created on first use.</summary>
+    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
     public ValueLog Log(Channel channel)
     {
         if (channel.Kind == ChannelKind.Wire)
         {
-            EnsureSlots(ref _wireLogs, channel.Id);
-            return _wireLogs[channel.Id] ??= NewLog(channel);
+            ValueLog?[] table = _wireLogs;
+            int id = channel.Id;
+            if ((uint)id < (uint)table.Length)
+            {
+                ValueLog? existing = table[id];
+                if (existing is not null)
+                {
+                    return existing;
+                }
+            }
+
+            return LogWireSlow(channel);
         }
 
+        return LogInternal(channel);
+    }
+
+    ValueLog LogWireSlow(Channel channel)
+    {
+        EnsureSlots(ref _wireLogs, channel.Id);
+        return _wireLogs[channel.Id] ??= NewLog(channel);
+    }
+
+    ValueLog LogInternal(Channel channel)
+    {
         EnsureSlots(ref _internalLogs, channel.Id);
         return _internalLogs[channel.Id] ??= NewLog(channel);
     }
@@ -206,21 +228,36 @@ public sealed partial class Engine
     /// </summary>
     long NextInstant()
     {
-        long next = _queue.TryPeek(out _, out Key head) ? head.Instant : long.MaxValue;
+        long next = _queue.Count > 0 && _queue.TryPeek(out _, out Key head) ? head.Instant : long.MaxValue;
         if (_datedChips == 0)
         {
             return next;
         }
 
-        foreach (Chip chip in _chips)
+        if (_minDateDirty)
+        {
+            RecomputeMinDate();
+        }
+
+        return _minDateInstant < next ? _minDateInstant : next;
+    }
+
+    void RecomputeMinDate()
+    {
+        long min = long.MaxValue;
+        Chip[] dated = _datedList;
+        int count = _datedChips;
+        for (int i = 0; i < count; i++)
         {
-            if (chip.HasDate && chip.DateInstant < next)
+            long d = dated[i].DateInstant;
+            if (d < min)
             {
-                next = chip.DateInstant;
+                min = d;
             }
         }
 
-        return next;
+        _minDateInstant = min;
+        _minDateDirty = false;
     }
 
     /// <summary>
@@ -233,46 +270,92 @@ public sealed partial class Engine
         int due = 0;
         if (_datedChips > 0)
         {
-            foreach (Chip chip in _chips)
+            if (_minDateDirty)
             {
-                if (chip.HasDate && chip.DateInstant == t)
-                {
-                    if (due == _dueChips.Length)
-                    {
-                        Array.Resize(ref _dueChips, _dueChips.Length * 2);
-                    }
+                RecomputeMinDate();
+            }
 
-                    // insertion sort by the arrival number: at most a handful of chips, and the dates
-                    // that share an instant are rare enough that this is cheaper than any structure
-                    int at = due++;
-                    while (at > 0 && _dueChips[at - 1].DateSeq > chip.DateSeq)
+            if (_minDateInstant <= t)
+            {
+                Chip[] dated = _datedList;
+                int count = _datedChips;
+                for (int i = 0; i < count; i++)
+                {
+                    Chip chip = dated[i];
+                    if (chip.DateInstant == t)
                     {
-                        _dueChips[at] = _dueChips[at - 1];
-                        at--;
+                        if (due == _dueChips.Length)
+                        {
+                            Array.Resize(ref _dueChips, _dueChips.Length * 2);
+                        }
+
+                        // insertion sort by the arrival number: at most a handful of chips, and the dates
+                        // that share an instant are rare enough that this is cheaper than any structure
+                        int at = due++;
+                        while (at > 0 && _dueChips[at - 1].DateSeq > chip.DateSeq)
+                        {
+                            _dueChips[at] = _dueChips[at - 1];
+                            at--;
+                        }
+
+                        _dueChips[at] = chip;
                     }
-
-                    _dueChips[at] = chip;
                 }
             }
         }
 
+        _draining = true;
         int next = 0;
         while (true)
         {
-            bool queued = _queue.TryPeek(out Entry? entry, out Key key) && key.Instant == t;
+            bool imm = _immCount > 0;
             bool dated = next < due;
-            if (!queued && !dated)
+            Key key = default;
+            bool queued = _queue.Count > 0 && _queue.TryPeek(out _, out key) && key.Instant == t;
+
+            if (!imm && !dated && !queued)
             {
+                _draining = false;
                 return;
             }
 
-            if (dated && (!queued || _dueChips[next].DateSeq < key.Seq))
+            // Pick smallest Seq among the (at most 3) ready sources at instant t
+            long bestSeq = long.MaxValue;
+            int pick = 0; // 1 = dated, 2 = imm, 3 = queued
+
+            if (dated)
             {
-                ExecuteDate(_dueChips[next++], t);
-                continue;
+                bestSeq = _dueChips[next].DateSeq;
+                pick = 1;
+            }
+
+            if (imm)
+            {
+                long immSeq = _imm[_immHead].Seq;
+                if (immSeq < bestSeq)
+                {
+                    bestSeq = immSeq;
+                    pick = 2;
+                }
+            }
+
+            if (queued && key.Seq < bestSeq)
+            {
+                pick = 3;
             }
 
-            Execute(_queue.Dequeue(), t);
+            if (pick == 2)
+            {
+                ExecuteImmediate(t);
+            }
+            else if (pick == 1)
+            {
+                ExecuteDate(_dueChips[next++], t);
+            }
+            else
+            {
+                Execute(_queue.Dequeue(), t);
+            }
         }
     }
 
@@ -280,30 +363,74 @@ public sealed partial class Engine
     // thousands of batches a frame and a fresh array per batch would be garbage in the hot loop.
     Chip[] _dueChips = new Chip[8];
 
-    // How many chips hold a date of their own. Kept incrementally: NextInstant's whole cost control is
-    // "scan only when this is non-zero".
+    // Dense list of ONLY the chips currently holding a date (typically 2-3 vs all 9 chips),
+    // plus cached minimum date so NextInstant() is O(1) and DrainInstant() skips date scans when t < _minDateInstant.
+    Chip[] _datedList = new Chip[16];
     int _datedChips;
+    long _minDateInstant = long.MaxValue;
+    bool _minDateDirty;
 
     /// <summary>
     /// Holds a chip's date instead of enqueuing it (#40). The arrival number is drawn now, at arm time,
     /// so the date's place among same-instant entries is the one it would have had as a queue entry.
     /// </summary>
-    void HoldDate(Chip chip, long instant, Action continuation)
+    void HoldDate(Chip chip, long instant, ISimContinuation continuation)
     {
         if (!chip.HasDate)
         {
-            _datedChips++;
+            if (_datedChips == _datedList.Length)
+            {
+                Array.Resize(ref _datedList, _datedList.Length * 2);
+            }
+
+            chip.DatedSlot = _datedChips;
+            _datedList[_datedChips++] = chip;
+        }
+        else if (chip.DateInstant == _minDateInstant && instant > _minDateInstant)
+        {
+            _minDateDirty = true;
         }
 
         chip.HoldDate(instant, _arrival++, continuation);
+        if (instant < _minDateInstant)
+        {
+            _minDateInstant = instant;
+        }
+    }
+
+    void RemoveDatedSlot(Chip chip, long oldInstant)
+    {
+        int slot = chip.DatedSlot;
+        int last = --_datedChips;
+        if (slot != last)
+        {
+            Chip moved = _datedList[last];
+            _datedList[slot] = moved;
+            moved.DatedSlot = slot;
+        }
+
+        _datedList[last] = null!;
+        chip.DatedSlot = -1;
+
+        if (_datedChips == 0)
+        {
+            _minDateInstant = long.MaxValue;
+            _minDateDirty = false;
+        }
+        else if (oldInstant == _minDateInstant)
+        {
+            _minDateDirty = true;
+        }
     }
 
     /// <summary>Drops a chip's held date because another wake resumed it first — the losing arm, never enqueued.</summary>
     void DropDate(Chip chip)
     {
-        if (chip.DropDate())
+        if (chip.HasDate)
         {
-            _datedChips--;
+            long oldInstant = chip.DateInstant;
+            chip.DropDate();
+            RemoveDatedSlot(chip, oldInstant);
         }
     }
 
@@ -319,13 +446,14 @@ public sealed partial class Engine
             return;
         }
 
-        _datedChips--;
-        Action continuation = chip.TakeDate();
+        long oldInstant = chip.DateInstant;
+        ISimContinuation continuation = chip.TakeDate();
+        RemoveDatedSlot(chip, oldInstant);
         chip.Disarm();
         chip.Clock = t;
         WakeDispatch(chip, WakeReason.AtDate);
         BeforeResume(chip);
-        continuation();
+        continuation.MoveNext();
         AfterResume(chip);
     }
 
@@ -358,7 +486,7 @@ public sealed partial class Engine
     /// <c>await WriteAndWait(t, …)</c>: the record is appended and the writer resumes at <paramref name="t"/>,
     /// behind whatever that record — and that instant — set running (ADR 0008 §2).
     /// </summary>
-    internal void SuspendForWriteAndWait(Chip chip, long t, Channel channel, ushort mask, ushort value, Action continuation)
+    internal void SuspendForWriteAndWait(Chip chip, long t, Channel channel, ushort mask, ushort value, ISimContinuation continuation)
     {
         OnWriteAndWait(chip, t);
         OnWireWrite(chip, t);
@@ -369,7 +497,7 @@ public sealed partial class Engine
         if (t <= MachineTime)
         {
             AppendRecordAndFire(t, channel, chip.Id, mask, value);
-            Enqueue(new Resume(chip, continuation, t, token, WakeReason.OnOwnWrite(channel)));
+            EnqueueResume(chip, continuation, t, token, WakeReason.OnOwnWrite(channel));
         }
         else
         {
@@ -383,7 +511,7 @@ public sealed partial class Engine
     /// <c>await ReadAt(t, …)</c> — a dated read the chip computed for itself. The date stays in the chip
     /// (#40); a date already reached is the same-instant resume <see cref="WaitForEither"/> would give.
     /// </summary>
-    internal void SuspendForReadAt(Chip chip, long t, Action continuation)
+    internal void SuspendForReadAt(Chip chip, long t, ISimContinuation continuation)
     {
         OnRead(chip, t);
 
@@ -392,7 +520,7 @@ public sealed partial class Engine
 
         if (t <= MachineTime)
         {
-            Enqueue(new Resume(chip, continuation, MachineTime, token, WakeReason.AtDate));
+            EnqueueResume(chip, continuation, MachineTime, token, WakeReason.AtDate);
             return;
         }
 
@@ -403,24 +531,18 @@ public sealed partial class Engine
     /// <c>await ReadNext(from, …)</c> — a subscription. Registration order is firing order; the
     /// round-trip through the wire is the crossing (ADR 0006), never a handshake.
     /// </summary>
-    internal void Subscribe(Chip chip, Channel channel, long from, Action continuation)
+    internal void Subscribe(Chip chip, Channel channel, long from, ISimContinuation continuation)
         => Subscribe(chip, channel, from, continuation, long.MinValue);
 
-    internal void Subscribe(Chip chip, Channel channel, long from, Action continuation, long afterSeq)
+    internal void Subscribe(Chip chip, Channel channel, long from, ISimContinuation continuation, long afterSeq)
     {
         OnRead(chip, from);
 
         long token = chip.Arm();
         Subscriptions++;
 
-        List<Subscriber> subscribers = SubscribersOf(channel).Pending;
-        int index = 0;
-        while (index < subscribers.Count && subscribers[index].From <= from)
-        {
-            index++;   // equal instants keep registration order
-        }
-
-        subscribers.Insert(index, new Subscriber(from, chip, continuation, token, afterSeq));
+        SubscriberSet set = SubscribersOf(channel);
+        set.InsertOrdered(new Subscriber(from, chip, continuation, token, afterSeq));
     }
 
     /// <summary>
@@ -428,9 +550,42 @@ public sealed partial class Engine
     /// wakes are armed under one continuation; the first to fire resumes the chip and the other is
     /// dropped as stale. This is the shape that lets a chip with a counter also answer a wire.
     /// </summary>
-    internal void WaitForEither(Chip chip, long instant, Channel channel, long afterSeq, Action continuation)
-        => WaitForEither(chip, instant, channel, afterSeq, default, long.MinValue, default, long.MinValue,
-            default, long.MinValue, continuation);
+    internal void WaitForOne(Chip chip, long instant, Channel channel, long afterSeq, ISimContinuation continuation)
+    {
+        if (instant <= MachineTime)
+        {
+            EnqueueResume(chip, continuation, MachineTime, chip.WakeToken, WakeReason.AtDate);
+            return;
+        }
+
+        OnRead(chip, instant);
+
+        if (instant != long.MaxValue)
+        {
+            chip.Arm();
+            ReadSuspensions++;
+            HoldDate(chip, instant, continuation);
+        }
+
+        AddSubscriber(chip, channel, afterSeq, continuation);
+    }
+
+    internal void WaitUntil(Chip chip, long instant, ISimContinuation continuation)
+    {
+        if (instant <= MachineTime)
+        {
+            EnqueueResume(chip, continuation, MachineTime, chip.WakeToken, WakeReason.AtDate);
+            return;
+        }
+
+        OnRead(chip, instant);
+        chip.Arm();
+        ReadSuspensions++;
+        HoldDate(chip, instant, continuation);
+    }
+
+    internal void WaitForEither(Chip chip, long instant, Channel channel, long afterSeq, ISimContinuation continuation)
+        => WaitForOne(chip, instant, channel, afterSeq, continuation);
 
     /// <summary>
     /// The same awaiter with **three further** event inputs (a <see cref="Channel"/> id of 0 is an absent
@@ -450,12 +605,12 @@ public sealed partial class Engine
         long thirdSeq,
         Channel fourth,
         long fourthSeq,
-        Action continuation)
+        ISimContinuation continuation)
     {
         if (instant <= MachineTime)
         {
             // a date already reached: resolve on the stack, no wake at all
-            Enqueue(new Resume(chip, continuation, MachineTime, chip.WakeToken, WakeReason.AtDate));
+            EnqueueResume(chip, continuation, MachineTime, chip.WakeToken, WakeReason.AtDate);
             return;
         }
 
@@ -495,28 +650,13 @@ public sealed partial class Engine
     /// the chip and every other arm of the same token goes stale (<see cref="Chip.Armed"/> counts them
     /// all, which is assertion 2's cheap side).
     /// </summary>
-    void AddSubscriber(Chip chip, Channel channel, long afterSeq, Action continuation)
+    void AddSubscriber(Chip chip, Channel channel, long afterSeq, ISimContinuation continuation)
     {
         long token = chip.Arm();
         Subscriptions++;
 
-        List<Subscriber> subscribers = SubscribersOf(channel).Pending;
-
-        // A chip holds at most one pending subscription per (wire, cursor): re-arming the same
-        // afterSeq — what a chip woken by something else does on every resume — replaces the entry
-        // instead of appending a second one. Left to append, a chip woken n times between two records
-        // of a wire leaves n dead entries behind, and the next record tears them out one RemoveAt and
-        // one stale wake at a time (#50: 16 dead `DE` entries a record, 6 400 a frame, on 400 records).
-        for (int index = 0; index < subscribers.Count; index++)
-        {
-            if (subscribers[index].AfterSeq == afterSeq && ReferenceEquals(subscribers[index].Chip, chip))
-            {
-                subscribers[index] = new Subscriber(chip.Clock, chip, continuation, token, afterSeq);
-                return;
-            }
-        }
-
-        subscribers.Add(new Subscriber(chip.Clock, chip, continuation, token, afterSeq));
+        SubscriberSet set = SubscribersOf(channel);
+        set.AddOrReplace(new Subscriber(chip.Clock, chip, continuation, token, afterSeq));
     }
 
     /// <summary>
@@ -537,6 +677,114 @@ public sealed partial class Engine
         AppendRecord(instant, log, chip.Id, 0xFFFF, value);
     }
 
+    struct ImmediateResume
+    {
+        public Chip Chip;
+        public ISimContinuation Continuation;
+        public long Token;
+        public long Seq;
+#if DEBUG
+        public WakeReason Reason;
+#endif
+    }
+
+    ImmediateResume[] _imm = new ImmediateResume[16];
+    int _immHead;
+    int _immTail;
+    int _immCount;
+    bool _draining;
+
+    void ExecuteImmediate(long t)
+    {
+        Pops++;
+        ref ImmediateResume slot = ref _imm[_immHead];
+        Chip chip = slot.Chip;
+        ISimContinuation cont = slot.Continuation;
+        long token = slot.Token;
+#if DEBUG
+        WakeReason reason = slot.Reason;
+#endif
+        slot.Chip = null!;
+        slot.Continuation = null!;
+        _immHead = (_immHead + 1) & (_imm.Length - 1);
+        _immCount--;
+
+        if (token != chip.WakeToken)
+        {
+            StaleWakes++;
+            return;
+        }
+
+        DropDate(chip);
+        chip.Disarm();
+        chip.Clock = t;
+#if DEBUG
+        WakeDispatch(chip, reason);
+#endif
+        BeforeResume(chip);
+        cont.MoveNext();
+        AfterResume(chip);
+    }
+
+    void GrowImmediate()
+    {
+        int oldLen = _imm.Length;
+        var grown = new ImmediateResume[oldLen * 2];
+        for (int i = 0; i < _immCount; i++)
+        {
+            grown[i] = _imm[(_immHead + i) & (oldLen - 1)];
+        }
+        _imm = grown;
+        _immHead = 0;
+        _immTail = _immCount;
+    }
+
+    Resume? _freeResume;
+
+    void EnqueueResume(Chip chip, ISimContinuation continuation, long instant, long token, WakeReason reason)
+    {
+        if (_draining && instant == MachineTime)
+        {
+            if (_immCount == _imm.Length)
+            {
+                GrowImmediate();
+            }
+
+            ref ImmediateResume slot = ref _imm[_immTail];
+            slot.Chip = chip;
+            slot.Continuation = continuation;
+            slot.Token = token;
+            slot.Seq = _arrival++;
+#if DEBUG
+            slot.Reason = reason;
+#endif
+            _immTail = (_immTail + 1) & (_imm.Length - 1);
+            _immCount++;
+            return;
+        }
+
+        Resume? r = _freeResume;
+        if (r is not null)
+        {
+            _freeResume = r.NextFree;
+            r.NextFree = null;
+            r.Reset(chip, continuation, instant, token, reason);
+        }
+        else
+        {
+            r = new Resume(chip, continuation, instant, token, reason);
+        }
+
+        _queue.Enqueue(r, new Key(instant, _arrival++));
+    }
+
+    void ReturnResume(Resume resume)
+    {
+        resume.ClearRefs();
+        resume.NextFree = _freeResume;
+        _freeResume = resume;
+    }
+
     void Execute(Entry entry, long t)
     {
         Pops++;
@@ -544,7 +792,15 @@ public sealed partial class Engine
         switch (entry)
         {
             case Resume resume:
-                if (resume.Token != resume.Chip.WakeToken)
+                Chip chip = resume.Chip;
+                ISimContinuation cont = resume.Continuation;
+                long token = resume.Token;
+#if DEBUG
+                WakeReason reason = resume.Reason;
+#endif
+                ReturnResume(resume);
+
+                if (token != chip.WakeToken)
                 {
                     StaleWakes++;
                     return;   // another wake already resumed this chip
@@ -552,23 +808,25 @@ public sealed partial class Engine
 
                 // a wire fire owns the chip: its held date is dropped here, never enqueued (#40), so
                 // this is the moment the losing arm costs nothing at all
-                DropDate(resume.Chip);
+                DropDate(chip);
 
                 // A Resume sets the chip's clock to the instant it resumes at, before the chip runs: it
                 // can then neither read nor write an earlier instant (assertion 7).
-                resume.Chip.Disarm();
-                resume.Chip.Clock = t;
-                WakeDispatch(resume.Chip, resume.Reason);
-                BeforeResume(resume.Chip);
-                resume.Continuation();
-                AfterResume(resume.Chip);
+                chip.Disarm();
+                chip.Clock = t;
+#if DEBUG
+                WakeDispatch(chip, reason);
+#endif
+                BeforeResume(chip);
+                cont.MoveNext();
+                AfterResume(chip);
                 break;
 
             case ApplyWrite apply:
                 AppendRecordAndFire(t, apply.Channel, apply.Driver, apply.Mask, apply.Value);
                 if (apply.Waiter is { } waiter && apply.WaiterContinuation is { } continuation)
                 {
-                    Enqueue(new Resume(waiter, continuation, t, apply.WaiterToken, WakeReason.OnOwnWrite(apply.Channel)));
+                    EnqueueResume(waiter, continuation, t, apply.WaiterToken, WakeReason.OnOwnWrite(apply.Channel));
                 }
 
                 break;
@@ -581,15 +839,36 @@ public sealed partial class Engine
     /// already seen — which is what makes two records at one instant, and a re-armed wake at the same
     /// instant, unambiguous.
     /// </summary>
-    void FireSubscriptions(Channel channel, long t, long seq)
+    void FireSubscriptionsSet(SubscriberSet set, Channel channel, long t, long seq)
     {
-        SubscriberSet? set = SubscribersFor(channel);
-        if (set is null)
+
+        // Fast path: 0 or 1 subscriber (99.9% of wires — no List indexing, no RemoveAt shift)
+        if (set.HasSingle)
+        {
+            Subscriber subscriber = set.Single;
+            if (subscriber.From <= t && subscriber.AfterSeq < seq)
+            {
+                set.HasSingle = false;
+                set.Single = default;
+                if (subscriber.Token == subscriber.Chip.WakeToken)
+                {
+                    EnqueueResume(subscriber.Chip, subscriber.Continuation, t, subscriber.Token, WakeReason.OnWire(channel, seq));
+                }
+                else
+                {
+                    StaleWakes++;
+                }
+            }
+
+            return;
+        }
+
+        List<Subscriber>? subscribers = set.Extra;
+        if (subscribers is null || subscribers.Count == 0)
         {
             return;
         }
 
-        List<Subscriber> subscribers = set.Pending;
         for (int index = 0; index < subscribers.Count;)
         {
             Subscriber subscriber = subscribers[index];
@@ -602,7 +881,7 @@ public sealed partial class Engine
             subscribers.RemoveAt(index);
             if (subscriber.Token == subscriber.Chip.WakeToken)
             {
-                Enqueue(new Resume(subscriber.Chip, subscriber.Continuation, t, subscriber.Token, WakeReason.OnWire(channel, seq)));
+                EnqueueResume(subscriber.Chip, subscriber.Continuation, t, subscriber.Token, WakeReason.OnWire(channel, seq));
             }
             else
             {
@@ -613,9 +892,15 @@ public sealed partial class Engine
 
     void AppendRecordAndFire(long instant, Channel channel, int driver, ushort mask, ushort value)
     {
-        long seq = _recordSeq;
-        AppendRecord(instant, channel, driver, mask, value);
-        FireSubscriptions(channel, instant, seq);
+        long seq = _recordSeq++;
+        var record = new Record(instant, seq, channel, driver, mask, value);
+        ValueLog log = Log(channel);
+        log.Append(record);
+        AfterRecordAppended(record);
+        if (log.Subscribers is SubscriberSet set)
+        {
+            FireSubscriptionsSet(set, channel, instant, seq);
+        }
     }
 
     void AppendRecord(long instant, Channel channel, int driver, ushort mask, ushort value)
@@ -634,26 +919,28 @@ public sealed partial class Engine
     /// A channel's pending subscribers, or <c>null</c> when it has never had one — which is the fire
     /// path's whole test, and the common answer: a record's channel usually has one subscriber or none.
     /// </summary>
-    SubscriberSet? SubscribersFor(Channel channel)
+    SubscriberSet SubscribersOf(Channel channel)
     {
-        if (channel.Kind == ChannelKind.Wire)
+        ValueLog log = Log(channel);
+        if (log.Subscribers is SubscriberSet cached)
         {
-            return channel.Id < _wireSubscribers.Length ? _wireSubscribers[channel.Id] : null;
+            return cached;
         }
 
-        return channel.Id < _internalSubscribers.Length ? _internalSubscribers[channel.Id] : null;
-    }
-
-    SubscriberSet SubscribersOf(Channel channel)
-    {
+        SubscriberSet created;
         if (channel.Kind == ChannelKind.Wire)
         {
             EnsureSlots(ref _wireSubscribers, channel.Id);
-            return _wireSubscribers[channel.Id] ??= new SubscriberSet(channel);
+            created = _wireSubscribers[channel.Id] ??= new SubscriberSet(channel);
+        }
+        else
+        {
+            EnsureSlots(ref _internalSubscribers, channel.Id);
+            created = _internalSubscribers[channel.Id] ??= new SubscriberSet(channel);
         }
 
-        EnsureSlots(ref _internalSubscribers, channel.Id);
-        return _internalSubscribers[channel.Id] ??= new SubscriberSet(channel);
+        log.Subscribers = created;
+        return created;
     }
 
     /// <summary>Every channel that has ever held a subscriber — for the assertions, which walk them all.</summary>
@@ -695,17 +982,49 @@ public sealed partial class Engine
     // ---- The queue: two entry kinds, keyed (instant, seq) and nothing else -------------------
     abstract class Entry(long instant)
     {
-        public long Instant { get; } = instant;
+        public long Instant { get; protected set; } = instant;
     }
 
-    sealed class Resume(Chip chip, Action continuation, long instant, long token, WakeReason reason) : Entry(instant)
+    sealed class Resume : Entry
     {
-        public Chip Chip { get; } = chip;
-        public Action Continuation { get; } = continuation;
-        public long Token { get; } = token;
-
+        public Chip Chip;
+        public ISimContinuation Continuation;
+        public long Token;
+        public Resume? NextFree;
+#if DEBUG
         /// <summary>Why this resume fires — the witness's one fact the chip cannot observe (#132).</summary>
-        public WakeReason Reason { get; } = reason;
+        public WakeReason Reason;
+#endif
+        public Resume(Chip chip, ISimContinuation continuation, long instant, long token, WakeReason reason) : base(instant)
+        {
+            Chip = chip;
+            Continuation = continuation;
+            Token = token;
+#if DEBUG
+            Reason = reason;
+#else
+            _ = reason;
+#endif
+        }
+
+        public void Reset(Chip chip, ISimContinuation continuation, long instant, long token, WakeReason reason)
+        {
+            Instant = instant;
+            Chip = chip;
+            Continuation = continuation;
+            Token = token;
+#if DEBUG
+            Reason = reason;
+#else
+            _ = reason;
+#endif
+        }
+
+        public void ClearRefs()
+        {
+            Chip = null!;
+            Continuation = null!;
+        }
     }
 
     sealed class ApplyWrite(
@@ -714,7 +1033,7 @@ public sealed partial class Engine
         ushort mask,
         ushort value,
         Chip? waiter,
-        Action? waiterContinuation,
+        ISimContinuation? waiterContinuation,
         long instant,
         long waiterToken) : Entry(instant)
     {
@@ -723,7 +1042,7 @@ public sealed partial class Engine
         public ushort Mask { get; } = mask;
         public ushort Value { get; } = value;
         public Chip? Waiter { get; } = waiter;
-        public Action? WaiterContinuation { get; } = waiterContinuation;
+        public ISimContinuation? WaiterContinuation { get; } = waiterContinuation;
         public long WaiterToken { get; } = waiterToken;
     }
 
@@ -741,9 +1060,89 @@ public sealed partial class Engine
     sealed class SubscriberSet(Channel channel)
     {
         public Channel Channel { get; } = channel;
+        public bool HasSingle;
+        public Subscriber Single;
+        public List<Subscriber>? Extra;
+
+        public void AddOrReplace(in Subscriber sub)
+        {
+            if (HasSingle)
+            {
+                if (Single.AfterSeq == sub.AfterSeq && ReferenceEquals(Single.Chip, sub.Chip))
+                {
+                    Single = sub;
+                    return;
+                }
+
+                // Promote to list (rare: ≥2 subscribers on one wire)
+                Extra ??= new List<Subscriber>(4);
+                Extra.Add(Single);
+                HasSingle = false;
+                Single = default;
+                Extra.Add(sub);
+                return;
+            }
+
+            if (Extra is null || Extra.Count == 0)
+            {
+                HasSingle = true;
+                Single = sub;
+                return;
+            }
 
-        public List<Subscriber> Pending { get; } = [];
+            for (int index = 0; index < Extra.Count; index++)
+            {
+                if (Extra[index].AfterSeq == sub.AfterSeq && ReferenceEquals(Extra[index].Chip, sub.Chip))
+                {
+                    Extra[index] = sub;
+                    return;
+                }
+            }
+
+            Extra.Add(sub);
+        }
+
+        public void InsertOrdered(in Subscriber sub)
+        {
+            if (!HasSingle && (Extra is null || Extra.Count == 0))
+            {
+                HasSingle = true;
+                Single = sub;
+                return;
+            }
+
+            Extra ??= new List<Subscriber>(4);
+            if (HasSingle)
+            {
+                Extra.Add(Single);
+                HasSingle = false;
+                Single = default;
+            }
+
+            int index = 0;
+            while (index < Extra.Count && Extra[index].From <= sub.From)
+            {
+                index++;
+            }
+
+            Extra.Insert(index, sub);
+        }
+
+        public IEnumerable<Subscriber> AllPending()
+        {
+            if (HasSingle)
+            {
+                yield return Single;
+            }
+            else if (Extra is not null)
+            {
+                foreach (Subscriber s in Extra)
+                {
+                    yield return s;
+                }
+            }
+        }
     }
 
-    readonly record struct Subscriber(long From, Chip Chip, Action Continuation, long Token, long AfterSeq);
+    readonly record struct Subscriber(long From, Chip Chip, ISimContinuation Continuation, long Token, long AfterSeq);
 }
diff --git a/src/TheST.Machine/ValueLog.Debug.cs b/src/TheST.Machine/ValueLog.Debug.cs
index a8b2042..f79afa5 100644
--- a/src/TheST.Machine/ValueLog.Debug.cs
+++ b/src/TheST.Machine/ValueLog.Debug.cs
@@ -59,7 +59,7 @@ public sealed partial class ValueLog
         Log(new InvalidOperationException($"ASSERTION 8 failed — {Channel.Name}: {detail} (#43 rule 3; design/scheduler.md §4)"));
 
     // A chip's coroutine is launched fire-and-forget (`_ = Run()`), so an exception thrown inside it is
-    // captured in a ValueTask nobody observes and the machine simply stops doing work — a stall, not a
+    // captured in a SimTask nobody observes and the machine simply stops doing work — a stall, not a
     // failure. Printing before throwing makes a window violation visible in the harness log.
     static InvalidOperationException Log(InvalidOperationException failure)
     {
diff --git a/src/TheST.Machine/ValueLog.cs b/src/TheST.Machine/ValueLog.cs
index 916416b..188daf8 100644
--- a/src/TheST.Machine/ValueLog.cs
+++ b/src/TheST.Machine/ValueLog.cs
@@ -59,6 +59,9 @@ public sealed partial class ValueLog
 
     public Channel Channel { get; }
 
+    /// <summary>Engine's subscriber set for this channel, cached directly on the log to avoid a second table lookup.</summary>
+    internal object? Subscribers;
+
     /// <summary>
     /// True for a log the machine owns, false for a probe a test builds for itself. A verifying log
     /// refuses (in a debug build) to answer from an instant it no longer holds: the answer would be
```

### Change 4 (`#168`) — `src/TheST.Machine/Chip.cs`

Includes: `DatedSlot`, `ISimContinuation` date continuation, 32-byte `WaitForOneAwaiter`, 24-byte `WaitUntilAwaiter`, and `SimTask` `Run()`.

```diff
diff --git a/src/TheST.Machine/Chip.cs b/src/TheST.Machine/Chip.cs
index 26a14fc..39d861c 100644
--- a/src/TheST.Machine/Chip.cs
+++ b/src/TheST.Machine/Chip.cs
@@ -70,12 +70,15 @@ public abstract class Chip
     /// <summary>The arrival number the date drew when it was armed — its place among same-instant entries.</summary>
     internal long DateSeq { get; private set; }
 
-    internal Action? DateContinuation { get; private set; }
+    internal ISimContinuation? DateContinuation { get; private set; }
 
     /// <summary>True while this chip holds a date of its own. Cleared when any wake resumes it.</summary>
     internal bool HasDate { get; private set; }
 
-    internal void HoldDate(long instant, long seq, Action continuation)
+    /// <summary>Slot inside <c>Engine._datedList</c>, or -1 when not holding a date.</summary>
+    internal int DatedSlot = -1;
+
+    internal void HoldDate(long instant, long seq, ISimContinuation continuation)
     {
         DateInstant = instant;
         DateSeq = seq;
@@ -84,9 +87,9 @@ public abstract class Chip
     }
 
     /// <summary>Takes the held date and clears it — the one caller is the engine, when it fires.</summary>
-    internal Action TakeDate()
+    internal ISimContinuation TakeDate()
     {
-        Action continuation = DateContinuation!;
+        ISimContinuation continuation = DateContinuation!;
         DateContinuation = null;
         HasDate = false;
         return continuation;
@@ -161,9 +164,10 @@ public abstract class Chip
     /// <c>await WaitFor(t, wire)</c> — whichever comes first: the wire's next record, or the date. The
     /// shape a chip with a counter and an input needs, and the reason the engine arms several wakes.
     /// </summary>
-    protected WaitForAwaiter WaitFor(long instant, Channel channel, long afterSeq = long.MinValue)
-        => new(this, channel, instant, afterSeq, default, long.MinValue, default, long.MinValue,
-            default, long.MinValue);
+    protected WaitForOneAwaiter WaitFor(long instant, Channel channel, long afterSeq = long.MinValue)
+        => new(this, channel, instant, afterSeq);
+
+    protected WaitUntilAwaiter WaitUntil(long instant) => new(this, instant);
 
     /// <summary>
     /// <c>await WaitFor(t, wire1, after1, wire2, after2, wire3, after3, wire4, after4)</c> — the date
@@ -196,7 +200,7 @@ public abstract class Chip
 /// <see cref="Channel"/> whose id is 0 is an absent input — id 0 belongs to the synthetic fixture's
 /// wire, so no real wire can ever answer to it.
 /// </summary>
-public readonly struct WaitForAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion
+public readonly struct WaitForAwaiter : ISimAwaiter
 {
     readonly Chip _chip;
     readonly Channel _channel;
@@ -242,16 +246,18 @@ public readonly struct WaitForAwaiter : System.Runtime.CompilerServices.ICritica
     {
     }
 
-    public void OnCompleted(Action continuation) =>
+    public void Register(ISimContinuation continuation) =>
         _chip.Engine.WaitForEither(
             _chip, _instant, _channel, _afterSeq, _second, _secondSeq, _third, _thirdSeq, _fourth, _fourthSeq,
             continuation);
 
+    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
+
     public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
 }
 
 /// <summary>The awaiter of <c>await WriteAndWait</c>. It always suspends — that is what it is for.</summary>
-public readonly struct WriteAndWaitAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion
+public readonly struct WriteAndWaitAwaiter : ISimAwaiter
 {
     readonly Chip _chip;
     readonly long _instant;
@@ -277,9 +283,11 @@ public readonly struct WriteAndWaitAwaiter : System.Runtime.CompilerServices.ICr
     {
     }
 
-    public void OnCompleted(Action continuation)
+    public void Register(ISimContinuation continuation)
         => _chip.Engine.SuspendForWriteAndWait(_chip, _instant, _channel, _mask, _value, continuation);
 
+    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
+
     public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
 }
 
@@ -288,7 +296,7 @@ public readonly struct WriteAndWaitAwaiter : System.Runtime.CompilerServices.ICr
 /// chip's own clock completes without a queue entry, an allocation or a suspension (measured at 6.79 ns
 /// by #8). A device model that suspends always is the bug this path exposes.
 /// </summary>
-public readonly struct ReadAtAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion
+public readonly struct ReadAtAwaiter : ISimAwaiter
 {
     readonly Chip _chip;
     readonly long _instant;
@@ -325,9 +333,11 @@ public readonly struct ReadAtAwaiter : System.Runtime.CompilerServices.ICritical
 
     public ushort GetResult() => _chip.Engine.ValueAt(_channel, _instant);
 
-    public void OnCompleted(Action continuation)
+    public void Register(ISimContinuation continuation)
         => _chip.Engine.SuspendForReadAt(_chip, _instant, continuation);
 
+    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
+
     public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
 }
 
@@ -336,7 +346,7 @@ public readonly struct ReadAtAwaiter : System.Runtime.CompilerServices.ICritical
 /// value is on the stack and no subscription is registered — which is what stops a write from firing a
 /// subscription it created itself (ADR 0008 §1).
 /// </summary>
-public readonly struct ReadNextAwaiter : System.Runtime.CompilerServices.ICriticalNotifyCompletion
+public readonly struct ReadNextAwaiter : ISimAwaiter
 {
     readonly Chip _chip;
     readonly long _from;
@@ -356,8 +366,62 @@ public readonly struct ReadNextAwaiter : System.Runtime.CompilerServices.ICritic
 
     public ushort GetResult() => _chip.Engine.Log(_channel).NextValue(_from);
 
-    public void OnCompleted(Action continuation)
+    public void Register(ISimContinuation continuation)
         => _chip.Engine.Subscribe(_chip, _channel, _from, continuation);
 
+    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
+
+    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
+}
+
+/// <summary>Compact single-channel WaitFor awaiter (32 B vs 88 B, no 2nd/3rd/4th channel checks).</summary>
+public readonly struct WaitForOneAwaiter : ISimAwaiter
+{
+    readonly Chip _chip;
+    readonly Channel _channel;
+    readonly long _instant;
+    readonly long _afterSeq;
+
+    internal WaitForOneAwaiter(Chip chip, Channel channel, long instant, long afterSeq)
+    {
+        _chip = chip;
+        _channel = channel;
+        _instant = instant;
+        _afterSeq = afterSeq;
+    }
+
+    public WaitForOneAwaiter GetAwaiter() => this;
+
+    public bool IsCompleted =>
+        _instant <= _chip.Clock
+        || _chip.Engine.Log(_channel).HasRecordAfter(_afterSeq);
+
+    public void GetResult() { }
+
+    public void Register(ISimContinuation continuation) =>
+        _chip.Engine.WaitForOne(_chip, _instant, _channel, _afterSeq, continuation);
+
+    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
+    public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
+}
+
+/// <summary>Date-only awaiter: holds a date on the chip with zero wire subscription.</summary>
+public readonly struct WaitUntilAwaiter : ISimAwaiter
+{
+    readonly Chip _chip;
+    readonly long _instant;
+
+    internal WaitUntilAwaiter(Chip chip, long instant)
+    {
+        _chip = chip;
+        _instant = instant;
+    }
+
+    public WaitUntilAwaiter GetAwaiter() => this;
+    public bool IsCompleted => _instant <= _chip.Clock;
+    public void GetResult() { }
+    public void Register(ISimContinuation continuation) =>
+        _chip.Engine.WaitUntil(_chip, _instant, continuation);
+    public void OnCompleted(Action continuation) => Register(new ActionContinuation(continuation));
     public void UnsafeOnCompleted(Action continuation) => OnCompleted(continuation);
 }
```

### Change 5 (`#169`) — `src/TheST.Machine/Cpu/M68000.cs` and `M68000.ControlStores.cs`

Includes: `BeginCycle` / `EndCycle` leaf consolidation (eliminates nested `Cycle` async frame on all 15,721 bus cycles/frame), `WaitUntil` for `ClocksAsync` (eliminates 4,271 unnecessary `Answer` subscriptions/frame), cached `_mdLog` / `_answerLog`, and `SimTask` signatures.

```diff
diff --git a/src/TheST.Machine/Cpu/M68000.ControlStores.cs b/src/TheST.Machine/Cpu/M68000.ControlStores.cs
index 069c853..78bd2e6 100644
--- a/src/TheST.Machine/Cpu/M68000.ControlStores.cs
+++ b/src/TheST.Machine/Cpu/M68000.ControlStores.cs
@@ -203,16 +203,16 @@ public sealed partial class M68000
     /// still the instruction stream while the address is being resolved — so a fault records a program
     /// access in the frame's status word. It is not a fetch: the saved counter does not move.
     /// </summary>
-    async ValueTask<ushort> ReadOperandProgramAsync(uint address)
+    async SimTask<ushort> ReadOperandProgramAsync(uint address)
     {
-        BusResult result = await Cycle(address, 1, false, 0, AccessClass.Program);
-        if (result.Faulted)
+        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
         {
-            _busFaulted = true;
-            _faultAddress = address;
+            await ClocksAsync(4);
+            return 0;
         }
 
-        return result.Data;
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        return EndCycle(address, false, 0, AccessClass.Program).Data;
     }
 
     /// <summary>
@@ -274,7 +274,7 @@ public sealed partial class M68000
     /// fall-through instruction of the same shape reads a third, and why `BSR.w` is 18 clocks like `BSR.b`.
     /// Each word past the first is one read at the fetch pointer (<c>jmal1</c>, <c>jmal2</c>).
     /// </summary>
-    async ValueTask<ushort> JumpWordAsync(int index)
+    async SimTask<ushort> JumpWordAsync(int index)
     {
         if (index > 0)
         {
@@ -296,13 +296,19 @@ public sealed partial class M68000
     /// the value the script declared (see <see cref="FrameSavesOnFetch"/>) and costs the aborted read's
     /// own 4 (<see cref="ChargeAbortedReadAsync"/>).
     /// </summary>
-    async ValueTask<ushort> ReadTargetAsync(uint address)
+    async SimTask<ushort> ReadTargetAsync(uint address)
     {
-        BusResult result = await Cycle(address, 1, false, 0, AccessClass.Program);
+        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
+        {
+            await ClocksAsync(4);
+            _faultIsFetch = true;
+            return 0;
+        }
+
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
         if (result.Faulted)
         {
-            _busFaulted = true;
-            _faultAddress = address;
             _faultIsFetch = true;
             return 0;
         }
@@ -316,7 +322,7 @@ public sealed partial class M68000
     /// (ticket #78's second number), not a convention, so a script that changes its shape has to show
     /// it in the clock column.
     /// </summary>
-    ValueTask IdleAsync(int clocks = 2) => ClocksAsync(clocks);
+    SimTask IdleAsync(int clocks = 2) => ClocksAsync(clocks);
 
     /// <summary>
     /// The extra 4 clocks an aborted <b>read</b> costs. The microcode's faulting state charges its own
@@ -329,7 +335,7 @@ public sealed partial class M68000
     /// were exactly 4 short without it, and 6 922 table-charged ones were exactly 4 short <em>with</em>
     /// it, which is the same fact from the other side.
     /// </summary>
-    async ValueTask ChargeAbortedReadAsync()
+    async SimTask ChargeAbortedReadAsync()
     {
         if (_addressError)
         {
diff --git a/src/TheST.Machine/Cpu/M68000.cs b/src/TheST.Machine/Cpu/M68000.cs
index 01c8e67..e125e7e 100644
--- a/src/TheST.Machine/Cpu/M68000.cs
+++ b/src/TheST.Machine/Cpu/M68000.cs
@@ -118,11 +118,18 @@ public sealed partial class M68000 : Chip
     // The counters, the observers and the per-record instruments are the emulator's interface, not
     // the part's: they live in M68000.Emulator.cs behind `Instruments` (ADR 0015 §6, #85).
 
+    readonly ValueLog _answerLog;
+    readonly ValueLog _mdLog;
+    readonly ValueLog _iplLog;
+
     public M68000(Engine engine, int id)
         : base(engine, id, "CPU")
     {
         Emulator = new Instruments(this);
         Pads = new Pins(this);
+        _answerLog = engine.Log(Wires.Answer);
+        _mdLog = engine.Log(Wires.Md);
+        _iplLog = engine.Log(Wires.Ipl);
     }
 
     // ---- registers -----------------------------------------------------------------------
@@ -240,7 +247,7 @@ public sealed partial class M68000 : Chip
     /// fetch is the fall-through the control transfer is about to abandon, and an exception entry's
     /// charges must not, because the handler's refill has not happened yet.
     /// </param>
-    async ValueTask ClocksAsync(int cpuClocks, bool prefetch = false)
+    async SimTask ClocksAsync(int cpuClocks, bool prefetch = false)
     {
         if (cpuClocks <= 0)
         {
@@ -256,7 +263,7 @@ public sealed partial class M68000 : Chip
 #if DEBUG
         Emulator.ClockObserver?.Invoke(cpuClocks);
 #endif
-        await WaitFor(Clock + cpuClocks * Instruments.TicksPerCpuClock, Wires.Answer, _answerSeq);
+        await WaitUntil(Clock + cpuClocks * Instruments.TicksPerCpuClock);
     }
 
     // ---- flags ---------------------------------------------------------------------------
@@ -495,14 +502,11 @@ public sealed partial class M68000 : Chip
     /// have boxed does not exist. Same records, same instants, same order.
     /// </para>
     /// </summary>
-    async ValueTask<BusResult> Cycle(uint address, int size, bool isWrite, ushort writeData,
-                                     AccessClass access = AccessClass.Data)
+    bool BeginCycle(uint address, int size, bool isWrite, ushort writeData, AccessClass access)
     {
         bool isCpuSpace = access == AccessClass.CpuSpace;
         bool isProgram = access == AccessClass.Program;
 
-        // an address error is not a bus cycle: a word access at an odd address never reaches the
-        // wire, and the group-0 frame records what it was trying to reach (ADR 0009 §7)
         if (!isCpuSpace && size == 1 && (address & 1) != 0)
         {
             _faultAddress = address;
@@ -512,38 +516,15 @@ public sealed partial class M68000 : Chip
             _busFaulted = true;
             _faultProgram = isProgram;
             SettlePostIncrement(isWrite);
-
-            // the abandoned cycle: the hardware asserts nothing, but an address error's length carries
-            // the microcode's charge for it — MAME's `re`/`we` transaction (AS never asserted) is that
-            // cycle, and every faulting record of every scripted family was short without it. The 4
-            // here is the abort alone. The microcode also charges the aborting <em>state</em> its own 4,
-            // so an aborted <b>read</b> costs 8 in total and an aborted write 4 — but the shape table
-            // (`M68000.Timing.cs`) was measured on records that include that 4, so an unported family
-            // already carries it in its row and would be double-charged. The extra 4 therefore lives in
-            // the scripts (`ChargeAbortedReadAsync`, called by the operand blocks), i.e. in the families
-            // whose clocks are the microcode's own; it is paid by the port, family by family.
-            await ClocksAsync(4);
-
-            return new BusResult(0, true, false);
+            return false;
         }
 
         long asserted = Clock;
-
-        // #150: the pads carry `A1`–`A23` and no `A24`–`A31`, so the bus address is 24 bits however
-        // wide the register that supplied it — the reference reads a vector's handler at the value's
-        // low 24 bits (`86F6B54C` → `F6B54C`). The mask is the **pads'**, never the registers': `PC`
-        // and `AU` keep 32 bits (the corpus's `final.pc` is `86F6B54C`) and so does `AOB`'s latch,
-        // which is the value a fault's frame saves (`_faultAddress`, below).
         uint busAddress = address & 0x00FFFFFF;
 
-        // the pads' buffers: AOB holds the address the adder produced, the full 32 bits, while the
-        // lines carry its low 24; DOB is what the part drives for a write (and nothing for a read,
-        // where the slave owns the lanes)
         LatchAob(address);
         _dob = isWrite ? writeData : (ushort)0;
 
-        // the control word: `R/W`, the size, the lane, and the class's function code — §8.1's pins as
-        // one record (the pins read it back; see `Pins`)
         ushort control = (ushort)(
             (isWrite ? 0x0100 : 0) |
             ((size == 0 ? 0 : 1) << 4) |
@@ -556,28 +537,31 @@ public sealed partial class M68000 : Chip
         Write(asserted, Wires.Bus, 0xFFFF, isWrite ? writeData : (ushort)0);
 
         Emulator.BusCycles++;
-        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        return true;
+    }
 
+    BusResult EndCycle(uint address, bool isWrite, ushort writeData, AccessClass access)
+    {
+        bool isProgram = access == AccessClass.Program;
         long answerInstant = Clock;
-        ValueLog answers = Engine.Log(Wires.Answer);
+        ValueLog answers = _answerLog;
         int consumed = answers.IndexAtOrBefore(answerInstant);
         if (consumed >= 0)
         {
             _answerSeq = answers[consumed].Seq;
         }
 
-        ushort answer = Engine.ValueAt(Wires.Answer, answerInstant);
+        ushort answer = answers.ValueAt(answerInstant);
         bool faulted = (answer & 0x0002) != 0;
         bool vector = (answer & 0x0004) != 0;
-        ushort data = isWrite ? (ushort)0 : Engine.ValueAt(Wires.Md, answerInstant);
-        _dt = isWrite ? writeData : data;   // the last operand transferred, either direction
+        ushort data = isWrite ? (ushort)0 : _mdLog.ValueAt(answerInstant);
+        _dt = isWrite ? writeData : data;
 
 #if DEBUG
+        uint busAddress = address & 0x00FFFFFF;
         Emulator.CycleObserver?.Invoke(isWrite, FunctionCode(access), busAddress, isWrite ? writeData : data);
 #endif
 
-        // the release: AS high, and Z on the data lanes — a record of its own, and the lane that
-        // tells a release from an assertion
         Write(answerInstant, Wires.Bus, 0x8000, 0x8000);
 
         if (faulted)
@@ -587,24 +571,36 @@ public sealed partial class M68000 : Chip
             _faultProgram = isProgram;
         }
 
-        // the register goes back only for a faulted *write*: a read that faults has already moved it
-        // (the corpus measures both directions, and they differ)
         SettlePostIncrement(faulted && isWrite);
-
         return new BusResult(data, faulted, vector);
     }
 
-    // ---- memory helpers: forwarders, one leaf a shape ----------------------------------------
+    async SimTask<BusResult> Cycle(uint address, int size, bool isWrite, ushort writeData,
+                                   AccessClass access = AccessClass.Data)
+    {
+        if (!BeginCycle(address, size, isWrite, writeData, access))
+        {
+            await ClocksAsync(4);
+            return new BusResult(0, true, false);
+        }
 
-    async ValueTask<ushort> ReadCycleAsync(uint address, int size, int pcAdvance)
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        return EndCycle(address, isWrite, writeData, access);
+    }
+
+    // ---- memory helpers: direct leaf awaits (no extra Cycle wrapper frame!) -----------------
+
+    async SimTask<ushort> ReadCycleAsync(uint address, int size, int pcAdvance)
     {
-        BusResult result = await Cycle(address, size, false, 0);
-        if (result.Faulted)
+        if (!BeginCycle(address, size, false, 0, AccessClass.Data))
         {
-            _busFaulted = true;
-            _faultAddress = address;
+            await ClocksAsync(4);
+            return 0;
         }
-        else if (pcAdvance != 0)
+
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult result = EndCycle(address, false, 0, AccessClass.Data);
+        if (!result.Faulted && pcAdvance != 0)
         {
             _au += (uint)pcAdvance;
         }
@@ -612,33 +608,35 @@ public sealed partial class M68000 : Chip
         return result.Data;
     }
 
-    async ValueTask<byte> ReadByteCycleAsync(uint address)
+    async SimTask<byte> ReadByteCycleAsync(uint address)
     {
-        BusResult result = await Cycle(address, 0, false, 0);
-        if (result.Faulted)
+        if (!BeginCycle(address, 0, false, 0, AccessClass.Data))
         {
-            _busFaulted = true;
-            _faultAddress = address;
+            await ClocksAsync(4);
+            return 0;
         }
 
-        return (byte)result.Data;
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        return (byte)EndCycle(address, false, 0, AccessClass.Data).Data;
     }
 
-    async ValueTask WriteCycleAsync(uint address, int size, ushort value)
+    async SimTask WriteCycleAsync(uint address, int size, ushort value)
     {
-        BusResult result = await Cycle(address, size, true, value);
-        if (result.Faulted)
+        if (!BeginCycle(address, size, true, value, AccessClass.Data))
         {
-            _busFaulted = true;
-            _faultAddress = address;
+            await ClocksAsync(4);
+            return;
         }
+
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        EndCycle(address, true, value, AccessClass.Data);
     }
 
-    ValueTask<ushort> ReadWordAsync(uint address) => ReadCycleAsync(address, 1, 0);
+    SimTask<ushort> ReadWordAsync(uint address) => ReadCycleAsync(address, 1, 0);
 
-    ValueTask<byte> ReadByteAsync(uint address) => ReadByteCycleAsync(address);
+    SimTask<byte> ReadByteAsync(uint address) => ReadByteCycleAsync(address);
 
-    async ValueTask<uint> ReadLongAsync(uint address)
+    async SimTask<uint> ReadLongAsync(uint address)
     {
         ushort high = await ReadWordAsync(address);
         if (_busFaulted) return 0;
@@ -646,11 +644,11 @@ public sealed partial class M68000 : Chip
         return ((uint)high << 16) | low;
     }
 
-    ValueTask WriteWordAsync(uint address, ushort value) => WriteCycleAsync(address, 1, value);
+    SimTask WriteWordAsync(uint address, ushort value) => WriteCycleAsync(address, 1, value);
 
-    ValueTask WriteByteAsync(uint address, byte value) => WriteCycleAsync(address, 0, value);
+    SimTask WriteByteAsync(uint address, byte value) => WriteCycleAsync(address, 0, value);
 
-    async ValueTask WriteLongAsync(uint address, uint value)
+    async SimTask WriteLongAsync(uint address, uint value)
     {
         await WriteWordAsync(address, (ushort)(value >> 16));
         if (_busFaulted) return;
@@ -667,7 +665,7 @@ public sealed partial class M68000 : Chip
     /// is the hardware's, and it is what a MAME-true exception frame saves (the position the fetch
     /// moved to, `FetchPosition`).
     /// </summary>
-    async ValueTask PrefetchAsync()
+    async SimTask PrefetchAsync()
     {
         if (_busFaulted || _ircValid || _queueShort)
         {
@@ -681,7 +679,14 @@ public sealed partial class M68000 : Chip
         // statement with that value. Leaving the adder itself at the access is what the AU/PC split
         // still owes (#87's last step, bounded by the two measurements in the plan's §8).
         CopyAuToPc(address);
-        BusResult result = await Cycle(address, 1, false, 0, AccessClass.Program);
+        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
+        {
+            await ClocksAsync(4);
+            _faultIsFetch = true;
+            return;
+        }
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
         if (result.Faulted)
         {
             _busFaulted = true;
@@ -700,18 +705,24 @@ public sealed partial class M68000 : Chip
     /// A fault here is a <em>fetch</em> fault (<see cref="_faultIsFetch"/>), which is what the frame's
     /// status word records.
     /// </summary>
-    async ValueTask<ushort> ReadProgramAsync(uint address)
+    async SimTask<ushort> ReadProgramAsync(uint address)
     {
         // the queue trails the fetch pointer by one word, which is the whole of the frame's rule:
         // a group-0/2 frame saves the address of the word in IR, and it is set by the read, not by a
         // subtraction on the counter
         _at = address - 2;
 
-        BusResult result = await Cycle(address, 1, false, 0, AccessClass.Program);
+        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
+        {
+            await ClocksAsync(4);
+            _faultIsFetch = true;
+            return 0;
+        }
+
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
         if (result.Faulted)
         {
-            _busFaulted = true;
-            _faultAddress = address;
             _faultIsFetch = true;
             return 0;
         }
@@ -724,7 +735,7 @@ public sealed partial class M68000 : Chip
     /// instruction performs exactly its own word count of fetches (Cwik's rule: one word fetches once
     /// at <c>pc + 4</c>, four words fetch four times).
     /// </summary>
-    async ValueTask<ushort> FetchAsync()
+    async SimTask<ushort> FetchAsync()
     {
         if (_busFaulted)
         {
@@ -740,11 +751,16 @@ public sealed partial class M68000 : Chip
             uint address = FetchPosition;
             _at = address - 2;
 
-            BusResult result = await Cycle(address, 1, false, 0, AccessClass.Program);
+            if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
+            {
+                await ClocksAsync(4);
+                _faultIsFetch = true;
+                return 0;
+            }
+            await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+            BusResult result = EndCycle(address, false, 0, AccessClass.Program);
             if (result.Faulted)
             {
-                _busFaulted = true;
-                _faultAddress = address;
                 _faultIsFetch = true;
                 return 0;
             }
@@ -771,7 +787,7 @@ public sealed partial class M68000 : Chip
     /// already issued it before its write, so its store fault leaves the fetch in the trace.
     /// </para>
     /// </summary>
-    async ValueTask CloseInstructionAsync()
+    async SimTask CloseInstructionAsync()
     {
         if (_queueShort)
         {
@@ -806,9 +822,41 @@ public sealed partial class M68000 : Chip
         // rrgl2 (278)  m_ird = m_ir; m_da[rx] = m_at; alu_and(high16(m_da[ry]), 0xffff); read at m_aob4
         if (!_busFaulted)
         {
-            await ClocksAsync(_own, prefetch: true);   // the instruction's own work, before its closing fetch
-            _own = 0;
-            await TrailingFetchAsync();
+            if (_own > 0)
+            {
+                await ClocksAsync(_own, prefetch: true);
+                _own = 0;
+            }
+
+            if (!_trailingFetched)
+            {
+                _trailingFetched = true;
+                if (!_ircValid)
+                {
+                    uint address = FetchPosition;
+                    _at = address - 2;
+                    CopyAuToPc(address);
+                    if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
+                    {
+                        await ClocksAsync(4);
+                        _faultIsFetch = true;
+                    }
+                    else
+                    {
+                        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+                        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
+                        if (result.Faulted)
+                        {
+                            _faultIsFetch = true;
+                        }
+                        else
+                        {
+                            _irc = result.Data;
+                            _ircValid = true;
+                        }
+                    }
+                }
+            }
         }
 
         _ird = _ir;
@@ -823,7 +871,7 @@ public sealed partial class M68000 : Chip
     /// here (<c>Prefetch(); Prefetch();</c> after the store, one of them before it for a source that
     /// took no bus cycle), which is why these two reads are the ones the corpus counts.
     /// </summary>
-    async ValueTask CloseAfterLongDestinationAsync()
+    async SimTask CloseAfterLongDestinationAsync()
     {
         if (_busFaulted)
         {
@@ -887,7 +935,7 @@ public sealed partial class M68000 : Chip
     /// once per instruction, before the write for class 0 and at the closing steps otherwise; a fault
     /// that comes first cancels it, and the corpus's traces count exactly that difference.
     /// </summary>
-    async ValueTask TrailingFetchAsync()
+    async SimTask TrailingFetchAsync()
     {
         if (_trailingFetched)
         {
@@ -905,11 +953,16 @@ public sealed partial class M68000 : Chip
         _at = address - 2;
         CopyAuToPc(address);                      // m_pc = m_au, the adder's position derived — see PrefetchAsync
 
-        BusResult result = await Cycle(address, 1, false, 0, AccessClass.Program);
+        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
+        {
+            await ClocksAsync(4);
+            _faultIsFetch = true;
+            return;
+        }
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
         if (result.Faulted)
         {
-            _busFaulted = true;
-            _faultAddress = address;
             _faultIsFetch = true;
             return;
         }
@@ -925,7 +978,7 @@ public sealed partial class M68000 : Chip
     /// closing steps are for an instruction that fell through, so a refilled queue sets
     /// <see cref="_flowTransferred"/> and the loop skips them.
     /// </summary>
-    async ValueTask RefillAsync(uint target)
+    async SimTask RefillAsync(uint target)
     {
         _flowTransferred = true;
 
@@ -945,15 +998,42 @@ public sealed partial class M68000 : Chip
         //
         // malw3 (1e1)  m_aob = m_au; m_movemr = m_dbin; m_pc = m_au; m_ftu = m_dbin; m_au = m_au + 2;
         //              read at m_aob                                                                  4
-        ushort first = await ReadProgramAsync(target);
-        if (_busFaulted)
+        _at = target - 2;
+        if (!BeginCycle(target, 1, false, 0, AccessClass.Program))
         {
+            await ClocksAsync(4);
+            _faultIsFetch = true;
+            return;
+        }
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult r1 = EndCycle(target, false, 0, AccessClass.Program);
+        if (r1.Faulted)
+        {
+            _faultIsFetch = true;
             return;
         }
 
-        // b (363) + mmrw3 (34c)  m_aob = m_au; m_ir = m_irc; m_pc = m_au; m_au = m_au + 2;
-        //              m_ird = m_ir; read at m_aob                                                  0+4
-        await RefillFromAsync(target, first);
+        _ird = r1.Data;
+        uint second = target + 2;
+        _pc = second;
+        _at = second - 2;
+        if (!BeginCycle(second, 1, false, 0, AccessClass.Program))
+        {
+            await ClocksAsync(4);
+            _faultIsFetch = true;
+            return;
+        }
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult r2 = EndCycle(second, false, 0, AccessClass.Program);
+        if (r2.Faulted)
+        {
+            _faultIsFetch = true;
+            return;
+        }
+
+        _ir = r2.Data;
+        _ircValid = false;
+        _au = target;
     }
 
     /// <summary>
@@ -962,7 +1042,7 @@ public sealed partial class M68000 : Chip
     /// script's own last state was the target's read (<c>bbci3</c> for <c>JMP</c>, <c>jsrd3</c> for
     /// <c>JSR</c>) and that read's result is <paramref name="first"/>.
     /// </summary>
-    async ValueTask RefillFromAsync(uint target, ushort first)
+    async SimTask RefillFromAsync(uint target, ushort first)
     {
         _flowTransferred = true;
         _ird = first;
@@ -983,7 +1063,7 @@ public sealed partial class M68000 : Chip
         _au = target;
     }
 
-    async ValueTask<uint> FetchLongAsync()
+    async SimTask<uint> FetchLongAsync()
     {
         uint high = await FetchAsync();
         if (_busFaulted) return 0;
@@ -1004,7 +1084,7 @@ public sealed partial class M68000 : Chip
     /// cycle (a register or an immediate) is the other half of the class and is handled at the store.
     /// </para>
     /// </summary>
-    async ValueTask<uint> FetchMoveAbsoluteLongAsync()
+    async SimTask<uint> FetchMoveAbsoluteLongAsync()
     {
         //   ours: the address's two words for one read. The class's first read is `ralw1`/`rall1` when
         //   the source took no bus cycle and `malw1`/`mall1` when it was a memory operand — whose
@@ -1041,15 +1121,21 @@ public sealed partial class M68000 : Chip
     /// of an instruction whose queue holds its own consumed words (the absolute-long pair, read at the
     /// stream's own next two addresses) use it, so there is nothing to shift.
     /// </summary>
-    async ValueTask<ushort> ReadQueueWordAsync(uint address)
+    async SimTask<ushort> ReadQueueWordAsync(uint address)
     {
         _at = address - 2;
 
-        BusResult result = await Cycle(address, 1, false, 0, AccessClass.Program);
+        if (!BeginCycle(address, 1, false, 0, AccessClass.Program))
+        {
+            await ClocksAsync(4);
+            _faultIsFetch = true;
+            return 0;
+        }
+
+        await WaitFor(long.MaxValue, Wires.Answer, _answerSeq);
+        BusResult result = EndCycle(address, false, 0, AccessClass.Program);
         if (result.Faulted)
         {
-            _busFaulted = true;
-            _faultAddress = address;
             _faultIsFetch = true;
             return 0;
         }
@@ -1059,7 +1145,7 @@ public sealed partial class M68000 : Chip
 
     // ---- reset ---------------------------------------------------------------------------
 
-    async ValueTask ResetSequenceAsync()
+    async SimTask ResetSequenceAsync()
     {
         _sr = 0x2700;
         _halted = false;
@@ -1100,7 +1186,7 @@ public sealed partial class M68000 : Chip
         _ = Run();
     }
 
-    async ValueTask Run()
+    async SimTask Run()
     {
         await ResetSequenceAsync();
         if (_halted)
@@ -1147,6 +1233,7 @@ public sealed partial class M68000 : Chip
             SetFtu(opcode);
             Emulator.Observer?.Invoke(Clock, opcode, _au - 2);
             await ExecuteAsync(opcode);
+            Emulator.InInstruction = false;
 
             // the closing steps: an instruction that fell through fetches its last word here. A
             // faulting instruction keeps its trailing fetch only when the class puts the fetch before
@@ -1198,7 +1285,7 @@ public sealed partial class M68000 : Chip
         }
     }
 
-    async ValueTask WaitForStop()
+    async SimTask WaitForStop()
     {
         // A stopped CPU leaves STOP only by *taking* an interrupt — never by any wake. Two samples per
         // level: one at the change, and, when the level is takeable but younger than the four-clock
@@ -1209,7 +1296,7 @@ public sealed partial class M68000 : Chip
         while (true)
         {
             long seq = Engine.Log(Wires.Ipl).Count > 0 ? Engine.Log(Wires.Ipl)[^1].Seq : long.MinValue;
-            _inl = Engine.ValueAt(Wires.Ipl, Clock) & 0x7;
+            _inl = _iplLog.ValueAt(Clock) & 0x7;
             int level = _inl;
             bool takeable = level != 0 && (level > InterruptMask || level == 7);
             await WaitFor(takeable ? Clock + 4 * Instruments.TicksPerCpuClock : long.MaxValue, Wires.Ipl, seq);
@@ -1230,10 +1317,10 @@ public sealed partial class M68000 : Chip
     /// Takes the interrupt the <c>IPL</c> lanes present, if one is takeable. Returns whether an
     /// interrupt was actually entered — the STOP loop must stay stopped when this answers false.
     /// </summary>
-    async ValueTask<bool> CheckInterruptAsync()
+    async SimTask<bool> CheckInterruptAsync()
     {
         // INL: the pins, latched at this boundary (the part holds them; the boundary is when we look)
-        _inl = Engine.ValueAt(Wires.Ipl, Clock) & 0x7;
+        _inl = _iplLog.ValueAt(Clock) & 0x7;
         int level = _inl;
         if (level == 0)
         {
@@ -1271,7 +1358,7 @@ public sealed partial class M68000 : Chip
 
     long LastIplChangeAt(long instant)
     {
-        ValueLog log = Engine.Log(Wires.Ipl);
+        ValueLog log = _iplLog;
         int index = log.IndexAtOrBefore(instant);
         return index < 0 ? 0 : log[index].Instant;
     }
@@ -1286,7 +1373,7 @@ public sealed partial class M68000 : Chip
     /// 88's one divergence, closed). The status register is raised first, which is `trpv3`'s own order,
     /// so the read is a supervisor cycle even when the instruction ran in user mode; the frame still
     /// saves the status it replaced.</param>
-    async ValueTask EnterExceptionAsync(int vector, int level, uint? leadingReadAt = null)
+    async SimTask EnterExceptionAsync(int vector, int level, uint? leadingReadAt = null)
     {
         Emulator.Exceptions++;
         VectorToFtu(vector);    // `tvn_to_ftu`: the entry's vector lands in the field register first
@@ -1394,7 +1481,7 @@ public sealed partial class M68000 : Chip
         _busFaulted = false;
     }
 
-    async ValueTask TakeFaultAsync(uint address, bool addressError)
+    async SimTask TakeFaultAsync(uint address, bool addressError)
     {
         _busFaulted = false;   // the fault is being taken, not still pending
         _faultAddress = address;
```

### Change 6 (`#169`) — `src/TheST.Machine/Cpu/M68000.Instructions.cs` and `LineEAsync` in `M68000.Scripts.cs`

Includes: zero-frame non-async exact-order tail dispatchers for `ExecuteAsync`, `MoveAsync`, `Line0Async`, `Line4Async`, `Line5Async`, `Line6Async`, `Line9Async`, `LineBAsync`, `LineDAsync`, and `LineEAsync`. (All other 90 changed lines in `M68000.Scripts.cs` are mechanical `ValueTask` → `SimTask` return-type renames with zero logic changes.)

```diff
diff --git a/src/TheST.Machine/Cpu/M68000.Instructions.cs b/src/TheST.Machine/Cpu/M68000.Instructions.cs
index b57236a..501e500 100644
--- a/src/TheST.Machine/Cpu/M68000.Instructions.cs
+++ b/src/TheST.Machine/Cpu/M68000.Instructions.cs
@@ -12,72 +12,55 @@ public sealed partial class M68000
     /// <summary>The number of significant bits of a quotient — a divide's own clock counts them.</summary>
     static int BitLength(uint value) => value == 0 ? 0 : 32 - System.Numerics.BitOperations.LeadingZeroCount(value);
 
-    async ValueTask ExecuteAsync(ushort op)
+    SimTask ExecuteAsync(ushort op)
     {
-        // the emulator's own view of "the instruction being executed" (ADR 0015 §1.1): set here and
-        // cleared at the closing steps, so Instruments.Instruction/Family are never a word behind
         Emulator.ExecutingWord = op;
         Emulator.InInstruction = true;
-        // the internal clock (M68000.Timing.cs): the family's own work, charged before the closing
-        // fetch — or before the instruction's first access, for the families whose clocks lead
         int own = InstructionOwnClocks(op);
         if (LeadsOwnClocks(op))
         {
-            await ClocksAsync(own);
-        }
-        else
-        {
-            _own = own;
-        }
-
-        // The *word* forms of the two-operand ALU families — with line 0's word immediates and line 5's
-        // word quicks, which share their tails — are one script block (M68000.Scripts.cs), and they are
-        // dispatched here rather than in the line handlers: a word form's opmode field carries the size
-        // bits, so `IsScriptedAluWord` is a test every one of the five line handlers would repeat, and
-        // each of them is full of neighbours (DIVU, MULU, CMPM, SBCD) that share an opmode with it.
-        if (IsScriptedAluWord(op))
-        {
-            await AluWordAsync(op);
-            return;
-        }
-
-        if (IsScriptedImmediateWord(op))
-        {
-            await ImmediateWordAsync(op);
-            return;
+            return ExecuteWithLeadingClocksAsync(op, own);
         }
 
-        if (IsScriptedQuickWord(op))
-        {
-            await QuickWordAsync(op);
-            return;
-        }
+        _own = own;
+        return DispatchInstruction(op);
+    }
 
-        switch (op >> 12)
-        {
-            case 0x0: await Line0Async(op); break;
-            case 0x1: await MoveAsync(op, 0); break;
-            case 0x2: await MoveAsync(op, 2); break;
-            case 0x3: await MoveAsync(op, 1); break;
-            case 0x4: await Line4Async(op); break;
-            case 0x5: await Line5Async(op); break;
-            case 0x6: await Line6Async(op); break;
-            case 0x7: await MoveQuickAsync(op); break;
-            case 0x8: await Line8Async(op); break;
-            case 0x9: await Line9Async(op); break;
-            case 0xA: await EnterExceptionAsync(10, 0); break;
-            case 0xB: await LineBAsync(op); break;
-            case 0xC: await LineCAsync(op); break;
-            case 0xD: await LineDAsync(op); break;
-            case 0xE: await LineEAsync(op); break;
-            default: await EnterExceptionAsync(11, 0); break;
-        }
+    async SimTask ExecuteWithLeadingClocksAsync(ushort op, int own)
+    {
+        await ClocksAsync(own);
+        await DispatchInstruction(op);
+    }
 
-        Emulator.InInstruction = false;   // the boundary: Family is null, Instruction reads "—" (§1.1)
+    SimTask DispatchInstruction(ushort op)
+    {
+        if (IsScriptedAluWord(op)) return AluWordAsync(op);
+        if (IsScriptedImmediateWord(op)) return ImmediateWordAsync(op);
+        if (IsScriptedQuickWord(op)) return QuickWordAsync(op);
+
+        return (op >> 12) switch
+        {
+            0x0 => Line0Async(op),
+            0x1 => MoveAsync(op, 0),
+            0x2 => MoveAsync(op, 2),
+            0x3 => MoveAsync(op, 1),
+            0x4 => Line4Async(op),
+            0x5 => Line5Async(op),
+            0x6 => Line6Async(op),
+            0x7 => MoveQuickAsync(op),
+            0x8 => Line8Async(op),
+            0x9 => Line9Async(op),
+            0xA => EnterExceptionAsync(10, 0),
+            0xB => LineBAsync(op),
+            0xC => LineCAsync(op),
+            0xD => LineDAsync(op),
+            0xE => LineEAsync(op),
+            _ => EnterExceptionAsync(11, 0),
+        };
     }
 
     // ---- effective addressing -------------------------------------------------------------
-    async ValueTask<uint> EaAddressAsync(int mode, int reg, int size)
+    async SimTask<uint> EaAddressAsync(int mode, int reg, int size)
     {
         // the effective address's own clocks (M68000.Timing.cs): a predecrement or an indexed address
         // costs 2, charged once per instruction because two predecrements share one (ADDX -(An),-(An))
@@ -170,7 +153,7 @@ public sealed partial class M68000
         return value;
     }
 
-    async ValueTask<uint> ReadEaAsync(int mode, int reg, int size)
+    async SimTask<uint> ReadEaAsync(int mode, int reg, int size)
     {
         switch (mode)
         {
@@ -192,7 +175,7 @@ public sealed partial class M68000
         return await ReadLongAsync(address);
     }
 
-    async ValueTask<uint> ReadImmediateAsync(int size)
+    async SimTask<uint> ReadImmediateAsync(int size)
     {
         if (size == 2)
         {
@@ -204,7 +187,7 @@ public sealed partial class M68000
         return size == 0 ? (word & 0xFF) : word;
     }
 
-    async ValueTask WriteEaAsync(int mode, int reg, int size, uint value)
+    async SimTask WriteEaAsync(int mode, int reg, int size, uint value)
     {
         switch (mode)
         {
@@ -284,22 +267,16 @@ public sealed partial class M68000
 
     // ---- MOVE ------------------------------------------------------------------------------
 
-    async ValueTask MoveAsync(ushort op, int size)
+    SimTask MoveAsync(ushort op, int size)
+        => IsScriptedMove(op) ? MoveScriptAsync(op, size) : MoveByteAsync(op, size);
+
+    async SimTask MoveByteAsync(ushort op, int size)
     {
         int sourceReg = op & 0x7;
         int sourceMode = (op >> 3) & 0x7;
         int destinationMode = (op >> 6) & 0x7;
         int destinationReg = (op >> 9) & 0x7;
 
-        // the word and long forms are scripts (M68000.Scripts.cs): the source block the ALU families
-        // use, then the destination class's own tail — the one family whose store comes *before* its
-        // closing read, and therefore whose read placement is per class and not a clause
-        if (IsScriptedMove(op))
-        {
-            await MoveScriptAsync(op, size);
-            return;
-        }
-
         uint value = await ReadEaAsync(sourceMode, sourceReg, size);
         if (_busFaulted) return;
 
@@ -341,7 +318,7 @@ public sealed partial class M68000
 
     // ---- line 0: immediate and bit operations ---------------------------------------------
 
-    async ValueTask Line0Async(ushort op)
+    SimTask Line0Async(ushort op)
     {
         int size = FtuSize;
         int mode = FtuMode;
@@ -349,39 +326,15 @@ public sealed partial class M68000
         int operation = (op >> 9) & 0x7;
 
         if ((op & 0x0100) == 0 && mode == 7 && reg == 4 && size <= 1 && (operation == 0 || operation == 1 || operation == 5))
-        {
-            await ImmediateToCcrOrSrAsync(op, operation);
-            return;
-        }
-
-        // the long immediates are scripts (M68000.Scripts.cs): o#l1/o#w1 and #79's tails
-        if (IsScriptedImmediateLong(op))
-        {
-            await ImmediateLongAsync(op);
-            return;
-        }
-
-        // MOVEP sits in the bit-operation block's space: mode 001 (address-register direct, which no bit
-        // operation can use) with bit 8 set — and it is a script now (M68000.Scripts.cs: mpiw1…mpol3),
-        // its four byte accesses being the states. Its own bits 7-6 are the form, so a word form has
-        // size 0 — testing size here sent every MOVEP.w memory → register into the bit-operation path,
-        // where it silently did nothing.
-        if (IsScriptedMovep(op))
-        {
-            await MovepAsync(op);
-            return;
-        }
+            return ImmediateToCcrOrSrAsync(op, operation);
+        if (IsScriptedImmediateLong(op)) return ImmediateLongAsync(op);
+        if (IsScriptedMovep(op)) return MovepAsync(op);
+        if ((op & 0x0100) != 0 || (op & 0x0F00) == 0x0800) return BitOperationAsync(op);
+        return Line0ImmediateBodyAsync(size, mode, reg, operation);
+    }
 
-        // the bit operations: bit 8 selects the register form (BITNUM in Dn), the 0x08xx block is the
-        // static form (bit number in the instruction word's bits 11-9). Reading bit 8 as "immediate"
-        // sent every static form (BTST #0,D1 and friends) down the immediate-arithmetic path instead,
-        // where operation 4 means nothing and the flags were left as they were. The four are scripts
-        // (M68000.Scripts.cs), one method each and a fifth for `BTST Dn,#data`.
-        if ((op & 0x0100) != 0 || (op & 0x0F00) == 0x0800)
-        {
-            await BitOperationAsync(op);
-            return;
-        }
+    async SimTask Line0ImmediateBodyAsync(int size, int mode, int reg, int operation)
+    {
 
         uint immediate = await ReadImmediateAsync(size);
         if (_busFaulted) return;
@@ -447,14 +400,14 @@ public sealed partial class M68000
     uint AddValue(uint left, uint right, int size) => (left + right) & SizeMask(size);
     uint SubtractValue(uint left, uint right, int size) => (left - right) & SizeMask(size);
 
-    async ValueTask<uint> ReadAtAsync(uint address, int size)
+    async SimTask<uint> ReadAtAsync(uint address, int size)
     {
         if (size == 0) return await ReadByteAsync(address);
         if (size == 1) return await ReadWordAsync(address);
         return await ReadLongAsync(address);
     }
 
-    async ValueTask WriteAtAsync(uint address, int size, uint value)
+    async SimTask WriteAtAsync(uint address, int size, uint value)
     {
         if (size == 0) await WriteByteAsync(address, (byte)value);
         else if (size == 1) await WriteWordAsync(address, (ushort)value);
@@ -465,7 +418,7 @@ public sealed partial class M68000
     /// ORI / ANDI / EORI to CCR and to SR — the same three operations on the status register, with the
     /// SR forms privileged and their unused bits written back as zero.
     /// </summary>
-    async ValueTask ImmediateToCcrOrSrAsync(ushort op, int operation)
+    async SimTask ImmediateToCcrOrSrAsync(ushort op, int operation)
     {
         const ushort DefinedSr = 0xA71F;
 
@@ -527,85 +480,24 @@ public sealed partial class M68000
 
     // ---- line 4 ----------------------------------------------------------------------------
 
-    async ValueTask Line4Async(ushort op)
+    SimTask Line4Async(ushort op)
+    {
+        if (IsScriptedMoveToStatus(op)) return MoveToStatusAsync(op);
+        if ((op & 0xFF00) == 0x4200 && ((op >> 6) & 0x3) == 0x3) return EnterExceptionAsync(4, 0);
+        if (IsScriptedSingleOperandLong(op)) return SingleOperandLongAsync(op);
+        if (IsScriptedSingleOperandWord(op)) return SingleOperandWordOrByteAsync(op, 1);
+        if (IsScriptedSingleOperandByte(op)) return SingleOperandWordOrByteAsync(op, 0);
+        if (IsScriptedLea(op)) return LeaAsync(op);
+        if ((op & 0x01C0) == 0x0180) return CheckAsync(op);
+        return Line4BodyAsync(op);
+    }
+
+    async SimTask Line4BodyAsync(ushort op)
     {
         int mode = FtuMode;
         int reg = FtuRegister;
         int size = FtuSize;
 
-        // MOVE to SR / to CCR — the 0x46xx and 0x44xx blocks otherwise collide with NOT and NEG/CLR.
-        // Scripted (M68000.Scripts.cs): both read their operand, idle 4 clocks and refill the queue;
-        // MOVE from SR is the same block in the other direction (`0x40C0`, below in the line-4 cases)
-        if (IsScriptedMoveToStatus(op))
-        {
-            await MoveToStatusAsync(op);
-            return;
-        }
-
-        // MOVE from CCR (0x42C0–0x42FF, i.e. the whole 0x42xx block with operand size 11) is a 68010
-        // instruction: on this 68000 it is not an instruction at all. Executing it was not a cosmetic
-        // problem — EmuTOS's _detect_cpu probes exactly here first (bios/processor.S: MOVEW_CCR_D0,
-        // commented "legal on 68010+") and only an illegal-instruction trap tells it "68000". With the
-        // probe silently succeeding, _mcpu came back non-zero, _longframe was set, and every exception
-        // frame afterwards carried a word the 68000 does not push: the first BIOS trap read its
-        // argument two bytes high (a0 = $74CA0000 instead of $000074CA) and the ROM panicked at
-        // _getmpb, about 170 frames into the boot.
-        if ((op & 0xFF00) == 0x4200 && ((op >> 6) & 0x3) == 0x3)
-        {
-            await EnterExceptionAsync(4, 0);
-            return;
-        }
-
-        if (IsScriptedSingleOperandLong(op))
-        {
-            // scripted (M68000.Scripts.cs): NOT/CLR/NEG/NEGX/TST .l — one RMW block (nnml1 -> nnml2 ->
-            // morw2, or tsml1/tsml2 for TST), which is where the table had nothing to charge: CLR.l's
-            // clock column was 8 short on 1 580 records because the microcode charges two states there
-            await SingleOperandLongAsync(op);
-            return;
-        }
-
-        if (IsScriptedSingleOperandWord(op))
-        {
-            // and the same five in .w, over the word block: adrw1/adrw2, pinw1/pinw2, pdcw1/pdcw2,
-            // adsw1/adsw2, aixw*, abwl1/abll3, then nnmw1 + morw2 (TST: tsmw1 + mmrw3)
-            await SingleOperandWordOrByteAsync(op, 1);
-            return;
-        }
-
-        if (IsScriptedSingleOperandByte(op))
-        {
-            // and in .b over the *same* block — the byte forms are the word ones with a lane and a
-            // one-byte unit step (A7's step stays two). CLR reads the byte it zeroes, which is the
-            // whole of the byte clock column: 4 clocks on every memory record
-            await SingleOperandWordOrByteAsync(op, 0);
-            return;
-        }
-
-        // LEA — scripted (M68000.Scripts.cs): leaa1/leaa2, lead1/lead2, leax0-leax4 and the
-        // absolutes' laaw1/laal1/laal2 are the whole instruction — the address is the result, so
-        // the EA block's states are its clocks and it has no `_own`. The script also traps the eight
-        // encodings the part does not decode (modes 0, 1, 3, 4 and mode 7's four data registers),
-        // which the EA machine ran against address 0.
-        if (IsScriptedLea(op))
-        {
-            await LeaAsync(op);
-            return;
-        }
-
-        // CHK
-        if ((op & 0x01C0) == 0x0180)   // CHK (bits 8-6 = 110)
-        {
-            // scripted (M68000.Scripts.cs): `CHK <ea>,Dn` traps when a *signed* Dn is outside 0 … bound,
-            // and the two subtraction states that decide it are the whole instruction — chkm1/chkr1,
-            // chkr2 and chkr3 are its six clocks, chkr2 branching straight to the trap is why the trap
-            // path is four. The flags left behind are the *second* comparison's — N and Z from the value,
-            // V and C cleared — and its three shapes' frames were two bytes high on all 410 failing
-            // records until the predecrement write path began a fetch state.
-            await CheckAsync(op);
-            return;
-        }
-
         switch ((op >> 8) & 0xF)
         {
             case 0x0:   // NEGX / MOVE from SR
@@ -800,7 +692,7 @@ public sealed partial class M68000
     }
 
 
-    async ValueTask MiscAsync(ushort op)
+    async SimTask MiscAsync(ushort op)
     {
         int mode = FtuMode;
         int reg = FtuRegister;
@@ -960,49 +852,26 @@ public sealed partial class M68000
 
     // ---- line 5: ADDQ/SUBQ, Scc, DBcc ------------------------------------------------------
 
-    async ValueTask Line5Async(ushort op)
+    SimTask Line5Async(ushort op)
     {
-        int data = (op >> 9) & 0x7;
-        if (data == 0) data = 8;
-
-        int mode = FtuMode;
-        int reg = FtuRegister;
         int size = FtuSize;
-
         if (size == 3)
         {
-            // Scc is a script (M68000.Scripts.cs): sccr1/sccr2/roaw2/nbcr3 in a register and
-            // sccb1/sccb3/sccb2/morw2 in memory, and its 2 clocks when the condition holds are
-            // `nbcr3`'s — so nothing is charged here and no `_own` is set
-            if (IsScriptedScc(op))
-            {
-                await SetConditionAsync(op);
-                return;
-            }
-
-            // DBcc is a script (M68000.Scripts.cs): dbcc1's leading 2, the two paths that fall
-            // through (dbcc6/bbci3 and dbcc5) and the two that branch (dbcc3, then dbcc4/roaw2), with
-            // the counter's commit after the last read and the target's read as the refill's first
-            if (IsScriptedDecrementBranch(op))
-            {
-                await DecrementAndBranchAsync(op);
-                return;
-            }
+            if (IsScriptedScc(op)) return SetConditionAsync(op);
+            if (IsScriptedDecrementBranch(op)) return DecrementAndBranchAsync(op);
         }
 
-        // the long quicks are scripts (M68000.Scripts.cs): raql1/maql1 and #79's tails
-        if (IsScriptedQuickLong(op))
-        {
-            await QuickLongAsync(op);
-            return;
-        }
+        if (IsScriptedQuickLong(op)) return QuickLongAsync(op);
+
+        int data = (op >> 9) & 0x7;
+        if (data == 0) data = 8;
+        int mode = FtuMode;
+        int reg = FtuRegister;
 
         if (mode == 1)
         {
-            // an address register is never affected by flags, and the whole 32-bit register takes part
-            // whatever the size field says (UM: byte and word are the same as long here)
             SetA(reg, GetA(reg) + (uint)((op & 0x0100) != 0 ? -data : data));
-            return;
+            return default;
         }
 
         if (mode == 0)
@@ -1021,9 +890,15 @@ public sealed partial class M68000
             }
 
             _d[reg] = (_d[reg] & ~SizeMask(size)) | registerResult;
-            return;
+            return default;
         }
 
+        return Line5MemoryAsync(op, data, mode, reg, size);
+    }
+
+    async SimTask Line5MemoryAsync(ushort op, int data, int mode, int reg, int size)
+    {
+
         // The memory form is the one read-modify-write whose operand can carry extension words, so its
         // address is resolved once here and the store goes to that address: resolving it a second time
         // (as ReadEaAsync + WriteEaAsync would) fetched the *next instruction's* opcode word as a second
@@ -1054,30 +929,15 @@ public sealed partial class M68000
 
     // ---- line 6: branches ------------------------------------------------------------------
 
-    async ValueTask Line6Async(ushort op)
+    SimTask Line6Async(ushort op)
     {
-        if (IsScriptedBranch(op))   // BSR
-        {
-            // scripted (M68000.Scripts.cs): the two prologues bsrw1..bsrw3/bsri1..bsri3 take the
-            // displacement out of the queue itself or from the opcode, so the word form costs no read
-            // and the return address is latched after the pop (1 271 records wanted the target in the
-            // frame, and the six `BSR.w` records wanted the free extension word)
-            await BranchSubroutineAsync(op);
-            return;
-        }
-
-        // the conditional branches are a script too (M68000.Scripts.cs): `bbci1`/`bbci2` for the byte
-        // form, `bbcw1`/`bbcw3`/`malw3` for the word one, and the taken arm's `bbci3` + `b`/`mmrw3`.
-        // The two are the whole line: `IsScriptedConditionalBranch` is every condition but `BSR`'s
-        if (IsScriptedConditionalBranch(op))
-        {
-            await BranchAsync(op);
-        }
+        if (IsScriptedBranch(op)) return BranchSubroutineAsync(op);
+        return IsScriptedConditionalBranch(op) ? BranchAsync(op) : default;
     }
 
     // ---- lines 8 … D: the two-operand families ---------------------------------------------
 
-    async ValueTask Line8Async(ushort op)   // OR / DIVU / DIVS / SBCD
+    async SimTask Line8Async(ushort op)   // OR / DIVU / DIVS / SBCD
     {
         int mode = FtuMode;
         int reg = FtuRegister;
@@ -1143,7 +1003,7 @@ public sealed partial class M68000
         SetLogicFlags(combined, size);
     }
 
-    async ValueTask Line9Async(ushort op)   // SUB / SUBX / SUBA
+    async SimTask Line9Async(ushort op)   // SUB / SUBX / SUBA
     {
         int mode = FtuMode;
         int reg = FtuRegister;
@@ -1208,7 +1068,7 @@ public sealed partial class M68000
         SetSubFlags(source, destination, difference, size);
     }
 
-    async ValueTask ExchangeArithmeticAsync(ushort op, bool subtract)
+    async SimTask ExchangeArithmeticAsync(ushort op, bool subtract)
     {
         int size = FtuSize;
         int sourceReg = op & 0x7;
@@ -1299,7 +1159,7 @@ public sealed partial class M68000
     /// through the EA machine.
     /// </para>
     /// </summary>
-    async ValueTask<uint> PredecrementAsync(int reg, int size)
+    async SimTask<uint> PredecrementAsync(int reg, int size)
     {
         if (size == 2)
         {
@@ -1321,17 +1181,16 @@ public sealed partial class M68000
         return await ReadAtAsync(address, size);
     }
 
-    async ValueTask LineBAsync(ushort op)   // CMP / CMPA / EOR / CMPM
+    SimTask LineBAsync(ushort op)   // CMP / CMPA / EOR / CMPM
     {
-        int mode = FtuMode;
-        int reg = FtuRegister;
         int size = FtuSize;
+        if ((op & 0xF138) == 0xB108 && size != 3) return CompareMemoryAsync(op);
+        if (size == 2 || (size == 3 && ((op >> 6) & 0x7) == 7)) return AluLongAsync(op);
+        return LineBBodyAsync(op, FtuMode, FtuRegister, size);
+    }
 
-        if ((op & 0xF138) == 0xB108 && size != 3)   // CMPM — scripted (M68000.Scripts.cs)
-        {
-            await CompareMemoryAsync(op);
-            return;
-        }
+    async SimTask LineBBodyAsync(ushort op, int mode, int reg, int size)
+    {
 
         if ((op & 0x0100) != 0 && size != 3)   // EOR Dn,<ea>
         {
@@ -1394,7 +1253,7 @@ public sealed partial class M68000
         SetCompareFlags(operand, current2, (current2 - operand) & SizeMask(size), size);
     }
 
-    async ValueTask LineCAsync(ushort op)   // AND / MULU / MULS / ABCD / EXG
+    async SimTask LineCAsync(ushort op)   // AND / MULU / MULS / ABCD / EXG
     {
         int mode = FtuMode;
         int reg = FtuRegister;
@@ -1516,23 +1375,17 @@ public sealed partial class M68000
         }
     }
 
-    async ValueTask LineDAsync(ushort op)   // ADD / ADDX / ADDA
+    SimTask LineDAsync(ushort op)   // ADD / ADDX / ADDA
     {
-        int mode = FtuMode;
-        int reg = FtuRegister;
         int size = FtuSize;
+        if ((op & 0xF130) == 0xD100 && size != 3)
+            return size == 2 ? ExchangeLongAsync(op, subtract: false) : ExchangeArithmeticAsync(op, subtract: false);
+        if (size == 2 || (size == 3 && ((op >> 6) & 0x7) == 7)) return AluLongAsync(op);
+        return LineDBodyAsync(op, FtuMode, FtuRegister, size);
+    }
 
-        if ((op & 0xF130) == 0xD100 && size != 3)   // ADDX
-        {
-            if (size == 2)
-            {
-                await ExchangeLongAsync(op, subtract: false);   // addx.l — scripted
-                return;
-            }
-
-            await ExchangeArithmeticAsync(op, subtract: false);
-            return;
-        }
+    async SimTask LineDBodyAsync(ushort op, int mode, int reg, int size)
+    {
 
         if (((op >> 6) & 0x4) != 0 && size != 3)   // ADD Dn,<ea>
         {
```

`M68000.Scripts.cs` (`LineEAsync` tail dispatcher):

```diff
-    async ValueTask LineEAsync(ushort op)
+    SimTask LineEAsync(ushort op)
     {
         bool left = (op & 0x0100) != 0;
         bool memory = (op & 0x00C0) == 0x00C0;
         int kind = memory ? (op >> 9) & 0x3 : (op >> 3) & 0x3;
 
-        switch (kind * 2 + (left ? 1 : 0))
+        return (kind * 2 + (left ? 1 : 0)) switch
         {
-            case 0: await ShiftArithmeticRightAsync(op); return;
-            case 1: await ShiftArithmeticLeftAsync(op); return;
-            case 2: await ShiftLogicalRightAsync(op); return;
-            case 3: await ShiftLogicalLeftAsync(op); return;
-            case 4: await RotateThroughExtendRightAsync(op); return;
-            case 5: await RotateThroughExtendLeftAsync(op); return;
-            case 6: await RotateRightAsync(op); return;
-            default: await RotateLeftAsync(op); return;
-        }
+            0 => ShiftArithmeticRightAsync(op),
+            1 => ShiftArithmeticLeftAsync(op),
+            2 => ShiftLogicalRightAsync(op),
+            3 => ShiftLogicalLeftAsync(op),
+            4 => RotateThroughExtendRightAsync(op),
+            5 => RotateThroughExtendLeftAsync(op),
+            6 => RotateRightAsync(op),
+            _ => RotateLeftAsync(op),
+        };
     }
 
     /// <summary>
@@ -5134,7 +5134,7 @@ public sealed partial class M68000
     /// equal to the operand's own sign (`Shift` says where that comes from). CLK's suite follows the
     /// manual here instead, which is a documented split — 2 673 of its records, and none of MAME's.
     /// </summary>
-    async ValueTask ShiftArithmeticRightAsync(ushort op)
+    async SimTask ShiftArithmeticRightAsync(ushort op)
```

### Change 7 (`#169`) — `SystemControlUnit.cs`, `Video.cs`, `TimersAndEvents.cs` (+ mechanical `ValueTask → SimTask` files)

Includes: `SCU.NextEvent()` single-pass + 1-channel `WaitFor(next, Wires.Bus, _busSeq)` + cached `_busLog`; cached `ValueLog` fields in `Video` (`_groupLog`, `_deLog`, `_mdLog`) and `TimersAndEvents` (`_selectLog`, `_deLog`, `_sintLog`, `_fdintLog`).

```diff
diff --git a/src/TheST.Machine/Chips/SystemControlUnit.cs b/src/TheST.Machine/Chips/SystemControlUnit.cs
index edb3d32..dd039c1 100644
--- a/src/TheST.Machine/Chips/SystemControlUnit.cs
+++ b/src/TheST.Machine/Chips/SystemControlUnit.cs
@@ -76,6 +76,7 @@ public sealed partial class SystemControlUnit : Chip
     const int Registers = 0;
 
     readonly Ram _ram;
+    readonly ValueLog _busLog;
     readonly Rom _rom;
     readonly Machine _machine;
 
@@ -127,6 +128,7 @@ public sealed partial class SystemControlUnit : Chip
     {
         _machine = machine;
         _ram = ram;
+        _busLog = engine.Log(Wires.Bus);
         _rom = rom;
         Pads = new Pins(this);
         Reset();
@@ -189,7 +191,7 @@ public sealed partial class SystemControlUnit : Chip
         _ = Run();
     }
 
-    async ValueTask Run()
+    async SimTask Run()
     {
         BeginLine(0);
 
@@ -207,9 +209,11 @@ public sealed partial class SystemControlUnit : Chip
                 ConsumeSoundRequest();
             }
 
-            while (NextEvent() <= Clock)
+            long due = NextEvent();
+            while (due <= Clock)
             {
                 HandleEvent(Clock);
+                due = NextEvent();
             }
 
             if (_answerInstant >= 0 && Clock >= _answerInstant)
@@ -223,13 +227,20 @@ public sealed partial class SystemControlUnit : Chip
                 _assertionSeq = -1;
             }
 
-            long due = NextEvent();
-            await WaitFor(
-                _answerInstant >= 0 ? Math.Min(due, _answerInstant) : due,
-                Wires.Bus, _busSeenSeq,
-                SoundEnabled ? Wires.SoundRequest : default, _sreqSeq,
-                default, 0,
-                default, 0);
+            long wakeAt = _answerInstant >= 0 && _answerInstant < due ? _answerInstant : due;
+            if (SoundEnabled)
+            {
+                await WaitFor(
+                    wakeAt,
+                    Wires.Bus, _busSeenSeq,
+                    Wires.SoundRequest, _sreqSeq,
+                    default, 0,
+                    default, 0);
+            }
+            else
+            {
+                await WaitFor(wakeAt, Wires.Bus, _busSeenSeq);
+            }
         }
     }
 
@@ -239,7 +250,7 @@ public sealed partial class SystemControlUnit : Chip
     /// </summary>
     void ConsumeBusRecords()
     {
-        ValueLog bus = Engine.Log(Wires.Bus);
+        ValueLog bus = _busLog;
 
         for (int index = bus.IndexAfter(_busSeenSeq); index >= 0 && index < bus.Count; index++)
         {
@@ -550,7 +561,7 @@ public sealed partial class SystemControlUnit : Chip
 
     void PerformBusCycle(long instant)
     {
-        ValueLog log = Engine.Log(Wires.Bus);
+        ValueLog log = _busLog;
         int at = log.IndexAt(_assertionSeq);
         if (at < 0 || at + 3 >= log.Count)
         {
diff --git a/src/TheST.Machine/Chips/TimersAndEvents.cs b/src/TheST.Machine/Chips/TimersAndEvents.cs
index 6277426..aa625aa 100644
--- a/src/TheST.Machine/Chips/TimersAndEvents.cs
+++ b/src/TheST.Machine/Chips/TimersAndEvents.cs
@@ -14,6 +14,10 @@ namespace TheST.Machine.Chips;
 public sealed class TimersAndEvents : Chip, IGpipPins
 {
     readonly Machine _machine;
+    readonly ValueLog _selectLog;
+    readonly ValueLog _deLog;
+    readonly ValueLog _sintLog;
+    readonly ValueLog _fdintLog;
     readonly SystemControlUnit _scu;
 
     readonly byte[] _r = new byte[0x40];      // the byte register file, index = low address byte
@@ -79,6 +83,10 @@ public sealed class TimersAndEvents : Chip, IGpipPins
         : base(engine, id, "TimersAndEvents")
     {
         _machine = machine;
+        _selectLog = engine.Log(Wires.MfpSelect);
+        _deLog = engine.Log(Wires.De);
+        _sintLog = engine.Log(Wires.SoundFrameEnd);
+        _fdintLog = engine.Log(Wires.FloppyDone);
         _scu = scu;
         Reset();
     }
@@ -138,11 +146,11 @@ public sealed class TimersAndEvents : Chip, IGpipPins
         _ = Run();
     }
 
-    async ValueTask Run()
+    async SimTask Run()
     {
         while (true)
         {
-            ValueLog select = Engine.Log(Wires.MfpSelect);
+            ValueLog select = _selectLog;
             int index = select.IndexAfter(_selectSeq);
 
             if (index >= 0 && index < select.Count && select[index].Instant <= Clock)
@@ -218,7 +226,7 @@ public sealed class TimersAndEvents : Chip, IGpipPins
     /// </summary>
     void ApplyInputs()
     {
-        ValueLog de = Engine.Log(Wires.De);
+        ValueLog de = _deLog;
         for (int index = de.IndexAfter(_deSeq); index >= 0 && index < de.Count; index = de.IndexAfter(_deSeq))
         {
             Record record = de[index];
@@ -235,7 +243,7 @@ public sealed class TimersAndEvents : Chip, IGpipPins
             _deSeq = record.Seq;
         }
 
-        ValueLog sint = Engine.Log(Wires.SoundFrameEnd);
+        ValueLog sint = _sintLog;
         for (int index = sint.IndexAfter(_sintSeq); index >= 0 && index < sint.Count; index = sint.IndexAfter(_sintSeq))
         {
             Record record = sint[index];
@@ -261,7 +269,7 @@ public sealed class TimersAndEvents : Chip, IGpipPins
         // needed #140's two halves under it: the FDC refusing what it cannot do on an empty drive,
         // and the ACSI probe reaching the port instead of the FDC — without them a floppy interrupt
         // during the probe was read as a hard-disk answer nothing could retire.
-        ValueLog fdint = Engine.Log(Wires.FloppyDone);
+        ValueLog fdint = _fdintLog;
         for (int index = fdint.IndexAfter(_fdintSeq); index >= 0 && index < fdint.Count; index = fdint.IndexAfter(_fdintSeq))
         {
             Record record = fdint[index];
diff --git a/src/TheST.Machine/Chips/Video.cs b/src/TheST.Machine/Chips/Video.cs
index 00a7592..0dc0a10 100644
--- a/src/TheST.Machine/Chips/Video.cs
+++ b/src/TheST.Machine/Chips/Video.cs
@@ -30,6 +30,9 @@ public sealed class Video : Chip
     const int PictureColumns = 640;
 
     readonly Machine _machine;
+    readonly ValueLog _groupLog;
+    readonly ValueLog _deLog;
+    readonly ValueLog _mdLog;
 
     readonly ushort[] _colour = new ushort[ColourColumns * ColourRows];
     readonly ushort[] _mono = new ushort[MonoColumns * MonoRows];
@@ -62,6 +65,9 @@ public sealed class Video : Chip
         : base(engine, id, "Video")
     {
         _machine = machine;
+        _groupLog = engine.Log(Wires.Group);
+        _deLog = engine.Log(Wires.De);
+        _mdLog = engine.Log(Wires.Md);
 
         // mono is paper white on black by default
         Array.Fill(_palette, (ushort)0x0777);
@@ -101,11 +107,11 @@ public sealed class Video : Chip
         _ = Run();
     }
 
-    async ValueTask Run()
+    async SimTask Run()
     {
         while (true)
         {
-            ValueLog groups = Engine.Log(Wires.Group);
+            ValueLog groups = _groupLog;
             int index = groups.IndexAfter(_groupSeq);
 
             if (index < 0 || index >= groups.Count)
@@ -117,7 +123,7 @@ public sealed class Video : Chip
             Record delivery = groups[index];
             _groupSeq = delivery.Seq;
 
-            if (Engine.ValueAt(Wires.De, delivery.Instant) == 0)
+            if (_deLog.ValueAt(delivery.Instant) == 0)
             {
                 continue;   // a group outside the window paints nothing
             }
@@ -212,7 +218,7 @@ public sealed class Video : Chip
         // the four words the System Control Unit put on MD0–MD15 at this instant. Four records, not
         // one: the ring's capacity covers four words plus the base, and this is the read that makes
         // `MD`'s floor five rather than one (FINDINGS §10).
-        ValueLog md = Engine.Log(Wires.Md);
+        ValueLog md = _mdLog;
         int first = md.IndexAtOrBefore(instant) - 3;
         if (first < 0)
         {
```

Mechanical `ValueTask` → `SimTask` return-type renames (no behavioural or structural changes):

```text
src/TheST.Machine/Chips/Acia6850.cs         |  2 +-
 src/TheST.Machine/Chips/Controllers.cs      |  2 +-
 src/TheST.Machine/Chips/Disk.cs             |  6 +++---
 src/TheST.Machine/Chips/Floppy.cs           | 22 +++++++++++-----------
 src/TheST.Machine/Corpus/SingleStepBus.cs   |  2 +-
 src/TheST.Machine/Cpu/M68000.SingleStep.cs  |  2 +-
 tools/validation-harness/CpuTestsCommand.cs |  2 +-
 7 files changed, 19 insertions(+), 19 deletions(-)
```

---

## 9. Verification Record (`rd-async-perf` `5a9f8e6`)

| Check | Configuration | Result |
|---|---|---|
| `dotnet build TheST.sln` | Debug & Release (`TreatWarningsAsErrors`) | **0 warnings, 0 errors** |
| Release `Digest`/`ASSERTION` symbol scan (`TheST.Machine.dll`) | Release | **0 ASCII `Digest`, 0 UTF-16 `ASSERTION`/`Digest`** |
| `boot --frames 1400` Debug folds | Debug | `digest_sha256=78e5823b580f61b6c400d0a893dbe34a63366733fbebcd5f78d37dc7df4a50ab`, `stream_sha256=040b1316f18d9efb458951d28cee69df805c68caba722db0ceb477b5dc05d442`, `frames_to_desktop=787`, `instructions=6203510`, `bus_cycles=14730748`, `pops_per_frame=39077.2` (**byte-identical to `main`**) |
| `cpu-tests --corpus mame` | Debug | **317,500 / 317,500 passed, 0 failed, 100.0% exact clocks** |
| `check-scu-trace` | Debug | **PASS** (4,035,452 wakes, `feae75a3…`) |
| `check-mfp-trace` | Debug | **PASS** (129,801 wakes, `fe64fec2…`) |
| `check-video`, `check-disk`, `check-fdc`, `check-controllers`, `check-acia`, `check-sound` | Debug | **All PASS** |
| `cpu-surface` | Debug | **0 divergences from ADR 0015 §1** |
| `G1/G2` synthetic determinism (`run --frames 50` vs `--inject`) | Debug | `run.digest` and `run.stream` **byte-identical (`cmp` exit 0)** |
| `G9` desktop typing (`boot --frames 1400 --type "dir"`) | Release | **PASS** (`g9=pass`, `type_read=20/64,17/69,13/72`) |

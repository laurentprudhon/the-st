# C# on .NET, for a native multiplatform emulator

The emulator is written in C# and runs on .NET 11. Each virtual chip's endless loop is an `async`
method — the compiler, not the author, splits it into a state machine at every `await` — and every
pin read is an `await` that returns on the same stack when the machine time it asks for has already
passed. Continuations are dispatched by a scheduler-owned `SynchronizationContext` that orders them
by machine time, so determinism is a property of the design rather than of the runtime. The artefact
is a native multiplatform application; the browser is not a delivery target.

**Status**: accepted (2026-10-30). Ticket: #2.

## Context

- Ticket #2 asked which language and toolchain the core and host layer use, with **compiles to
  WebAssembly** as one of its binding constraints, and `research/wasm-language-options.md` (40 cited
  sources) plus `research/async-runtime-options.md` (589 lines) as its evidence.
- The evidence had narrowed the field to C11 + Emscripten, then C# as *design oracle, rejected for
  delivery*, then Rust. The dividing property (#17's resolution) is whether a read of an
  already-past instant can complete on the same stack, without a task hop: JS and Dart cannot express
  it at all; C# does it in 0.32 ns; C only by hand-writing the state machines; Rust by hand-driving
  `poll`.
- **The owner then changed the requirement.** Readability and simplicity outrank web delivery. If
  WebAssembly costs toolchain complexity and forces several languages into the project, it goes —
  and the requirement becomes a **native multiplatform application**, with a language that is fast
  and whose *compiler* splits methods into coroutines at each async call.
- That single sentence removes C twice over. C has no compiler-generated coroutines, so it fails the
  async requirement outright; and the price of async in C — a hand-written `switch`/Duff's-device
  layer — is the "write the machinery yourself" cost the owner is refusing. Independently, the WASM
  delivery it would have bought forces Emscripten, a TypeScript shell, CMake, two builds (threaded
  and unthreaded), COOP/COEP hosting and a choice between ASYNCIFY, fibers and JSPI: three
  languages' worth of surface for one emulator.
- Dropping the browser **inverts the platform half of the evidence**. Every language disqualified
  for browser threading — C#, Go, Swift, Kotlin — is unremarkable on native, where threads are a
  solved problem. What still binds is the async requirement, speed, readability, cross-platform and
  one language.
- The 0.32 ns figure that disqualified nothing and recommended nothing in the browser is now a
  number for the real target: it was measured on desktop CoreCLR with the JIT (1e8 awaits of an
  already-completed `Task` in 32 ms, .NET 11 preview 7), which is exactly the configuration this ADR
  ships. The 1.91 ns it replaced is also inside budget, so the decision does not stand or fall on it.
- **The wire-event rate rests on a ruling, not on a placeholder.** The 10⁵ crossings/frame the browser
  research assumed is gone: at ~10⁴ per frame it was already an order of magnitude too high, and the
  owner's ruling that **the DMA parts of the video and audio streams are internal to the RAM memory
  subsystem** cuts it again to **10²–10³ crossings per frame** — the residual of interrupts, timer
  expiries, DMA-active clocking and bus-arbitration control (`research/pin-event-rate.md`, correction
  at the top; the exact residual is #6's catalogue to fix). Those figures are derived, not traced —
  the measurement path was blocked in this environment — but their order of magnitude is not in doubt,
  and the consequence is that **crossing density is not what constrains this design at all**. What
  does is the memory subsystem's fetch deadlines, which are computable in advance from counters.

## Decision

- **One language: C#.** Core, device models, host layer and UI are all C#. There is no second
  implementation and no second language in the program.
- **UI toolkit: Avalonia**, driven as a normal desktop application with one custom control for the
  emulated screen, whose content is a raw framebuffer blitted into a `WriteableBitmap` at frame rate.
  Avalonia covers Windows, Linux and macOS from one codebase under MIT, and supplies the parts that
  are real UI work rather than emulation: the TOS-image picker at first run, floppy images, a menu
  bar, scaling and settings. An OpenGL control is the reserve if the blit measurably cannot hold
  50 Hz; it is not the plan. Accepted cost: XAML is a markup dialect on top of C#, so the declarative
  layer is new syntax even though no second *language* enters the program.

  > **Amended — 2026-12-10 ([#12](https://github.com/laurentprudhon/the-st/issues/12), ADR 0020).** The
  > **language** decision above stands untouched — one language, one implementation. The **UI clause** does not:
  > there is no Avalonia control, no `WriteableBitmap` blit and no desktop window. The owner's words: *"i changed
  > my mind, i want to implement the emulator as a .NET 11 command line program serving the UI as a web app on
  > local port 8080. this way i can reuse the UI when running an alternative WASM version of the emulator (which i
  > prototyped before)"*. The host is that CLI; the UI is a page it serves on `127.0.0.1:8080`, and the same page
  > is the UI on every platform. What survives from this bullet is the *shape* of the screen's path — one custom
  > surface that receives the committed picture at frame rate, with a GPU path held in reserve — now `canvas` 2D
  > with WebGL in reserve, and the integer-zoom rule of `design/host-layer.md` §5.
- **Runtime: .NET 11**, which brings runtime-async — `async`/`await` lowered into the runtime rather
  than into a compiler-generated struct, keeping frames on the stack instead of boxing them. This is
  an STS release; the project accepts a .NET upgrade every two years in exchange for the fast path.
- **Async mechanism: `async`/`await`, one state machine per virtual chip.** A chip is an endless
  `async` loop. An output-pin change is a write request stamped with machine time; an input-pin
  sample is `await pin.Read(t)`.
- **The synchronous fast path is the invariant.** A read at machine time `t`, issued at `now >= t`,
  returns its value on the chip's own stack: no suspension, no queue insertion, no scheduler round
  trip. A read at `t > now` suspends the chip and registers a wake-up at `t`. This is what makes the
  architecture affordable, and it is the one line of the design every later ticket must preserve.
- **Continuations are dispatched by a scheduler-owned `SynchronizationContext`, never the default
  `ThreadPool`.** The context orders continuations by `(machine time, emitter sequence)` — two keys, the
  third having been removed on 2026-11-06 (ADR 0007: the machine has no hardware priority table) — so two
  continuations stamped with the same instant always run in the model's order, not the runtime's.
  Determinism is a consequence of the queue's ordering, not of luck in thread scheduling.
- **One scheduler thread; T=1 ships first.** No thread per chip; worker threads are added only once
  the determinism tests are green, as a fixed pool executing compute-in-parallel / commit-in-order.
- **Delivery: native multiplatform.** Windows x64, Linux x64 and macOS arm64, published as
  self-contained JIT builds so no .NET installation is required. x64 macOS is not a target.
- **No NativeAOT.** AOT removes the JIT that inlines `TransparentAwait` and constant-folds the status
  test into the 0.32 ns fast path. Choosing it would quietly undo the reason for .NET 11.
- **Oracle role stays external.** "What should this do?" is answered by running Hatari, Steem SSE or
  NeoST — the three vendored emulators, per `GLOSSARY.md`'s *Oracle* — not by a second implementation
  of our own. The C# prototype the earlier research recommended as a design oracle is therefore not a
  deliverable; the walking skeleton is the first artefact.
- **WebAssembly leaves the map.** This is a scope change, not a language preference, and it is
  recorded here because two tickets were charted on it.

  > **Amended — 2026-12-10 ([#12](https://github.com/laurentprudhon/the-st/issues/12), ADR 0020).** *"Leaves the
  > map"* still holds for **this** map: a browser build is a later effort and no ticket here charters it. It no
  > longer holds as a property of the product. The owner's matrix is *"the emulator is built for 3 platforms :
  > Windows/Linux => .NET 11 CLI + web UI, web => WASM core + the same web UI"*, so the seam is specified so a
  > browser backend drops in without touching the page (ADR 0020 §2; falsifier in #12's record). The reasoning
  > that dropped the browser in November — a second language and its toolchain — no longer applies to a C# core
  > already measured inside a page (#170: both folds byte-identical, NativeAOT-LLVM 14.46 ms a frame against Mono
  > AOT's 23.69 ms).

## Consequences

- **#7 (scheduler):** the scheduler *is* the `SynchronizationContext`. Its per-read cost is now a
  number the walking skeleton measures in situ rather than a microbenchmark we assume. The
  three-key ordering, the lazy time advance and the coalescing question are unchanged — but the
  "how does a chip's thread wait and advance" sub-question dissolves: there is one thread until
  T>1 is earned. The owner's ruling that video and audio DMA are internal to the memory subsystem
  reshapes what the scheduler is *for*: it orders **crossings**, which are 10²–10³ per frame, while
  the memory subsystem owns **RAM and the video and sound fetch streams** and schedules them
  internally from counters. Being a *client* of memory service is not membership: the 68000 is a
  separate virtual chip that the memory subsystem serves, and whether the Blitter sits inside the
  memory subsystem or beside it is exactly what the partition (#5) has to decide. So the scheduler is
  not a bus arbiter with a two-queue split; it is a small ordered queue of wire events for control signals,
  and the machine's expensive timing lives inside one chip, wherever that chip's boundary falls.
- **#8 (thread topology):** has no browser subject left. It becomes a *native* prototype — cost per
  suspension through the custom context, the share of reads that complete synchronously, and
  topology sensitivity on a pool of 1/2/4/8 threads — and it loses the COOP/COEP question entirely.
- **#10 (walking skeleton):** built with the `dotnet` SDK, in C#, T=1, obeying the fast-path
  invariant. It is also the first in-situ measurement of the async cost, which makes it the ADR's
  test rather than only its demonstration.
- **#12 (host layer):** native host layer in Avalonia — window, framebuffer blit, audio device, input
  capture, frame pacing. The COOP/COEP and asset-size fog disappears; "the fate of the native build"
  is settled: native is the only build.
- **Determinism:** continuation order is a function of machine time, never of when the pool runs a
  continuation. Two runs of the same demo must produce identical state; that is testable and #11
  should test it.
- **GC on the hot path, accepted.** Managed heap, structs and no allocation in the pin-read path;
  a `Task` allocates only when it genuinely suspends, which is the rare branch by design. GC can cost
  *frame pacing*, not correctness — machine time never advances on host time (ADR 0001, §10.3 rule 7).
- **Vocabulary:** "virtual chip", "signal crossing" and "machine time" were already fixed; this ADR
  adds no term, but it does fix the words for the mechanism — a pin read either *returns* (fast path)
  or *suspends* (await), and "the scheduler" is the thing that owns the context, the queue and the
  clock, not a group of threads.

## Considered options

- **C11/C17 + Emscripten, with a hand-written coroutine layer.** The browser survey's #1, and the only
  stack where threaded browser builds are boring. Rejected: it fails the owner's requirement that the
  *compiler* split methods into coroutines, and its WASM delivery is precisely the toolchain
  complexity and multi-language surface that the requirement change exists to remove.
- **Rust.** Same compiler-generated state machines, no GC, ~200 ns task switches. Rejected: the async
  model is poll-based — the author drives the future — and `async` plus the borrow checker over ten
  chips sharing a bus is the steepest readability wall of the field, against a project whose stated
  value is readability. **Named as the alternative if the language is ever reopened** (see falsifier),
  because it is the only other candidate with compiler coroutines and no GC.
- **Swift.** Right async model, weakest Windows story — a "multiplatform" requirement it fails.
- **Kotlin (JVM) with coroutines and Compose Desktop.** Compiler coroutines, but a JVM and a second
  ecosystem dragged in for the UI, and GC behaviour harder to reason about at frame granularity.
- **Go.** Goroutines are not compiler-split coroutines at async call sites, and it was disqualified
  for native reasons too weak to overcome the fit.
- **Dart, JavaScript/TypeScript, Zig, Mojo.** Each fails a hard constraint: `await` structurally
  cannot take a synchronous fast path (Dart, JS), no async at all (Zig), no WASM (Mojo) — and with
  the browser gone, JS/TS has nothing left to recommend it as the core language.
- **.NET 10 LTS instead of .NET 11.** Rejected by the owner: takes the 1.91 ns fast path instead of
  0.32 ns. Kept as the *fallback*, not a reversal: if runtime-async does not ship usable, we stay on
  .NET 10 and change nothing else in this ADR.
- **.NET MAUI as the UI toolkit.** Rejected on a platform fact: MAUI's supported targets are Android,
  iOS, Mac Catalyst and WinUI. Linux exists only as experimental, Microsoft-unsupported community
  backends (MAUI Labs GTK4, `open-maui/maui-linux` over SkiaSharp), so it cannot carry a Windows +
  Linux + macOS requirement.
- **Silk.NET + ImGui, or SDL2 via SDL2-CS, as the UI.** Both give better raw rendering control and
  both push menus, file dialogs, scaling and settings onto us — the parts that are ordinary UI work
  and should not be re-invented for a single-window emulator.
- **Uno Platform.** Covers Linux through Skia like Avalonia, but is heavier and more opinionated than
  a one-window emulator justifies.
- **NativeAOT publishing.** Rejected: removes the JIT whose inlining produces the fast path.
- **Native core plus TypeScript UI.** The shape WASM forced. Rejected with the browser: it is the
  two-language split the requirement change exists to eliminate.

## Falsifier

Two different failures, kept separate on purpose:

1. **The mechanism reopens** if the walking skeleton measures an already-satisfied pin read at more
   than **~20 ns in situ** (not in a microbenchmark), or if two continuations stamped with the same
   machine time ever run out of the `(time, priority, emitter)` order under load. The language is
   still right; the dispatch mechanism is not — replace `async`/`await` with hand-written state
   machines in C#, keep everything else in this ADR.
2. **The language reopens** only if the synchronous path exceeds **~100 ns**, or if GC pauses
   demonstrably cost frames in the walking skeleton. The named alternative is then **Rust**.
3. **The wire-event rate does not reopen anything.** The number from ticket #18 ("Measure the real
   pin-event rate in a reference emulator") sizes the scheduler — how often a chip must suspend
   versus return — and sets #7's batching question. With a synchronous fast path, a wire-event rate ten
   times higher changes the scheduler's design, not the language.
4. **A .NET 11 runtime regression is not a falsifier.** Runtime-async is available to this machine and it
   is 23 % of the frame (revision of 2026-11-15, below), so the fallback this clause once authorised —
   staying on .NET 10 — is not a path this project would take. A regression in a later .NET 11 runtime is
   met by **pinning the last working 11.x**, not by reopening the language: the reopening conditions are
   clauses 2 and 3, and a runtime's own regression is neither.

## Notes on evidence

- The 0.32 ns and 53 ns figures are microbenchmarks on desktop CoreCLR (.NET 11 preview 7), not an
  emulator. **Unverified in situ** — the walking skeleton is the measurement that settles it.
  *(Corrected 2026-11-07 by ticket #8: the 0.32 ns is the loop, not the await, and the in-situ fast
  path is 6.8 ns. See §Revision — 2026-11-07.)*
- No C# emulator of comparable complexity exists to point at; no multithreaded Atari ST emulator
  exists in any language in the browser, and none is claimed here for the native case.
- The claim that Emscripten's threaded builds are stable, and the ranking of every rejected language,
  rest on `research/wasm-language-options.md` and `research/async-runtime-options.md`. Those two
  documents keep their value as the record of *why the browser path was abandoned*, not as evidence
  for this decision.
- Ticket #2 cited a ticket *"Zero-cost suspensions"* that was never filed. The concept is the
  synchronous fast path, and it was folded into #17's resolution; no separate ticket is created.

## Revision — 2026-11-06

Ticket #7 removed the third ordering key. Continuations are ordered by `(machine time, emitter
sequence)`; there is no hardware priority to order by, because the machine has none (ADR 0007). The
sentence above is amended in place; nothing else in this ADR changed — the fast path, the
`SynchronizationContext`, one scheduler thread and the delivery targets stand as written.

## Revision — 2026-11-07, ticket #8

Ticket #8 measured the mechanism natively (`tools/suspension-bench/`, results in
`research/suspension-cost.md`) and the owner ruled on the topology. Four statements above are amended
here; the status stays `accepted`.

- **The 0.32 ns anchor is the loop, not the await.** Reproduced on the project's toolchain: the same
  bare `async` loop with the `await` removed costs 0.37 ns/iteration, and a completed await costs
  **2.31 ns net** under compiler-generated state machines — the default build, and the shipping
  configuration. With runtime-async switched on (`-p:Features=runtime-async=on`; a Roslyn feature flag,
  no SDK property; verified by `AsyncHelpers` in the IL) the completed await folds away — **0.01 ns
  net** — and the total lands at 0.38 ns. So the ADR's figure is right *for a runtime-async build* and
  overstates the default build by 7×. Neither reading approaches the 20 ns falsifier.
- **The 53 ns yield does not reproduce** on the target hardware: 289 ns (compiler state machines) and
  362 ns (runtime-async) on a 4-vCPU container with a busy pool. It was a desktop thread-pool post; it
  is not a design budget and should not be quoted as one.
- **The in-situ fast path is 6.8 ns per synchronous read** — 21× the microbenchmark and still 3× under
  the falsifier. The gap is the mechanism, not the language: the fast path is this project's own struct
  awaiter, whose `IsCompleted` compares the read's instant against the chip's clock, so it never enters
  the runtime's async machinery. Runtime-async does not move it, and a suspension costs 213 ns.
- **Topology ruled by the owner, 2026-11-07: T=1 ships and the worker pool is not on the roadmap.**
  The measurement behind the ruling: a naive fixed pool (chips on their own threads, every scheduler
  touch under one lock) gave 1.22 → 0.95 ms/frame at T=2, nothing at T=4 and 2.4× *worse* at T=8 on
  4 vCPUs, while removing the only argument this design has for same-instant order. The pool is
  unearned, not forbidden: it returns only if #10/#18 show a frame over ~25 % of the 20 ms budget at
  T=1, or if #11 finds a T=1 digest divergence a commit-in-order pool cures.

Frame cost at the ADR's own 10²–10³ crossings per frame after the DMA correction: **0.1–1.1 ms of a
20 ms frame**, with no gen2 collection and ≤0.019 ms of GC pause per frame at the highest density
swept (10⁴).

## Revision — 2026-11-15, ticket #65 (L1): the runtime-async sentence, tested on the machine

The falsifier above (*"if runtime-async proves unavailable or unhelpful, we stay on .NET 10 and change
nothing else"*) has now been run against the emulator rather than against a microbenchmark, and it
reads **false in both halves**:

- **Available.** The machine binds it with nothing opted out: `-p:Features=runtime-async=on` on
  `11.0.100` (a Roslyn feature flag, verified by `AsyncHelpers` in `TheST.Machine.dll`), 45
  compiler-generated async state machines down to 1 — and the one left is an iterator, not a frame. No
  method needed `[RuntimeAsyncMethodGeneration(false)]`, and `TreatWarningsAsErrors` stayed green.
- **Not merely helpful: it is 23 % of the frame.** Six adjacent alternating Release pairs, 800 frames,
  on `cdcd9e8` + the two property lines: **16.01 → 12.29 ms a frame (−3.72 ms, 6/6 pairs)**,
  `alloc_mb_per_frame` **10.42 → 7.93**, `gc_ms_per_frame` 0.17 → 0.12, with every machine counter and
  both folds (`6e657033…` / 10 801 967, `e0ca9570…` / 10 801 251) byte-identical. Per bus cycle, on the
  CPU's own trace: **400.2 → 169.9 ns**. The gate reads **31 ok / 1 FAIL**, G8 at **12.42 ms**.

So the sentence's premise is measured out, and the fallback it authorises is not the one this project
would take. **This revision records the measurement; the sentence itself is the owner's decision**, as it is
a language/ADR question and not a performance one. On 2026-11-15 the owner **restated it** rather than
struck it: clause 4 now says a runtime regression is met by pinning the last working 11.x, so the guard
against a .NET 11 miss survives while the falsified condition (*"unavailable or unhelpful"*) does not. What the measurement does settle is that .NET
11's runtime is not a bet any more — it is the largest single perf result the project has landed, and it
cost the source nothing (FINDINGS §19).

## Revision — 2026-12-04, tickets #167 and #168: the coroutine is the project's own builder

The 2026-11-15 revision recorded that .NET 11's runtime-async was worth 23 % of the frame. This
revision records what replaced it, on the owner's ruling (Decision 1A, 2026-12-04): the machine's
`async` methods return `SimTask`/`SimTask<T>`, a `[AsyncMethodBuilder]` pair in
`src/TheST.Machine/SimTask.cs`, and `<Features>runtime-async=on</Features>` is gone from the project
file.

- **What it is.** `ISimContinuation` replaces `Action`, so no delegate is allocated on a suspension;
  `ISimAwaiter` replaces `ICriticalNotifyCompletion` on the awaiters the engine hands out, so a struct
  awaiter is never boxed; and each `async` method's state machine lives in a pooled
  `Box<TStateMachine>` drawn from an intrusive free list per state-machine type. The source stays
  ordinary `async`/`await` — the only visible change at a coroutine is its return type.
- **What it measured.** #168's six alternating Release pairs, `boot --frames 1400`, `frame_n = 936`,
  against the `#166`-corrected parent: **−3.75 ms overall / −4.10 ms on the desktop (6/6)**,
  10.45 → 6.72 ms overall, `alloc_mb_per_frame` **10.56 → 0.00**, `gc_ms_per_frame` 0.16 → 0.00, with
  both folds, every machine counter and 317,500 / 317,500 MAME instructions unchanged.
- **The pool is process-wide, on purpose (Decision 2A).** `s_free` and the pending-continuation slot
  are plain statics: **one `Machine` at a time per process is the documented assumption**, and
  `[ThreadStatic]` measured +0.41 ms a frame (6/6) for a parallel-multi-machine isolation that no test
  path needs. Two machines run concurrently on two threads would corrupt both pools. That is the
  trade, written here rather than discovered later.
- **The cold-start cost is real and bounded.** The builder generates about 121 distinct state-machine
  types per process, so Tier-0 → Tier-1 compilation over the first ~50 frames costs ~0.15 s once. The
  study's cold-start window (`--frames 60`, both sides with `--ring` guarded) read 14.70 ms a frame
  against the parent's 16.12 for the full landing; the cost belongs to this lowering and does not
  compound. Steady state is the number the gate measures, after one warm-up frame.
- **The ADR's own sentence is unchanged.** .NET 11 remains the runtime — the language, the GC and the
  toolchain are still the bet — and the falsifier's resolution (pin the last working 11.x on a runtime
  regression) still stands. What changes is only how *this project's* assemblies lower `async`.

# Attributing a frame delta inside one tree when there is no profiler

There is no `dotnet-trace`/`perf`/`dotnet-counters` on this box. To find where a branch's extra
milliseconds sit before running the alternating pairs, attribute them with **temporary early-return
stubs in the hot method** — `if (instant >= 0) return;  // ABLATION` at the top of a `Paint`/emit
loop or of the whole advance function, rebuild, measure, revert — never with counters or timers added
to the tree.

- **Measure CPU time, not wall time, for these quick reads.** A scratch Release console app that
  references the worktree's `TheST.Machine.csproj`, boots the colour ROM and times fixed frame
  buckets with `Process.GetCurrentProcess().TotalProcessorTime` (min over three tries) separates a
  0.4 ms stub from a 0.1 ms one; `Stopwatch` on a shared host swings ±0.5 ms run to run. Run the
  identical probe against a detached parent worktree (`git worktree add --detach <dir> origin/main`)
  in the same session to get the baseline — the absolute number means nothing without it. The probe
  only needs `LoadRom`, `Start`, `Engine.Run(t)`; it does not need the harness.
- **Time frames after the desktop landed.** On the colour EmuTOS boot that is roughly frames
  1000–1360 (desktop near 864–939 depending on the tree). Mid-boot frames run a different screen
  path (mono plane latch, other mode), so a stub of the desktop low-res paint path reads zero there
  and tells you nothing about the desktop cost.
- **A stub that changes nothing says the path is not taken — check the fast path's guard.** A bulk
  emitter gated on a flag that is only true for one instant after a reload (e.g. `_loadStages == 0`)
  is dead code on the real workload: stubbing it or ablating it returns the same frame time, and
  the fix is to relax the gate (the loop must then replicate the per-pixel rules exactly) or delete
  the path. After opening a gate that changes which loop paints pixels, re-run the picture checks
  (`check-picture`, `check-palette`, `check-beam`, `check-video`) — a fast emitter is only safe when
  it reproduces the slow path's reload and missed-reload rules per pixel, and those checks compare
  the committed face against the screen's bits.
- **Keep the pipeline's fields in locals across a loop that calls out.** A per-pixel loop calling a
  method on another object cannot keep the chip's fields in registers across the call; hoisting
  counter/bit/stage into locals and writing them back once at the end is the cheap win. A palette
  mirrored pre-rotated (a `ushort[16]` table updated on every palette write) beats calling
  `Rotate()` per pixel.
- **Order of magnitude on the beam-raster tube:** per-pixel emission plus `Tube.Paint` was ~0.85 ms
  of a 4.35 ms desktop engine frame (paint ≈ 0.43, emission loop ≈ 0.42, tube/raster bookkeeping
  ≈ 0.30). A face three times the old size also costs per frame that the parent never paid; price a
  tube/face change against the parent before landing, not at the gate.

- **Read the call and batch counts before trusting a split — a counter is cheap, a timer in the
  hot method is the measurement.** Temporary public counters (`bulkCalls`, `runFlushes`, pixels
  emitted; print them from the probe after the timed frames) say which path paints and how big a
  batch is: `bulkPixels / groupFlushes` = pixels per `PaintGroup` call. Two
  `Stopwatch.GetTimestamp()` pairs inside a method entered ~19 000 times a frame cost ~0.16–0.4 ms a
  frame of their own and made the vector and scalar gather read identically — the timer was the
  measurement. Calibrate: a body that reads ~90 ns for 15 pixels is timing the reads.
- **An ablation must keep the emitter's state machine intact — stub only the side effect.**
  Replacing the bulk loop with `_nextPixelTick = limit; return;` left counter/bit/load stages behind
  their model and the run got *slower* than the full build (5.0 → 6.1 ms, parent flat) because the
  emulated path drifted. Comment out the store/paint call (keep every field update and the tick
  arithmetic), or gate the call on an impossible condition (`if (tube is not null && tick < 0)`) so
  the code still compiles and runs with the same state.
- **A batched paint only pays when both the call count and the per-pixel store count drop.**
  A 16-pixel run buffer + `Tube.PaintGroup` (64 000 `Paint` calls → 4 000 calls of 16) cut the paint
  part 0.43 → ~0.2 ms; the `Vector128` index gather (portable `System.Runtime.Intrinsics`,
  `Vector128.IsHardwareAccelerated` guarded, scalar loop as the fallback) measured neutral at that
  batch size and was **removed again** — keep the scalar gather. The floor is the cell stores
  themselves: packing the painted flag into bit 15 of each 0RGB cell (bits 12–15 are free) drops the
  parallel `_painted` byte array, turns a 4-tick pixel into one 64-bit store (2-tick into a 32-bit
  one) and leaves `Project`/`CaptureField` to mask `& 0x0FFF` on read; `FillUnpainted` tests the flag
  in the cell. Write that store via `MemoryMarshal.GetArrayDataReference(array)` +
  `Unsafe.WriteUnaligned(ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref cells, dst)), word)` —
  `RuntimeHelpers.GetArrayDataReference` does not exist on this TFM and `Unsafe.WriteUnaligned` has
  no `ref ushort` overload. After that plus a cached DE cursor (below) the branch read
  ~0.55–0.7 ms over the parent's 4.0–4.1 ms desktop frame (PaintGroup ~0.2, emission loop ~0.2,
  tube/raster bookkeeping ~0.15–0.2), a real cut from ~0.9–1.0 but **not yet** the parent + 0.3 ms
  bar — quote a partial cut as partial, never as a pass. Expect a small winner to vanish under the
  host's ±0.15–0.5 ms swing unless parent and child are interleaved in the same minutes; the probe's
  min-CPU on both sides is enough to see a 0.2 ms part under a stub, never to settle a 0.05 ms one.
- **A `ValueLog` cursor read is a scan from the tail, and a hot loop does it twice an event.**
  `IndexAfter`/`IndexBefore` walk back from the newest record, so `ApplyDeUpTo` + `NextDeInstant`
  called on every emitted stretch is ~15 000 linear scans a frame. Cache the record's index beside
  its sequence (`int _index`) and trust it only while `log[index].Seq == _seq` — a ring trim shifts
  indexes, so the sequence check is what triggers the fallback to the old search (unchanged), and
  the field must be reset beside the seq in `Launch`. Hits are O(1).
- **Stub the arithmetic alone to learn whether arithmetic or control dominates.** When the total
  emission cost is ~0.6 ms and five differently shaped rewrites of the colour gather all read
  neutral (per-pixel scalar, a 16-pixel run buffer, a portable `Vector128` gather, nibble lookup
  tables that resolve 4 pixels a lookup, 512-long runs painted once per window), stub the gather
  itself (leave the run stale, timing only): it saved ~0.1 ms. The rest is per-entry control flow —
  `AdvancePixelClockBefore`/`EmitLowBulk` entries, the once-per-16-pixels wrap pixel, one paint call
  per block — so stop optimising arithmetic and either restructure the control or report the
  plateau. **Revert a measured-neutral shape before the next experiment**; stacking neutral code
  only makes the next ablation harder to read, and the owner asked for exactly that (behaviour
  byte-identical, checks green, gain nil → `git checkout -- <files>`, say so, move on).
- **Prove a new fast path fires before reading its measurement — a guard that never passes reads as
  the baseline.** A held-block path whose guard tested `_nextPixelTick == g` took 0 hits, so its
  "neutral" number was just the old path. The steady state at `ProcessGroup(g)` entry stands one
  group behind: `_nextPixelTick == g − 64` (that pending group's wrap pixel), counter 15, bit ≥ 16,
  four words staged in IR (`_loadStages == 0xF`), and each group's 16 pixels are emitted during the
  *next* group's record. Print a hit counter from the probe (temporary public long on the chip);
  3 801 a frame (95 % of reloads, 5 165 991 over the probe's 1 359 frames vs 5 438 944 reloads) was
  the confirmation that the path was live.
- **A held block must stay lazy — pixels are emitted up to an event's instant, never ahead of it.**
  Resolving a reload's 16 colours at the group record is fine only if the cells are painted on flush
  (`AdvancePixelClockBefore` top, `AdoptLine`, `SealField`): a palette or mode store at instant T
  advances the clock first, so the block must split at T — paint the prefix (`n = (T − 1 − start)/4
  + 1` pixels), keep the full-release state when `n == 16`, otherwise hand the rest of the reload
  back to the general path with `_pixelBit = n`, `_pixelCounter = (15 + n) & 15`,
  `_nextPixelTick = start + 4n`. **Re-check DE at flush**: the SCU is a separate coroutine and may
  append a DE edge for an instant inside the block after the group record exists — the fast path
  tests `_deLevel` and `NextDeInstant() > lastPinTick`, the flush drops the pixels where DE is low
  and counts `PixelsEmitted` only for DE-high ones (the counters are in the digest). The redesign
  fired 3 801/frame and moved the desktop branch ~4.65 → ~4.55 ms (delta over parent ~0.5, still
  above +0.3); what remains is ~125 ns a group (16-pixel colour loop, one `PaintGroup`, the DE
  cursor checks at creation and release, `md.IndexBefore`).
- **When the frame is a plateau, stop producing variants and take the ruling.** After the held
  block, three further cuts — nibble tables for the block's 16 colours, a DE-log sequence mark that
  skips the release-time DE re-check when no record arrived since creation, and an inlined
  `Tube.PaintLow` store loop with a prebuilt spread word per colour — each verified
  byte-identical and each measured neutral inside the ±0.15 ms probe swing; all three were reverted
  to keep only what pays. Clean interleaved numbers on that tree: branch 4.57–4.70 ms against
  parent 4.00–4.03, delta ~0.57 ms over a +0.3 bar, with the residual being the flat scalar cost
  of tick-accurate emission (colour bits, cell stores, per-group pipeline state). Report the
  plateau with those numbers and recommend a G8 ruling or a named model-level change rather than
  another inner-loop rewrite.
- **Reach for exact counters first; timers are a ranking, not a split.** When several paths share a
  delta, add temporary `public static long` counters (calls, hits, batch sizes, scan steps) plus
  method-level `Stopwatch.GetTimestamp()` wrappers, print them from a scratch probe command after
  ~120 timed frames, then `git checkout -- <files>`. The counters are exact; the timers only order
  the pieces, because ~40 000 timestamp pairs a frame took a 4.55 ms desktop frame to 8.7 ms and
  suppresses the inlining it is pricing — subtract nothing, compare against the uninstrumented
  probe. On the beam-raster desktop the probe read, per frame: 4 000 `ProcessGroup` calls, 3 800
  block hits, 3 800 releases, 4 616 `AdvancePixelClockBefore` calls, 200 general `EmitLowBulk`
  calls, **3 000 `EmitOne` pixels** and 200 run flushes; `md.IndexBefore` took **0** scan steps
  beyond the newest record (the group record is the newest MD entry, so the data-bus scan
  hypothesis died on the first comparison — the 3 000 `EmitOne` pixels, emitted on the inter-window
  stretches because the fast-forward needs `_loadStages == 0`, is the one unretired lead the probe
  found).
- **A reverted instrumentation leaves a scratch probe that no longer compiles — read the build
  line, not the run's output.** After `git checkout -- src/...` removed the counters, the probe's
  `dotnet build` failed and the stale (instrumented) binary still ran and printed a plausible
  5.4 ms. Check `Build succeeded` (or clear the probe's `obj/`) before quoting it.
- **A paint-path change is witnessed by the picture checks, not the boot folds.** A
  behaviour-preserving Shifter/`Tube` edit keeps the 300-frame `digest_sha256`/`stream_sha256`
  identical on both monitors while it can still break the face on synthetic cases — the folds cover
  records and bus traffic, not pixels. Take the digest pair as the "no record moved" half and
  `check-beam`, `check-picture`, `check-palette`, `check-video`, `check-video-oracles` as the "same
  picture" half; a restructured pipeline failed `check-beam`/`check-picture` with the digest pair
  unmoved.
- **Lengthening the Shifter's emission stretches needs the reload ordering rule.** `IR` is read only
  at a pixel-counter wrap, so a wrap pixel at tick W must see exactly the loads whose instants are
  ≤ W and none after; a load may be hoisted earlier only when no wrap pixel stands between, and a
  break-out that loads the remaining words "now" must still load all four in order (the first cut
  broke out without them — the synthetic picture benches caught it, the boot digest did not).
  `ProcessGroup` stepping at every word instant (16 ticks = 4 pixels) caps the batch; running to the
  next wrap pixel (or the group tick) gives runs of one reload — width exactly as wide as the wrap
  rule allows.

## The screen buffer a host frame needs

`FrameSurface.PixelBytes` is `Columns * Rows * 4` (RGBA8). When the picture's dimensions change (the
tube face is 1024 × 758 colour / 896 × 555 mono instead of the old 840 × 284 / 736 × 501), every
caller that pre-allocates a pixel buffer must grow with it: `Mailbox.TryTake` returns `false`
(leaving `surface` default) whenever the destination is smaller than the surface, and a harness row
that simply gets no frames reads as a behaviour regression (a boot that "hears no sound", a
"newest frame" check failing with `0 taken, N was the newest`). Grep the harness for the old size
literals (`960 * 1024`, `1_536 * 1_024`, `840 *`, `736 *`) after a face change.

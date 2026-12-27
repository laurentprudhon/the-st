# What proves the timing model — the validation plan

The operational answer to ticket [#11](https://github.com/laurentprudhon/the-st/issues/11): what
"the walking skeleton proves the timing model" *means*, which instruments carry it, which rows gate a
run, and which are manual or deferred. #10 builds against this file and interprets nothing.

Ruling: ticket #11, 2026-11-09 (owner's answers, quoted in the ticket's resolution comment). The
instrument contracts are fixed elsewhere and not re-decided here — the per-instant digest and its
allow-list in [ADR 0008](../docs/adr/0008-the-schedulers-rules.md) §6, the assertions in §5, the
integral sample counts in [ADR 0001](../docs/adr/0001-one-oscillator-one-time-domain.md), the
retention watermark in [ADR 0004](../docs/adr/0004-wires-are-append-only-value-logs.md) (Revision
2026-11-07), the acceptance test in [ADR 0010](../docs/adr/0010-tos-image-provisioning.md).

No ADR 0011. Every row below traces to an accepted ADR clause or to a rate in
[`crossings.md`](crossings.md); a decision with no alternative worth recording is a checklist, and any
future session re-derives this checklist identically from those documents.

CI is permanently offline (ADR 0010). **"Automated" means a script in this repository, run by hand**,
whose exit code is the verdict. There is no hosted pipeline, now or later.

## 1. The two axes, and why one is not enough

The **digest** proves the machine took the same path twice. It cannot prove the path is an ST's: a
model whose VBL runs at 60 Hz, or whose frame is 599 000 ticks, produces two byte-identical digest
streams and is still wrong. Determinism is consistency, not fidelity.

The **anchors** prove the path is shaped like the machine's: the clock arithmetic is the one
ADR 0001 chose, the beams and the timers fire at the catalogue's rates, and an operating system
written for real hardware runs to its desktop on it. None of them proves the model is *reproducible*.

So the pass criterion is the conjunction. A run passes when **every gate row in §3 passes**, and no
row may be waived by "it boots" or by "the digests match".

## 2. The instrument

One artefact, `tools/validation-harness/` — a headless runner with no Avalonia, no window, no host
clock inside the machine:

- boots one `roms/emutos-1.4/etos256<lang>.img` (the 18 images, the manifest and `LICENSE.txt` are
  #10's packaging job; the language is fixed by argument so a run is reproducible),
- runs exactly `N` emulated frames (default: enough to reach the desktop and then 100 more),
- writes the run's files into `runs/<stamp>/`: `run.digest` (the per-instant fold stream, one hex word
  per batch, identity included) and `run.stream` (the same batches folded **without** the record's seq —
  the witness a queue-contents change must leave byte-identical, #39), `run.batches` and `run.tail` (the
  sparse instant index and the last eight batches' records, for reading a mismatch), `run.state` (the
  probe values: committed registers and logs, plus the OS variables named in G6), and `run.report` (one
  page — the §3 tables with measured values filled in),
- is driven by `scripts/validate.sh`, which runs the gates, prints the report and exits 0 or 1.

> **Note — 2026-11-11** (ticket #10, delivered). The packaging is in the tree: the 18 PAL images, the
> source tarball and `LICENSE.txt`, 19/19 verified against `roms/emutos-1.4-manifest.json`. The run's
> language argument defaults to **`uk`** — the fallback image ADR 0010 names, and the one §3's
> `_deskstart 0x00e2b394` quotes. G6's addresses are **per image** (`_deskstart` is `0x00e2b4b4` in
> `fr`, `0x00e2b408` in `de`), so the harness reads them from the booted image's own `.sym`;
> `_nvbls` (`$454`) and `_gl_apid` are common to all 18.

Two build configurations, deliberately:

| Build | Used by | Why |
|---|---|---|
| **Debug** | G1–G7 | the assertions and the digest exist only here (ADR 0008 §6: "debug builds and the test harness only — never release") |
| **Release** | G8 only | a frame time measured with per-instant assertions on is a measurement of the assertions |

Frames are **never compared**. Digest equality implies equal records, equal values and therefore equal
pixels, because the output stage is a pure function of committed state; a frame hash would add a
second way to fail and no coverage. The only pixel-level evidence is the owner's eyes, once (M1).

## 3. The gate

`scripts/validate.sh` runs these in order and stops reporting a pass if any fails.

| Row | Assertion | Instrument | Pass condition | Failure it catches | Status |
|---|---|---|---|---|---|
| **G1** | Same image, twice, byte-identical digest stream at T=1 | Two headless runs, same image, same `N`; compare `run.digest` **and** `run.stream` | Both files identical, byte for byte | The model read host state: a pool, a dictionary's iteration order, allocation timing, `DateTime.Now`, a race the run happened to win | automated |
| **G2** | The same stream with host scheduling perturbed | Third run with `--inject`: yields, GC pressure, allocation noise, frame pacing — **only** what ADR 0008 §6 allows | Identical to G1's stream | The leak G1 cannot see: a host dependency that is *stable* within one process and differs across pacing. Nothing may touch an instant, a record's contents or `seq` | automated |
| **G3** | The seven scheduler assertions silent, and #9's two CPU assertions silent | Debug build, whole run; the harness fails the row on the first assertion | No assertion fires from boot to desktop | A chip suspended with nothing queued (lost obligation); a `nextDeadline` not queued; a backdated instant; a subscription nobody catalogued; a dead class-1 row; a loop with no suspension in it; a CPU access list disagreeing with its M68000UM chapter-7 row; a nested-entry budget overrun | automated |
| **G4** | The clock arithmetic is ADR 0001's | Pure arithmetic unit test; no emulation | Frame = **641 024 ticks = 313 × 2 048**, the GSTMCU's VBL period (20.032 ms, 49.92 Hz; ADR 0001's dated correction, #173); every clock is 32 MHz ÷ 2ⁿ; the four dividers are the board's `SCLK ÷ 160/320/640/1 280` — 50 066 / 25 033 / 12 517 / 6 258 Hz, whose periods are the rationals 639.16 / 1 278.30 / 2 556.61 / 5 113.22 ticks and whose counts are **not integral anywhere** (1 002.93 a frame, 5 014.64 over five), carried exactly by an accumulator (#184); no period is a floating-point value (the types are integer ticks and an integer remainder) | A float period sneaking into the sound clock; an accumulator that does not carry, or a remainder that drifts; a frame length drifting from 313 lines; a mixed-up divisor | automated |
| **G5** | Per-chip rates match the catalogue, per frame | The harness differences the chips' counters over the four frames after the desktop is up and divides by four (`boot`'s own rate window; `run.report` carries the row) | Video group deliveries = **4 000**/frame; `DE` records = **400**/frame (200 asserting the window open plus 200 releasing; Timer B is the one class-1 subscriber and counts the asserting edges); Timer B counts = **200**/frame; video chunk writes = **4 000**/frame; HBL = **625 per two frames** (313 lines, the wrap line straddling the frame boundary); total class-1 ≤ the catalogue's ceiling for the workload | A subscription that never fires (a liveness bug the digest cannot see — two runs can both be silent); a beam or a timer at the wrong rate; a delivery amalgamated into a tick table | automated |
| **G6** | The machine's own clocks, read from the OS | The harness reads EmuTOS's system variables over the settle window after the desktop is seen, addresses from `roms/emutos-1.4/etos256<lang>.sym` | `_frclock` ($466) advanced by `N` ± 1 over `N` frames on the desktop (the 200 Hz counter `_vbclock` beside it); `_gl_apid` (0x0000e32a, BSS) non-zero, so the AES handed an application its id; the PC inside the desktop's text (`_deskstart` 0x00e2b394 → the desk object files) on at least one sampled frame — the AES event loop waits inside the BIOS's `evnt_multi`, so the PC is *not* routinely there. `_nvbls` ($454) is the vbl queue's **slot count** (`ARRAY_SIZE(vbl_list)` = 8), reported and never a frame counter | A VBL that is dropped or doubled — which both runs drop *identically*, so the digest passes; a VBL interrupt that never reaches the CPU; a "desktop" that is a static screen rather than a running AES event loop | automated |
| **G7** | A ring never answers from outside its window | Targeted test: 1 000 appends into 256 slots (the ring's algebra), then a sampler reads 1 000 ticks back while a writer appends eight times as fast as the window holds. Assertion 8 (`ValueLog.Debug.cs`) refuses, on every log of every run, a sample, a record-by-seq or a cursor below the window | Every sample inside the window equals the value of the last record at or before its instant; every sample older than the window is *nothing* (0), never a wrapped slot's value; no assertion fires | A record overwritten under a live reader — a wrong *value* with an unchanged *record stream*, which is the one failure a digest test structurally cannot catch (ADR 0004, Revision 2026-11-14) | automated |
| **G8** | The frame fits its budget | Release build, per-frame wall time over the run, at #18's measured crossing density, on the **reference host** — the laptop (12th Gen Intel i7-12700H × 20); runs on the older Xeon are corroboration and never the record | Mean ≤ **11.50 ms of 20.032 ms** (re-cut to **11.50 ms** by the owner's word of 2026-12-20, on #467 — *"add +0.5 to the G8 budget"*: the 4-clock answer grid makes the guest execute 68 221.3 pops a frame against the parent's 66 450.5 (+2.7 %; mono 64 862.5 → 66 575.3), and three interleaved Release pairs read child 11.31 / 11.31 / 11.36 ms whole run (median 11.31, delta median +0.46) and 9.95 / 10.15 / 10.19 ms on the desktop window against the parent's 10.64 / 9.82 / 9.82; the harness's `frame_budget_ms` and the script's `G8_BUDGET` both say 11.50) — was re-cut to **11.00 ms** by the owner's word of 2026-12-20, on #452 — *"re-measure G8 on the quiet host, and re-cut the budget according to the measure"*: the bus-cycle correction makes the guest execute 66 450.5 pops a frame against the parent's 38 572.2 and the child's median frame reads 10.75 ms on the quiet host (10.95 / 10.75 / 10.74 ms whole run; desktop window 10.11 / 9.74 / 9.79) against the parent's 7.23 / 7.05 / 7.09 (desktop window 6.60 / 6.35 / 6.39), three interleaved Release pairs; the harness's `frame_budget_ms` and the script's `G8_BUDGET` both say 11.00) — was re-cut to **7.50 ms** by the owner's word of 2026-12-18, on #408: *"increase the G8 budget to 7.5 ms (the cost of the accurate per pixel screen rendering). ok with the new desktop frame, result of improvement work in other parallel sessions."* — the beam-raster's tick-accurate tube reads ~7.4 ms median frame against the parent's 6.5–6.9; the harness's `frame_budget_ms` and the script's `G8_BUDGET` both said 7.50 — the owner's word of 2026-12-09, on #87 ("raise the G8 bar to 7 ms"): the 6.68 the rule had held since 2026-12-05 (3 × realtime, a third of the frame, derived from `Ticks.Frame` since #173) read red on **both** trees of that graded branch — child median 6.89 ms against parent 6.79 — while the delta row passed at +0.02 ms on the same window, which is a host reading and not a diff's. The rule's shape is unchanged: within 0.3 ms of the parent's own median **— 0.6 ms for #408 by the owner's word of 2026-12-18 (*"ok, take the G8 ruling with these numbers"*): the shell-raster/tube landing's tick-accurate emission measured parent + 0.57 ms on the desktop window (child 4.57–4.70 against parent 4.00–4.03, Release probe, 3 × 120-frame min CPU) after six emitter variants — batched runs, packed cells, a DE-cursor cache, a vector gather (neutral), nibble tables (neutral), the held-block path — and a counter probe put the remainder at the scalar floor: 3 800 block releases, 4 616 advance entries and ~64 000 cell stores a frame** — and never above this (the printed bar was 6.66 ms while the frame was 20.000 ms; 6 ms from 2026-12-04 (#167's Decision 4c, taken on the async campaign's 5.45 ms), 12 ms until the owner's re-cut of 2026-12-03 #149, 11 ms until his re-cut of 2026-12-01 #140, 10 ms from #38's ruling of 2026-11-14 — 50 Hz with 2× headroom, the number ADR 0005's falsifier and ADR 0014's falsifier 3 already use) **over the frames after the first** — frame 1 is the JIT and first touch, not the machine's steady state (ruling of 2026-11-15, below) — reported with `n` (the frames the mean used, printed as `frame_n` and `frame_warmup_excluded`), the CPU, the core count and the crossing count used | A loop quadratic in crossings; a per-frame allocation storm; a budget set below the crossing bill itself | automated (not a determinism test) |
| **G9** | A typed boot types — the host's characters reach the machine and TOS reads them back | `boot --type TEXT` (Debug): each character resolved through the image's own tables (`research/keyboard-layouts.json`, #148's `KeyResolver`), posted into `Controllers.Press/Release` at a fixed frame boundary (the desktop + 20, one character a frame), and read back out of **EmuTOS's own ring** — `_ikbdiorec` (`$2564` in `etos256uk.sym`), `bios/iorec.h`'s buf/size/head/tail, four-byte `shifty/scancode/ascii` records | The desktop is reached with the characters typed at it; the ring's first three records are the resolved positions with the image's own codes, in typing order; no key is left stuck (the resolver's pending list and the matrix's closed cells both zero); the same run twice, and once with `--inject`, are byte-identical; and `etos256fr` types the same host characters at **its own** positions (`$10` where the UK image has `$1E` for `a`) and its ring holds the same characters | A resolver searched in the host's layout instead of the image's; a make byte that never reaches the wire (the ACIA's pacing or the IKBD's ring dropping it); the matrix's scan losing a press; a shape that types a key and never breaks it; a host-shaped injection point, which makes the digest a measurement of the host | automated (#149) |
| **L1** | The guest is alive for the whole run, on either tube | `boot --frames 1600 --keep-frames` (`validate.sh` runs the SM124's, in Release: the defect is state, not a digest), asking the part once a frame what it is doing (`CpuActivityRule`, #254) and reading EmuTOS's own counter at the end | **No frame after the desktop finds the part `stuck`** — no retired instruction over a whole frame, whatever its `STOP` latch says; at least **8 000 000** instructions over the run; and the guest's own VBL counter keeps up with the raster (`_frclock : vbl` in 0.99–1.01 — 1 : 1 on the colour tube, 1.4269 harness frames a VBL on the SM124, so the ratio is the row and the frame count is not) | #278: a guest that stops retiring instructions at ~12 s of emulated time, inside the Timer C handler. The raster keeps turning, so the picture counter climbs, the instruction count freezes, and every digest read at 1 400 frames stays green — the blessed mono fold escaped it by ~100 frames | automated |

### 3.1 The same rows, against the operating system the machine shipped with (#294)

Every row above boots **EmuTOS**. The STE in the owner's room ran **TOS 1.62**, and the emulator's
promise is that it runs either, so `scripts/tos162-check.sh` grades the same instrument on the
owner's own TOS image — the image never enters the tree (ADR 0010 §4) and the accept-list
(`roms/tos-hashes.json`) is its identity:

- **the identity** — `boot --tos PATH` verifies the image (the structural pre-filter, the trim rule,
  the hash, the country byte), prints the entry's language and provenance, and refuses everything
  else with the ADR's own sentence. A structurally perfect image nobody can vouch for is not booted.
- **the readings** — TOS ships no `.sym` and none is vendored (§4.3), so the addresses the rows need
  come from `roms/tos-1.62-anchors.json`: the desktop's text (`_deskmain`), its paint (`_evnt_multi`,
  the same symbol EmuTOS's paint uses), the IKBD's ring (`ikbdiorec`), the AES's application id
  (`_gl_apid`), the vbl queue's slot count (`_nvbls`), the desktop's object tree (`_thedesk`) and the
  AES's `newdesk` block (`_gl_newdesk`), each with the linker map and pinned commit (`th-otto/tos1x`
  `7c6680d`) they were read from.
- **G6's application clause changes owner, and that is the systems' own difference.** EmuTOS's
  `_gl_apid` is the AES's id for the client it started and its desktop is one; TOS 1.62's desktop
  **is** the AES's own application inside the ROM, so `_gl_apid` stays 0 by construction (measured)
  and the witness that the desktop is running is its own object tree, `_thedesk` non-zero. The
  harness prints which clause it used, so a row can never be read as the other's.
- **the pair** — EmuTOS reaches its desktop at frame **789** and TOS at **759** at `--frames 1400`;
  each image has its own blessed `digest_sha256`/`stream_sha256`, and the same script also re-runs
  EmuTOS's pair, so a machine change TOS wants and EmuTOS does not survive is caught in one run.
- **not in it** — a typed TOS boot (G9) needs TOS 1.62's own character→position table;
  `research/keyboard-layouts.json` carries EmuTOS's images and `boot --type --tos` refuses by name
  rather than measure the wrong table.

G5's figures come from the catalogue's own arithmetic — 80 words per active line × 200 lines ÷ 4 words
per group = 4 000; `DE` is 400 records a frame, a level being its two edges (the owner's ruling of
2026-11-13), with Timer B its one class-1 subscriber — the asserting edges only. The
row is a *structural* count at Level 1 (the beam generates them whatever the CPU is doing), so equality
is the right shape. No absolute total is gated (§4).

**Sound is not in G5** until the sound path exists; its refill row (≤ 313/frame, ≥ 31 at the lowest
rate) is deferred with the test in §6 D2.

## 4. Reported, never gated

These go into `run.report` because a number the owner will ask for should be on the page, but a
derived figure must never turn a run red:

- **Absolute class-1 wakes per frame**, against the catalogue's derived ≈ 4 730 idle — derived, and
  #18 owns the measured figure. A gate on it would fail forever for the wrong reason.
- **Fast-path share of reads**, suspensions per frame, awaited writes per frame — #8's list of what the
  skeleton must produce, and the numbers that would reopen the pool.
- **Allocation per frame and GC pauses** (the prototype's ~64 B per suspension, zero on the fast path).
- **`_frclock`'s advance** (the OS's 200 Hz counter) beside `_nvbls`, as corroboration of G6.
- **Digest stream length** and the first appearing-difference instant when G1 or G2 fails, with the
  full record stream for the last N batches (the one-line diff ADR 0008 promises).

> **G8's budget: why 10 ms and not 5** (#38's ruling, 2026-11-14). #8 proposed 5 ms (25 % of the frame)
> when the crossing count was still an estimate. The measured boot sets **107 215.6 pops a frame**, and the
> engine's own suspend/resume floor is **88 ns**, so the crossings alone cost **9.4 ms a frame before a
> single instruction executes**. A 5 ms gate is therefore not a target but an arithmetic impossibility for
> the uniform model — it would gate ADR 0006's design, not this engine. The row is now **10 ms**, which is
> the number ADR 0005's falsifier and ADR 0014's falsifier 3 already use ("50 Hz with 2× headroom"), and the
> **reference host is named** — the laptop (12th Gen Intel i7-12700H × 20); runs on the older Xeon are
> corroboration and never the record.
>
> **Ruling 2026-12-01 (owner): the budget is 11 ms.** #140 made the machine's device answer honest — the MFP's
> `GPIP` read is the datasheet's multiplexer and `GPIP5` has its driver — so EmuTOS no longer receives "the
> device finished" on the first poll and spends its probing in `timeout_gpip` instead. The guest's bill, not
> the engine's: **40 487 pops a frame against 34 335**, at **2.46 pops a bus cycle against 2.49** (the
> emulator's conversion is unchanged, and cost per pop fell), measured at **11.08 / 10.06 / 10.19 ms** against
> the parent's 9.96 / 9.38 / 9.22 on a quiet host (three interleaved pairs). The row is therefore re-cut to
> **11 ms** rather than the machine being slowed back to a fabricated answer. The `parent + 0.3 ms` delta stays
> as the CPU campaign's rule and is a like-for-like measure only while the workload is: `cpu-shape-check`
> prints both `pops_per_frame` and waives the delta when they differ by more than 2 %, saying so in its line.
>
> **Ruling 2026-12-03 (owner): the budget is 12 ms.** Asked on #149 (*"raise G8 to 12 ms for now"*) after the
> keyboard link landed and the fold row was blessed. Two things had changed under the number, and neither is a
> regression: **the host** reads 11.22–11.81 ms a whole run and 11.81–12.60 ms on the desktop **for the parent
> tree itself** (three interleaved pairs, load 0.61–1.02, measured 2026-12-03), so an 11 ms bar was grading the
> machine's neighbours rather than the change; and **the comparison** was not like-for-like — `--frames 800
> --keep-frames` gave both sides 800 frames of *different guest work* once the desktop moved (1 123 → 787), the
> parent's last frames being its 4 s of clock timeouts and the child's its AES start-up. `cpu-shape-check` now
> runs both sides to **their own** desktop and decides the delta on the **desktop window** (150 frames a side,
> the same guest phase), reporting the whole-run means, the desktop means and the pops beside it; a window that
> differs on the two sides is named in the line and the delta is waived, as the workload rule already does. The
> keyboard link's own cost is measured and small: **37–62 ns a wake, zero bytes allocated**, so 454 column
> scans a frame are ≈ 0.02 ms, and the like-for-like series reads **−0.09 ms** median (11.44 parent vs 11.35
> child).
>
> The same ruling accepts ADR 0005's leaf as the response to that falsifier — off by default, under
> ADR 0008 §7's seven conditions — and defers building it: #39 and #40 come first, because each changes the
> number of queue entries and #39 must rule on the sequence counter before any of them can be proven
> trace-identical. **Status 2026-11-14: 24.6 ms** — 34.3 before #38's engine pass (three of its four wins kept, one
> reverted), 29.0 after it, **24.6 after #40** (the losing arm; six alternating pairs, −4.25 ms mean).
> This row is still red by ~2.5× and the gap is the leaf's to close.
>
> **Ruling 2026-11-15 (owner): the mean excludes the first frame, and the budget stays 10 ms.** Frame 1 is the JIT of
> the engine and all four chips plus the first touch of the log rings — `frame_max_ms` ~110 here, **0.15 ms of a
> 724-frame mean**, a third of the row's headroom — and this row is a *steady-state* budget, so the harness's startup
> is not the machine's frame cost. `frame_n` reports the frames the mean used and `frame_warmup_excluded` says how
> many were skipped; a mean taken before this date is not comparable with one taken after. **Status 2026-11-15:
> GREEN at 9.53 and 9.62 ms** (n 723, reference host, 63 592.7 pops a frame, `alloc_mb_per_frame` 7.93), reached
> **without** ADR 0005's leaf — so the leaf is no longer this budget's response (it was accepted and deferred as one)
> and is now a question of margin, being prototyped at the owner's direction with its readability cost priced beside
> its milliseconds. The gap above is history: 24.6 ms on 2026-11-14, 9.53 on 2026-11-15.

## 5. Manual

| Row | Check | Pass condition | Failure it catches | Status |
|---|---|---|---|---|
| **M1** | The owner boots the emulator in the UI and looks at it | The GEM desktop is on screen, drawn by the Shifter model through the host display stage | An output path that commits the right state and paints nothing — the one thing a headless probe cannot see | manual, once per session that changes the display path; never automated |

> **Ruling 2026-11-11** (owner, before #10's session): **M1 is deferred to [#12](https://github.com/laurentprudhon/the-st/issues/12)**, the host
> layer. The walking skeleton passes its gate headless — G1–G8 need no window — and the display path M1
> would check (the blit, the canvas, the host's read of Video's committed screen) is #12's to build, not
> the skeleton's. So #10 owns the machine's side of the display (Video committing a screen, frame
> delivery as records) and #12 owns the pixels reaching a window, with M1 as its own manual row. Until
> then the gate has **no pixel evidence at all**, which is exactly what §1 warns a green run does not
> prove.

### 5a. The host layer's rows (specified by [#12](https://github.com/laurentprudhon/the-st/issues/12))

`design/host-layer.md` §10 names four headless rows and leaves **M1** above exactly as it is. They are headless,
so they belong in the gate; they are specified here and built by the tickets of the V1 build map.

| Row | Check | Pass condition | Failure it catches |
|---|---|---|---|
| **H1** | the 0RGB → RGBA8 expansion | a known 0RGB word becomes the known four bytes, alpha 255, and the 4-bit channels are ×17 exactly | a wire format the page guesses instead of asserting |
| **H2** | the rectangle diff against the last frame sent | two buffers produce the expected rect list: no change, one changed pixel, a changed row, a full-raster change | a still screen costing a full frame; a dropped frame corrupting the next |
| **H3** | `ScreenGeometry` for both tubes and several `Z` | `design/beam-raster.md` §6.6's table verbatim, the Display rectangle = the monitor's display size (216 × 160 / 210 × 130 mm), PAR 0.844 / 0.422 / 1.010, the default window per the ruling (712 × 545 colour / 672 × 521 mono), integer `Z`, centred crops | a scaling rule that drifts from the ruling: the tube's mm over the whole face, square cells, PAR 0.825 / 0.413 / 0.903 |
| **H4** | the protocol round trip against a fake transport | a recorded session of commands, projections and frames decodes to the same values it was recorded from | a seam the page and the server disagree about, found only by a human |
| **H5** | §9's store as one row (#234) | an upload is named by its content hash (the same file twice is one entry, an unreadable file is a listed row), the base64 chunks complete and their three refusals are sentences, `store` answers `insertedIn`, the two verbs mount and eject, a guest's Write Sector through the real FDC lands in the spooled file on the eject — and no answer the seam gives carries the spool's path | a disk loaded through a hidden global path; an upload that is trusted rather than hashed |

> **Note (2026-12-11, #231):** the four rows landed as `check-frame-rgba` (H1), `check-frame-rect` (H2),
> `check-geometry` (H3) and `check-seam` (H4), and `scripts/validate.sh` runs all four. The run loop's own
> row — `check-host-loop`, §4's four sentences, the ticket's witness and not the contract's — runs beside them.
>
> **Note (2026-12-13, #295):** the page's operating-system selector has its own row,
> `check-boot-image`, and `scripts/validate.sh` runs it beside the seam's. It grades three things: the
> `images` projection's four entries with the sentence each unavailable one carries, the verb's three
> refusals (while the machine is on — a start-up input, in the tube's own voice — an unknown id, and an
> unverified file), and the witness that separates a selector from a label: after `boot-image` and
> `power on` the machine's **ROM store** holds the chosen file byte for byte, a warm `reset` keeps it, and
> the identity cells name it. It reads `Machine.Rom`, not `PeekByte` — the latter reads RAM only
> (`Machine.cs:191`) and answers the boot's own shadow there, so a row written against it would grade a
> memory that the selector never touched. Without `TOS162_DIR` the TOS half prints a documented skip; the
> images are the owner's and can never be in the tree (ADR 0010 §4).
>
> **Note (2026-12-12, #234):** the fifth row landed as `check-spool` (H5), and `scripts/validate.sh` runs it
> after #232's `check-input-post`. It boots no desktop: the machine is a synthetic ROM with vectors and a
> program at `$100`, because the drive, the controller and the store are the whole subject.
>
> **Note (2026-12-10, #12):** M1 is unchanged and stays manual — the display path is still the one thing no
> headless probe sees. What #12 adds is that the *host* is now checkable up to the paint: the conversion, the
> rects, the geometry and the protocol are numbers, and only the last millimetre is an eye.

## 6. Deferred, with the owner that reopens it

| Row | What it would prove | Why it is not in the gate | Reopens with |
|---|---|---|---|
| **D1** | T=1 vs T>1 produce identical digest streams | No T>1 exists: #8 ruled T=1 ships and no worker pool is on the roadmap, and #10 was told not to write one. The contract stands as written (ADR 0008 §6); it is untested, not false | The pool. The harness already **compares two stream files**, never two in-process runs, so the day a pool exists the clause is one command: `validate.sh --a --b`. No ticket owns it because writing the pool is what reopens it |
| **D2** | Sound DMA's address counter advances by exactly N × 1 000 **words** (2 000 bytes in stereo) over N frames at the top rate, with no drift (ADR 0001's runtime half; the constants are G4's) | The counter is the **GSTMCU's** (`$FF8909/0B/0D`); the FIFO and the sample clock are Sound's; #26 is the design | `design/sound-path.md` §8.1; the test goes in #26's acceptance and `check-sound`, not #10's. Corrected 2026-12-02: the old "U300 register" premise is superseded — U300 has no sound pin, no `SREQ`/`SLOAD` and no audio clock (`research/dma-controller-implementation.md` §4.7) |
| **D3** | The validation ladder's rungs: a TOS 1.62 run, compatibility suites, palette-mid-frame demos, MFP Timer A music, copy-protected images | These are post-destination (overview §10.4): the map's destination is a decision-complete design plus a skeleton that boots, and promising a compatibility claim inside the pass criterion is exactly what ADR 0010 forbids | The effort after the skeleton. No ticket: charting it now grows a map whose destination is a boot |
| **D4** | Absolute agreement of the timeline with real hardware | There is no oracle in this container — Hatari, Steem SSE and NeoST are source snapshots with no built binary, and a trace-diff needs a build, a trace adapter (ours has virtual-chip records, Hatari has none), a program set, and a story for the divergences ADR 0001 and Level 1 accept by design | Nothing in this map. #18 is the only Hatari contact (one number: the measured crossing rate). A fidelity question that arrives later is a new research ticket with those four costs |

## 7. What this plan does not prove

Stated so no later session mistakes the green run for more than it is:

- **Absolute timeline fidelity.** Everything here is self-consistency plus the manual's own arithmetic.
  A model that is wrong in the same way twice passes G1–G3, and a wrong-per-frame rate that the
  catalogue also mis-derives passes G5. EmuTOS reaching its desktop (G6) is the strongest external
  check available offline, and it is a *functional* check: it proves the machine is close enough to run
  an OS, not that its instants are the hardware's.
- **Audio accuracy**, in either direction (the −0.133 % divergence is accepted by ADR 0001, not
  measured by anything here).
- **Contention.** Level 1 models none; nothing in this plan can fail for a contention reason.
- **Compatibility.** The ladder is D3. "Boots to the desktop" is the acceptance test (ADR 0010), never a
  compatibility claim.

> **Correction — 2026-11-09** (ADR 0011, owner's ruling on #20). Contention **is** modelled: the machine
> is bus-aware throughout, with no Level-1 step. The "Contention" line above is kept for the audit trail.
> A run *can* now fail for a contention reason (a granted bus holding the CPU's external slots, a sound
> refill or refresh deferred out of a display window), and G5's structural counts gain a check that the
> per-line slot budget is not over-claimed. G1–G4 and G6–G8 are unchanged; **D4** remains the only row
> that would catch a wrong contention model, and no gate can catch it offline.

## 8. Traceability

| Row | Traces to |
|---|---|
| G1, G2 | ADR 0008 §6 (contract, injection allow-list); #7's second comment |
| G3 | ADR 0008 §5 and `design/scheduler.md` §4; #9's two CPU assertions (ADR 0009) |
| G4 | ADR 0001 (641 024 ticks = 313 lines, 32 MHz ÷ 2ⁿ) and its 2026-12-08 correction (the four rates are `SCLK ÷ 160/320/640/1 280`, fractions carried); #3's first comment; #173's correction |
| G5 · G7 | `design/crossings.md` §2–§10 (rates, two `DE` subscribers, 4 000 groups); ADR 0004 Revision 2026-11-07 |
| G6 | ADR 0010 (boots to GEM), `roms/emutos-1.4/*.sym` / `*.src` for the addresses |
| G8 | #38's ruling, 2026-11-14 (10 ms, 50 Hz with 2× headroom, not the 5 ms #8 proposed); the owner's re-cuts of 2026-12-01 (#140, 11 ms), 2026-12-03 (#149, 12 ms, with the delta judged on the desktop window — see §4), 2026-12-09 (#87, 7 ms), 2026-12-18 (#408, 7.50 ms), 2026-12-20 (#452, 11.00 ms, after the bus-cycle correction moved the workload to 66 450.5 pops a frame — see the row) and 2026-12-20 (#467, 11.50 ms, after the 4-clock answer grid moved it to 68 221.3 pops a frame — see the row) — see the note below §4; the leaf in ADR 0005 is the accepted response and is deferred. **Re-cut to 11 ms by the owner on 2026-12-01 (#140)**: an honest device answer makes the guest poll, and the 10 ms was set on a boot whose `GPIP` read answered the first poll |
| G9 | ADR 0017 §3.3 (a character crosses, Shift is derived, no key left stuck), §4.5 (the host offers events, the machine owns instants) and §5 ("nothing in the Machine changes" — the machine sees make and break); `design/input-path.md` §6–§7 (the resolver's join, the injection points); #149's Done-when list |
| D1 | ADR 0008 §6 second clause; #8's topology ruling |
| D2 | #3's first comment (the N-frame counter test); ADR 0001 |
| D3 | overview §10.4 (validation ladder); ADR 0010 (acceptance ≠ compatibility) |
| D4 | ticket #11's candidate list; ADR 0001's observation list |

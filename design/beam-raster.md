# The beam raster — the accurate screen model of the STE

*Design, 2026-12-16. Implements the owner's ruling of 2026-12-16 on #392: the whole accuracy ladder is built at once, because the physical model is simpler than the slice that approximated it.*

- **Status:** implemented on branch `video-raster-design` (#404–#408; commits `82cae68c`, `92e97e10`, `27c0fbcb` and the docs commit); `check-beam`'s twelve witnesses and the re-based suite are green; the boot fold pairs are posted for the owner's blessing. The brief is `docs/handoffs/the-st-beam-raster.md`.
- **Supersedes:** `design/video.md` §*Raster timing revision — 2026-12-16 (#392, design)* (its next-line slice and its R6 questions are withdrawn; the rulings are recorded in §1 below). It also **delivers #301** (overscan is a consequence of this model, not a special case), and it replaces the raster/buffer half of `design/video.md` §3–§6, §9 and the `FrameSnapshot` contract of `design/video.md` §5 (ADR 0012, ADR 0018 are unchanged in intent: the machine does not know a host).
- **Shape:** the screen is what the beam emitted, tick by tick, seen through a **simulated tube**. The machine's display output is **coloured pixels on a virtual CRT face** — the tube device (§6), part of the model, driven by the GSTMCU and the Shifter and committed at every VSYNC as a fixed-size `TubePicture` (1024 × 758 colour or 896 × 555 mono), whatever the field's modes or line count. The per-tick beam field (§7) is kept as a **debug artifact** for whoever wants to understand how a frame was generated; the Emulator and the host never depend on it.
- **Amended 2026-12-16 (owner):** the machine's output is the simulated tube (coloured pixels on the virtual face), not the per-tick structure; the beam field is the debug artifact behind it.

## 1. The owner's rulings (2026-12-16), recorded

| question | ruling |
|---|---|
| Q1 — after `/RESET`, 263 or 313 lines? | **Moot.** The field's line count is emergent (the vertical tests decide); the latches after `/RESET` are cleared and the machine simply runs. Recorded expectation: timing colour, sync `$FF820A` = 00 → 60 Hz, Shifter plane latch survives at 2 → a **263-line** colour-timed field with mono-plane pixels until software writes `$FF8260`. |
| Q2 — 60 Hz vertical split? | **Follow the oracles**: the 60 Hz vertical tests are the oracles' values (V on 34, V off 234, VBLANK 258, wrap 263 against 50 Hz's 63/263/308/313), i.e. the 29-line upward shift. |
| Q3 — next-line write rule for slice 1? | **Moot.** The whole ladder is built at once: live tests, live latches, within-line writes, the Shifter pipeline. No next-line slice. |
| Q4 — `$FF8260`/`$FF8261` readback? | **Per address, per chip.** The timing latch lives in the GSTMCU and is not readable; the plane latch lives in the Shifter. `$FF8260` and `$FF8261` each return the byte last written to that address (masked `& 0x03`) — they are not one value and can differ; the effective plane latch is the last write to either address. |
| Q5 — defer the stopped Shifter and mismatched planes? | **No deferral.** Mode 3's stopped clock, the 4-pixel hardscroll consequence, and mismatched plane/timing (including the hidden 400-line colour mode) are in this model. |

## 2. The one rule, and the units

**The rule:** *at each instant the beam is at a position, and the RGB pins carry one colour; the GSTMCU decides where the beam is and when the Shifter may paint (`DE`), the Shifter decides what colour; the CPU turns knobs between ticks; a write changes only the future of the beam.*

The machine is clocked at 32 MHz: one **tick** = 31.25 ns. A CPU clock is 4 ticks (125 ns); a bus cycle is 16 ticks (500 ns). A PAL line is 512 CPU clocks = 2048 ticks; NTSC 508 = 2032; high-res 224 = 896. Everything the beam does is an integer number of ticks, and the horizontal coordinate on the tube is time since the last HSYNC (a CRT's horizontal sweep is linear in time). The vertical coordinate is time since the last VSYNC. Nothing in the model stores "the number of lines of a field" as an input.

## 3. The chips, the tube, and which latch lives where

| chip | model type | what it owns |
|---|---|---|
| GSTMCU | `Chips.SystemControlUnit` | the beam's position: horizontal and vertical state machines, `H`, `V`, `BLANK`, `HSYNC`, `VSYNC`, `DE = H ∧ V`, the **timing latch** (`mde1/mde0`, its own copy of `$FF8260`), the **sync latch** (`$FF820A` bit 1), the slot grid and the video/memory fetch, the video address counter, the interrupts |
| Shifter | `Chips.Video` | the **plane latch** (`shmode`, written by `$FF8260` and `$FF8261`), the pixel clock mux, the IR/RR pipeline, the palette lookup, the mono inverse, the RGB pins |
| tube | `Chips.Tube` (the simulated monitor) | the face geometry of the monitor plugged (`Monitor` start-up input: colour SC1224 class or mono SM124), the sweep buffer projected at each VSYNC, the committed **`TubePicture`** — the machine's display output (§6) |
| Emulator | `TheST.Emulator` | hosts the committed tube picture in its `FrameSnapshot` (view copy), the sound block, the seam; **no projection** (§6.5) |

Consequences taken as given: the two latches are **different chips' state** and can disagree (`$FF8261` reaches the Shifter only; the GSTMCU's timing latch is write-only). `/RESET` clears the GSTMCU's timing and sync latches; the Shifter has no reset pin and keeps its plane latch and scroll latches (this is why `scn.reset.regs` reads `$FF8260 = 02`). The `FREQ` (`$FF820A`) value takes effect in the GSTMCU **one CPU clock later** than the `RES` value (the community model's input-latency rule) — the design keeps that one-clock lag.

## 4. The GSTMCU's live raster (T1, #404)

### 4.1 The machine, not a plan

State: the vertical line counter `line` (incremented when a line ends), the horizontal counter (time since this line's start, in ticks), the level flags `H`, `V`, `BLANK`, `HSYNC`, `VSYNC`, `PRELOAD`, and the latches. Every test below is evaluated at **its cycle of the line it belongs to**, against the latches as they stand at that cycle. There is no per-line snapshot and no field snapshot: a store at cycle *c* is visible to every test at cycles > *c*, and to none before it. A write at cycle 376 that flips the sync bit is seen by the `H = FALSE` test at that cycle; a write after the cycle 54/56 `LINE` test does not change this line's length.

### 4.2 The horizontal tests (STE machine; cycle = CPU clock from the line's start; tick = 4 × cycle)

The STE raises `H` by **ending `PRELOAD`**, not by an equality: `PRELOAD` starts at a cycle, issues one word per 4 CPU clocks while it runs, and ends after **one word in high res or four words otherwise**; `H` goes TRUE as it ends. That is the hardware-scroll machinery and the source of the +20 / +6 / +4-cycle left-border lines when a program disrupts it.

| cycle | test | action |
|---|---|---|
| 0 | if 71 Hz | `PRELOAD = TRUE` (ends after 1 word, cycle 4) |
| 24 | if 60 Hz | `BLANK = FALSE` |
| 28 | if 50 Hz | `BLANK = FALSE` |
| 36 | if 60 Hz | `PRELOAD = TRUE` (ends after 4 words, cycle 52 → `H = TRUE`) |
| 40 | if 50 Hz | `PRELOAD = TRUE` (ends after 4 words, cycle 56 → `H = TRUE`) |
| 56 | if 50 or 60 Hz | `LINE = 512` if 50 Hz else `508` |
| 164 | if 71 Hz | `H = FALSE` |
| 184 | if 71 Hz | `BLANK = TRUE` |
| 372 | if 60 Hz | `H = FALSE` |
| 376 | if 50 Hz | `H = FALSE` |
| 448 | if not 71 Hz | `BLANK = TRUE` |
| `LINE − 52` | if not 71 Hz | `HSYNC = TRUE`, `H = FALSE` |
| `LINE − 12` | if not 71 Hz | `HSYNC = FALSE` |

The high-res sync pulse and `BLANK` release are the model's own readings (the mono raster's declared constants); the colour rows above are the community model's (Troed/SYNC's `ST STE Scanlines` page, "STE" table), transcribed in one place: `Timing/RasterTests` (name indicative). `LINE` is the line's length in CPU clocks; a line lasts `LINE × 4` ticks.

> **Found in the tree — to carry:** the current `DeAssertOffset = 56` is **ticks** (14 clocks, 1.75 µs), where the table's cycle 56 is 224 ticks (7 µs). The model's display window starts 168 ticks early and is 1280 ticks long. The accurate table moves it; the checks that depend on the window (pictures, group instants, geometry) must be re-based in T1/T5, and the delta is known and expected.

### 4.3 The vertical tests (at cycle 502 of the line; lines counted from the field origin)

| line | test | action |
|---|---|---|
| 34 | if 60 Hz | `V = TRUE` |
| 63 (47 on the early GLUE; the modern value is taken) | if 50 Hz | `V = TRUE` |
| 234 | if 60 Hz | `V = FALSE` |
| 263 (247 early) | if 50 Hz | `V = FALSE` |
| 258 | if 60 Hz | `VBLANK = TRUE` |
| 308 | if 50 Hz | `VBLANK = TRUE` |
| 263 | if 60 Hz | field wrap: `VSYNC`, vertical counter = 0, video address reload, field sealed |
| 313 | if 50 Hz | the same at 313 |

The numbers are the community model's, the 60 Hz row is the owner's Q2 ruling (the oracles' values: the 29-line shift). The field origin is the wrap; the community line numbers count from the VBL line, so the implementation keeps one origin and one constant offset (the oracles' tables and the existing `FirstActive = 39` pin it). The high-res timing has its own table from the mono raster (501 lines, `V` from 66 to 466, wrap at 501); it is a declared reading, not a silicon claim. `VBLANK` gates the picture (no `DE` during it, the beam sweeps black lines). **The VBL request (`VINTB`, level 4) is raised at the field's wrap, after the counter's reload — not at the `VBLANK` line** (#492): `VBLANK` is the window term, and a request raised with it would arrive five lines *before* the `FRAME` reload, erasing whatever the handler wrote — the braindamage demo's post-3D sections walk the screen by writing `$FF8205`/`$FF8207` from their VBL handler, one of the eleven `$050000…$0A0000` buffers a field, and a request before the reload leaves them all displaying the stale base (`check-counters`' wrap row; Hatari asserts its VBL at HBL 0 and reloads the counter there). The VSYNC pulse rises at the second reload in colour — line 310 (50 Hz) / 260 (60 Hz), cycle 60, the same intermediate HBL that reloads the counter — and falls at the field's wrap (#538: Hatari's community fix, "Improved timing when setting Vsync signal (same place where video counter is reloaded)"; the community model had read it at about cycle 30 after line 311 at 50 Hz). `VBLANK` spans the wrap: set at line 308 / 258, released at line 25 (50 Hz) / 16 (60 Hz) — Hatari's check lines 24 / 15 (#538). The high-res field has no intermediate reload: `VSYNC` and `VBLANK` rise together at line 466 and the wrap clears both (a declared reading; Hatari's mono vertical values are its own unverified `FIXME`s).

**Emergent field.** Nothing decides how many lines a field has except which wrap test fires. A field that stays 50 Hz ends at 313; one switched to 60 Hz and left there ends at 263 (VBLANK at 258, wrap 263); one switched to 50 Hz from 60 ends at 313; a switch over the line-263 test and back keeps `V` TRUE to line 308 and still wraps at 313 with the bottom border open. The unwritten corner (a program dodging both wrap tests) is a declared unknown: the table is followed and the field lasts until a test matches.

### 4.4 Reset

`/RESET` clears the GSTMCU's timing latch (`mde = 0`, colour timing) and the sync latch (`$FF820A = 00`, 60 Hz). The Shifter's plane latch survives. The first field after reset is therefore colour-timed, 60 Hz, with whatever plane the Shifter held (mono after a warm reset): a **mismatch by construction**, and after the ruling (Q5) the ordinary case of §5. Recorded in §1; T5 carries its frame deltas and blesses the boot fold if it moves.

### 4.5 Fetch, slots, address

While the window is open (`DE` high) the MMU issues one word **LOAD** per 4 CPU clocks, starting one bus cycle after `DE` rises and stopping one bus cycle after it falls: 80 words per colour line (160 bytes), 40 per high-res line. The word is fetched in the same 8-phase slot grid the tree already models; a wider window (overscan) opens more internal slots to the video fetch and takes them from sound/refresh by the existing owner equation — the overscan cost is a consequence, not a hypothesis. The CPU's external slots are untouched. The video counter advances one word per fetch, is the 22-bit writable counter of #341/#391, its low byte with `$FF820D`, its stride with `$FF820F` (#390), the shared 4-bit HSCROLL and prefetch with `$FF8264/$FF8265` (#389 — a write changes the latch at once when it lands at or before `DE` opens on a line with a display, or on a line with none, and at the next line's boundary otherwise, #538, Hatari's `Video_HorScroll_Write`), reloaded twice a field — the `FRAME` pulse at the field's wrap and, a second time, at line 310 (50 Hz) / 260 (60 Hz) cycle 60 (Hatari's intermediate HBL `RestartVideoCounter`, `RESTART_VIDEO_COUNTER_CYCLE_STE`; high res has the wrap alone, #492): the base latches `$FF8201`/`$FF8203`/`$FF820D` are read there and nowhere else, so a store to the base anywhere in the field waits for the next reload (`design/system-control-unit.md` §9) — and per the line's address arithmetic; a store to it inside the display is held to the line's close and persists across lines until the frame's reload (#492, `design/system-control-unit.md` §9). `Boundary` sleeps stay as today: the state advances at the derived per-word instants; the log keeps its declared four-at-one-instant group fold.

### 4.6 Interrupts and readers

HBL (per line), VBL (per field), the MFP's `DE`-edge Timer B, and the vertical-sync latch are at their live instants. `LineAt(instant)` answers the line whose `[StartTick, StartTick + Ticks)` contains the instant (the design's one reader change: no divided `% LineTicks`). `Sound.FrameStart` is the field's `FirstTick`. Writes stay anchored as today; no new records.

## 5. The Shifter: plane latch, readback, pixel stream (T2, #405)

**Plane latch and readback.** `shmode` = last `$FF8260` or `$FF8261` write, low two bits; `Mode` is read from it. The per-address readback cells at `$FF8260` and `$FF8261` stay (masked `& 0x03`, #350 decision 4): a word read composes the two cells; writing one address never rewrites the other's cell; the GSTMCU's timing latch is not readable. Values: 0 low (4 planes, 4 tick/pixel), 1 medium (2 planes, 2 tick/pixel), 2 mono (1 plane, 1 tick/pixel, inverse bit from colour 0's high-res latch, mono border black), 3 **stopped** (clock mux off).

**The pipeline** (`research/gst-shifter-implementation.md` §3.3–§3.5, §4.1):

- `LOAD` (one word, at the derived fetch instants): push into the 4-word `IR`; a `1` enters the 4-stage load register.
- Pixel clock by plane mode (8/16/32 MHz → 4/2/1 ticks): advance the pixel counter; when **four loads and sixteen pixel clocks** are due, `IR → RR` reloads (all four words, 64 bits, whatever the mode); a missed reload shifts out 16 pixels of palette 0 (the "every other 16 pixels background" is this condition, not an effect).
- Reload check every 16 pixel clocks; emission from `RR` with the output latency constant the study records (the group's 16+2-clock pipeline, `research/gst-shifter-implementation.md` §4.1; the exact constant is T2's to pin with `check-beam`, not invented here).
- Emission: at each pixel clock the `RR` bits select the palette index (4/2/1 bits by mode) and the **palette is sampled at that tick** (`_palette[index]` — the journal and one-delivery hold disappear: the emission loop reads the latches at the pixel's own tick); `0RGB` fills the pixel's `PixelTicks` sweep cells.
- Outside the window the pins carry palette colour 0 (black in mono); during `BLANK` the cells are 0. No LOAD happens while `DE` is low; `RR` holds, and the reload that does not happen is the artefact.
- **Mode 3 (stopped)**: no pixel clocks, no emission (the pins carry black/border); the pipeline keeps its registers and phase; on the write back to a valid mode it resumes, and the 4-pixel shift of the following rows is the consequence of its state (Troed/SYNC's 4-px hardscroll).
- **Mismatch is ordinary**: the plane mode's pixel clock and law run inside the timing machine's window and line length. GLUE high-res timing + Shifter medium = the hidden 400-line colour mode (501 lines, 2-tick pixels); no code path branches on the pair.

## 6. The simulated tube — the machine's display output (T3, #406)

> **Amended 2026-12-16 (owner):** the machine's output is the **simulated tube** — coloured pixels on a
> virtual CRT face — not the per-tick beam structure. The tube is part of the model (§6.1–§6.4); the beam
> field is kept as a **debug artifact** (§7) for whoever wants to understand how a frame was generated.

### 6.1 The tube device

The tube is the monitor plugged onto the RGB/sync pins, and it is **part of the machine's model**: the
machine's start-up `Monitor` input chooses it — **colour** (SC1224 class, 15 kHz, 50/60 Hz) or **mono**
(SM124, 28 µs line). The GSTMCU and Shifter drive it tick by tick; the tube turns the sweep into its own
face and **commits the face at every VSYNC**. The Emulator no longer projects anything: it copies the
committed tube picture to the host (§6.5).

**The device seam (owner ruling, 2026-12-17, #410).** The monitor is off-board (J600), not one of the
eight chips: it has no registers, no wake and no entry in the crossing catalogue. Its inputs are the
**pins it physically has, with the machine instant that carried them** — a declared synchronous seam,
not a crossing: `BeginLine(lineNumber, startInstant)` and `EndLine(instant)` (the sweep's line frame),
`DeEdge(instant, high)` and `BlankEdge(instant, high)` (the display window and blanking levels),
`ModeEdge(instant, mode)` and `BorderEdge(instant, rgb)` (the Shifter's plane latch and border colour
pins), `Paint(instant, rgb, pixelTicks)` (the RGB pins: the pixel the Shifter emits), and
`SealField(instant)` (VSYNC). Every value is a pin value at its instant and is filed by that instant
into the line it belongs to, so the order in which the two driving chips reach the tube does not matter;
the tube holds no reference back to either chip. The Shifter itself reads `DE` from the wire log as a
level (design/crossings.md §2) and takes its line geometry through the reader (§4.6), never from the
GSTMCU's fields.

Every committed field is a `TubePicture`:

```csharp
public sealed class TubePicture
{
    public int Width;            // 1024 (colour) / 896 (mono) — a property of the tube, never of a mode
    public int Height;           // 758  (colour) / 555 (mono)
    public ReadOnlyMemory<ushort> Pixels;  // Width × Height 0RGB words, the face
    public long FirstTick;       // the field's origin (VSYNC wrap)
    public long Fields;          // completed fields count
    public bool OutOfRange;      // a real tube of this type would roll / lose lock (see 6.2)
}
```

The shape is a **property of the monitor you plugged**: whatever the field's line count (263, 313, 501,
anything a trick produced), whatever its line lengths and plane modes, the picture is the same
`Width × Height` rectangle. That is what makes the output a stable image the host can display.

### 6.2 The two tubes

| | colour (SC1224 class) | mono (SM124) |
|---|---|---|
| line rate | 15 kHz class (colour timing) | 28 µs line (high-res timing) |
| face grid | **1024 × 758** cells (2 ticks per column) | **896 × 555** cells (1 tick per column) |
| aspect / area | Display 640 × 484.3 cells = **216 × 160 mm** — 0.3375 × 0.33037 mm a cell (cells 2.15 % wider than tall); glass 240 × 180 mm | Display 640 × 443.2 cells = **210 × 130 mm** — 0.328125 × 0.29332 mm a cell (cells 11.86 % wider than tall) |
| reference sweep | 2048 ticks | 896 ticks |
| `OutOfRange` when | field lines ∉ {263, 313} or a line's ticks ∉ {2032, 2048} | field lines ≠ 501 or ticks ≠ 896 |

The grids are chosen so the tick→column scale is an integer (colour 2 ticks/column: a low-res pixel is 2
columns, a medium pixel 1; mono 1 tick/column). They are `TheST.Machine` constants of the tube device;
the host only zooms the picture.

**The one rule (owner's ruling 2026-12-26, #415 → #603): the Display rectangle is the monitor's display
size.** The display size the monitors' manuals give is the **active picture**, not the whole raster
(blanking included): the SC1224 VERSION 2 owner's manual p.10 gives Screen Size 240 × 180 mm, Display
Format 640 × 200 dots, **Display Size 216 × 160 mm**; the SM124 service manual MT-21 §4 gives **Display
Area 210 × 130 mm**, Display character 80 × 50 (640 × 400). The millimetres per face cell are therefore per
axis — colour 216 ÷ 640 = 0.3375 mm a column, 160 ÷ 484.3 = 0.33037 mm a row; mono 210 ÷ 640 = 0.328125,
130 ÷ 443.2 = 0.29332 — and the cells are not square. The pixel aspects that fall out are the monitors'
own (hatariB's `core/core.c` derives the same from the same manuals): **PAR 0.844 low, 0.422 medium
(640 × 200 on 216 × 160 mm), 1.010 mono (640 × 400 on 210 × 130 mm)**; picture aspect 1.35 : 1 colour,
1.615 : 1 mono. The host page draws face cells at the table's `CellAspect` (`MmPerColumn` : `MmPerRow`):
the `screen-geometry` projection carries `cell.mmPerColumn` / `cell.mmPerRow` / `cell.aspect` and
`ui/main.js`'s `layout()` fits the canvas uniformly in millimetres, so its CSS box is non-uniform in device
pixels. The spec number is the nominal target: real monitors had H/V size pots, and a well-adjusted ST can
show more than 216 × 160 mm (DoIt ST's 420 × 284 overscan) — the picture is the monitor's shape at its
nominal setting, not a hard guarantee.

### 6.3 What the tube does with the sweep (its internal buffer)

While a field is being swept the tube keeps the field's lines in its **sweep buffer**: per line the tick
count, start instant, the per-tick 0RGB cells, the `DE`-high spans and the plane-mode spans (§7.2 gives
the invariant list; the buffer has the same layout as the debug artifact). The Shifter's emission writes
one cell per 32 MHz tick: a low-res pixel fills 4 equal cells, medium 2, mono 1; border cells take palette
colour 0's then-current value (0 in mono); blanking cells are 0. A mid-line mode change shows as a run
width change at its tick; nothing reads a mode afterwards to know a pixel's size.

At the wrap the tube **projects** the sweep into its face:

```
for y in 0 .. Height-1:
    t = FirstTick + (y + 0.5) * DurationTicks / Height      # beam's time at this face row
    line = the swept line with line.StartTick <= t < line.StartTick + line.Ticks
    for x in 0 .. Width-1:
        tick = (x + 0.5) * ReferenceSweep / Width            # tick in a nominal line of this tube
        face[y, x] = tick < line.Ticks
                     ? line.Signal[(int)tick]
                     : 0                                     # the beam never got there: black
```

- **Vertical is time within the field.** A CRT's vertical deflection is continuous and one field fills
  the tube height; a 263-line field stretches its lines over the same height as a 313-line field, and a
  field shortened by a trick occupies its fraction. This is why the rectangle is stable.
- **Horizontal is absolute time from HSYNC** in the tube's own reference sweep. A normal PAL line (2048
  ticks) fills the colour face; a 60 Hz line (2032) stops 8 columns short; a high-res-timed line (896) on
  the colour face paints only its left 44% and retraces there (the line-rate mismatch a real 15 kHz tube
  shows); a short line leaves the rest of its face row black. On the mono face (896 ticks) a high-res line
  fills the face; a colour-timed line runs past it (flagged).
- **Sampling** is nearest at the cell centre; the integer tick/column scale makes low-res, medium and mono
  runs exact. A box/spot filter over the covered ticks/time is optional host polish, not the contract.
- **Flags, not refusal.** A mismatch (colour-timed field on the mono tube, high-res-timed on the colour
  tube, a trick field with a non-nominal count) still yields a picture; `OutOfRange` says a real tube
  would roll or lose lock. There is no null picture: the tube always answers a rectangle.
- **Bounds.** `MaxLineTicks = 2048`, `MaxFieldLines = 1024`, `MaxFieldTicks = 1 048 576` (2 MB of `ushort`
  for the sweep buffer — nominal PAL is 641 024; headroom covers tricks). A field that would exceed it
  sets `Overflowed`, projects what fits, and keeps the previous picture; the condition is a counter
  (`overflowed fields`), never silent. Cost: one 2 MB sweep buffer + the face (1.55 MB colour) — a snapshot
  copies the face (1.55 MB) where the old picture was 477 KB.

### 6.4 Reset, substitution and what the tube replaces

`/RESET` clears the GSTMCU's timing and sync latches; the Shifter's plane latch survives; the tube is not a
latch and simply keeps showing the field it is swept (the first post-reset field is colour-timed 60 Hz
with mono-plane pixels, §4.4). The tube replaces `_colour`, `_mono`, `_frame`, `_monoFrame`,
`FrameFirstTick`/`FrameCompletions`, the `Raster`-selects-a-buffer switch, the last-group commit, the
palette journal and the pending-group hold, and the old `FrameSnapshotProjection` shape-dependent copy and
`Coherent` null. What stays: records, anchors, the boot digest (no new records), the slot grid, and the
sound path (its block origin is the tube picture's `FirstTick`; the picture/sound pair is the latest
committed field with the block covering the same machine time — no tick-equality claim any more;
`check-view`'s frame rows are re-based).

### 6.5 The Emulator and the host

`FrameSnapshot` = the **tube picture** (view types: `Width`, `Height`, 0RGB `Pixels`, `FirstTick`,
`OutOfRange`, `Fields`) + the sound block. The Emulator copies the machine's committed tube picture into
its view types; it has **no monitor model and no projection** — no `FrameRaster`, no `FrameMonitor`, no
`Coherent`, no 840 × 284 / 736 × 501 constants. `ScreenGeometry` uses the picture's `Width`/`Height` and
the monitor geometry table's Display rectangle mapped onto the monitor's display size (§6.2, §6.6);
`PointerScale` reads the plane latch live as today (ADR 0017 §3.4); the seam
projections and `check-view` are re-based on the picture; the host paints the rectangle at its zoom.

### 6.6 The monitor geometries — the border crops the host chooses from

The face is the tube's whole raster (line period × field period); the host decides **how much of it to
show**. The Emulator stores, per simulated monitor, the standard/minimum/maximum geometry of the display
and its borders as rectangles in **face cells** (floats; columns = `(x + 0.5) × ReferenceSweep / Width`
ticks; rows by the tube's vertical normalisation over the standard field — 313 lines for the colour
tube, 501 for mono — so the same crop works whatever the field's line count or tricks):

| monitor | rectangle | face cells `(x, y, w, h)` | what it is |
|---|---|---|---|
| **colour** (1024 × 758) | **Display** | (112, 152.6, 640, 484.3) | the standard `DE` window: ticks 224…1504 (cycles 56…376) × field lines 63…263 — 320 low/med pixels wide, 200 lines |
| | **Minimum** | (16, 82.3, 920, 663.6) | the **no-border** crop: the hardware's display envelope — `DE` from cycle 8 (tick 32) to 468 (tick 1872), field lines 34 (60 Hz top test) to 308 (VBLANK); it covers the 60 Hz window and every documented opening (416 × 276 class) |
| | **Standard** | (56, 58.1, 840, 687.8) | the standard raster incl. its borders: the unblanked columns 56…896 (ticks 112…1792, `BLANK` 28…448 cycles) × lines 24…308 — the previous 840 × 284 host raster in face rows |
| | **Maximum** | (0, 0, 1024, 758) | the whole face — everything the tube can show |
| **mono** (896 × 555) | **Display** | (16, 73.1, 640, 443.2) | the high-res window: ticks 16…656 × field lines 66…466 — 640 × 400 |
| | **Minimum** | (16, 73.1, 640, 443.2) | the display window — high-res timing has no documented wide opening; if a mono opening is ever confirmed, the envelope grows |
| | **Standard** | (0, 0, 736, 555) | the standard raster: ticks 0…736 (`BLANK` to cycle 184) × all 501 lines — the previous 736 × 501 host raster in face rows |
| | **Maximum** | (0, 0, 896, 555) | the whole face |

- **The Display rectangle is the centring key.** The face includes the blanking margins, so the display
  is not at the face's centre (colour: centre (432, 394.7) against the face's (512, 379)). A host that
  centres the display places its viewport on `Display`'s centre, not the face's.
- **The host chooses a crop** among the three: `Minimum` (no border — still large enough not to clip the
  hardware's largest display), `Standard`, `Maximum` (the whole face). A host may also
  grow the crop size between the three and keep its centre on `Display`, clamped to the face; the
  Emulator offers `MonitorGeometry.Crop(view)` and `CropCentred(w, h)` for that.
- **The host's default window is the monitor's visible glass** (owner's ruling 2026-12-27, #603 Q1):
  colour — the SC1224's 240 × 180 mm (manual p.10 Screen Size) at the display's own per-axis scale
  (0.3375 × 0.33037 mm a cell) = 711.1 × 544.8 face cells, centred on `Display` and clamped to the face
  (Display + 35.6 columns / 30.3 rows a side), rounded out to 712 × 545 cells at (76, 122); mono — the SM124's
  manual gives no glass size (only the 210 × 130 mm display area; its 640 × 400 picture sits in an observed
  black surround of about 0.5 in or more), so the Display centred with equal borders stays: the smaller
  border `Standard` offers on each axis (16 columns and 38.7 rows) → 672 × 520.6 cells at (0, 34).
  `Standard` itself is asymmetric (colour 56 columns left against 144 right, mono 16 against 80) and leaves
  the picture off-centre; the three named crops stay as the table states them, and
  `ScreenGeometry.DefaultCrop` is that window (the glass where `MonitorGeometryTable.GlassWidthMm` is set,
  else `EqualBorderCrop`).
- **The page draws face cells at their physical ratio**: the `screen-geometry` projection carries `cell`
  (`mmPerColumn`, `mmPerRow`, `aspect`); `ui/main.js` sizes the canvas non-uniformly from them and fits the
  available area in millimetres, keeping hard pixels only when both axes are exact integer multiples. The
  offscreen buffer stays device pixels 1:1, so `theStCanvas()`'s digest is unmoved by the stretch.
- **Where it lives:** `TheST.Emulator/Host/MonitorGeometry.cs` (a static table keyed by the `Monitor`
  the machine was started with: the colour and the mono tube), consumed by `ScreenGeometry` and exposed
  in the `screen-geometry` seam projection; the host UI reads it instead of hardcoding numbers.
- **Caveat:** the rectangles are the standard-field geometry. A field with another line count (60 Hz 263,
  high-res 501) maps its lines over the whole face by the tube's vertical normalisation, so the display
  lands inside the same `Minimum`/`Standard` crops (60 Hz standard display: rows 98…674, inside
  Standard); the crops remain valid; only what shows inside them moves, which is the tube's physics.

## 7. The debug artifact: the beam field (T3, #406)

For whoever wants to understand **how** a frame was generated — the `check-beam` witnesses, the teaching
instrument and the book's figures — the model can also hand out the per-tick beam structure behind the
picture. It is a **capture, not the output**: `Video.CaptureBeam` (off by default; no host path reads it;
the tube projects from its own sweep buffer and never depends on the captured copy). When on, the sealed
field is retained and exposed as:

```csharp
public readonly record struct DeSpan(int StartTick, int Ticks);
public readonly record struct ModeSpan(int StartTick, int Ticks, VideoMode Mode);

public sealed class BeamLine
{
    public int Number;           // line index since the field's VSYNC, 0-based
    public long StartTick;       // machine instant of the line's first tick
    public int Ticks;            // the line's duration in 32 MHz ticks (2048/2032/896, or what the tests made it)
    public int SignalOffset;     // into the field's arena; Signal = arena[SignalOffset .. SignalOffset + Ticks)
    public int WordsFetched;     // display-window LOADs (0 when the window never opened)
    public ReadOnlyMemory<DeSpan> Window;    // the DE-high spans on this line (0, 1, 2, …)
    public ReadOnlyMemory<ModeSpan> Modes;   // the plane-mode spans, coalesced, tiling [0, Ticks) (a normal line: one)
}

public sealed class BeamField
{
    public long FirstTick;       // the field's origin: the VSYNC wrap's instant
    public int DurationTicks;    // sum of Lines' Ticks
    public BeamLine[] Lines;     // lines swept from one wrap to the next; the count is emergent
    public ReadOnlyMemory<ushort> Signal;  // arena slice; one 0RGB word per tick on the RGB pins (0 = blank)
    public bool Sealed;          // true only after the wrap
    public bool Overflowed;      // see 6.3
}
```

### 7.1 Invariants (of the sweep buffer and of the captured field)

- `Signal.Length == DurationTicks`; the lines tile the arena with no gap or overlap; each line's cells are
  the colours on the pins at its ticks: a low-res pixel is **4 equal cells**, medium **2**, mono **1**;
  border cells are palette colour 0's then-current value (0 in mono); blanking cells are 0. A colour-0
  store inside a line adds a border edge **beside** the line's carried colour (the tick-0 edge):
  the cells before the store's tick keep the colour the line opened in, the cells after it take the
  new one — the tick-0 edge is never overwritten (#583). A store at the line's own tick rewrites
  that tick-0 edge.
- **No per-line mode value:** a line can carry several plane modes (a `$FF8260`/`$FF8261` store at its
  cycle, a mode-3 stop, a stabiliser switch, a mid-line resolution change). `Modes` is the coalesced list
  of `(StartTick, Ticks, Mode)` spans that tiles `[0, Ticks)`, so "the mode at tick k" is the span
  containing k; a normal line has one span. `Window` (DE high) is a span list for the same reason; a
  normal line has one span. The **cells** are already resolved, so a mid-line change shows in `Signal` as
  a run-width change at its tick (4 → 2 → 1 ticks) and never depends on reading a mode afterwards.
- `Lines[0].StartTick == FirstTick`; `Lines[i+1].StartTick == Lines[i].StartTick + Lines[i].Ticks`.
- A field is whatever the vertical tests produced: 313 lines at 50 Hz (`DurationTicks = 641 024`), 263 at
  60 Hz (`534 416`), 501 high-res (`448 896`), or whatever a mid-field switch made it.
- The colours are resolved (palette already applied; mono already white/black); the field is the picture,
  not an index buffer.

### 7.2 Lifecycle

The tube's sweep buffer is the working copy: written as the beam runs, projected at the wrap, then free
for the next field. With capture on, the sealed field is **copied out** (double-buffered) before the next
field reuses the arena, so a reader can walk a finished frame at leisure while the machine runs on; with
capture off, only the tube's picture leaves the field. `Sealed` is true only after the wrap; the capture
is not on the host path.

## 8. Witnesses, checks and done criteria (T5, #408)

### 8.1 The tickets' own witnesses

- **T1 (#404):** the CPU-visible rows `scn.sync.60hz` (263/313), `scn.mode3.raster` (timing side: 501
  lines), `scn.mode_switch_midline` (no assertion; the write changes the line from its cycle);
  `scn.reset.timing` reads **263** with the dated oracle-column note. A 50→60 Hz switch left in 60 ends
  the field at 263; a switch over the line-263 test and back ends at 313 with `DE` still high to line 308.
  `check-scu-trace`, `check-counters`, `check-video`, `check-geometry` re-based and green.
- **T2 (#405):** `scn.mode8261.shifter` agrees; `$FF8261 = 2` paints mono in a colour-timed line; the
  `$FF8260`/`$FF8261` readback cells can differ; hidden 400-line colour renders (501 lines of 2-tick
  pixels); a mode-3 stop of 8 cycles shifts following rows 4 px; IR carry produces the 4/8/12-px shifts; a
  mid-line palette write lands on its pixel; `check-palette`, `check-picture` green.
- **T3 (#406):** the tube's picture is always `1024 × 758` colour / `896 × 555` mono; 263- and 313-line
  fields answer the same colour face, a 501-line field the mono face; overscanned cells appear beyond the
  old border; a low-res pixel is 2 columns; `OutOfRange` set/clear as in §6.2; the sweep invariants of
  §7.1 hold (`Signal.Length == DurationTicks`, tiling, `Window`/`Modes` spans, a mid-line mode write gives
  two coalesced spans and the run-width change in the cells); the capture exposes the same `BeamField`,
  and is off by default; no per-tick allocation; boot digest unchanged; the sound block origin is the
  picture's `FirstTick`.
- **T4 (#407):** `FrameSnapshot` = the tube picture + the block for the committed field; the Emulator has
  no monitor model and no projection; 313- and 263-line fields give the same `1024 × 758` picture and a
  501-line field the `896 × 555` picture; `OutOfRange` carried through; `check-view`, `check-geometry` and
  the seam projections re-based and green; pointer scale on the live plane latch. The
  per-monitor geometry table (`Display`, `Minimum`, `Standard`, `Maximum`, face cells) is stored in the
  Emulator and a host crop centred on `Display` keeps its centre on it at all three views; the colour
  `Standard` crop is the old 840 × 284 raster in face rows (840 cols × 687.8 rows).
- **T5 (#408):** `check-beam` + the gate + boot folds + docs.

### 8.2 `check-beam` — the synthetic witnesses

Each is a scripted write sequence on the machine, asserted on the **tube picture** and (with capture on)
on the beam field's lines/metadata (no copyrighted demo material):

1. **Right border opened:** 60 Hz over the cycle-376 `H = FALSE` test, back after it — the line's `DE`
   span extends past cycle 376 and the picture shows pixels in the columns the border used to fill.
2. **Bottom border opened:** 60 Hz over the line-263 `V = FALSE` test, back in 50 Hz — `V` stays TRUE to
   line 308; the field is 313 lines and rows after 263 are painted.
3. **50 → 60 stay:** the field is 263 lines (VBLANK 258, wrap 263).
4. **60 → 50 stay:** the field is 313 lines.
5. **Sync scroll:** lines with DE windows giving 186/204/230 bytes; the fetch address advances by the sum
   of the bytes, not a constant stride.
6. **Mode-3 stop:** 8-cycle stop then a valid mode; following rows shift 4 px.
7. **STE 16-px left border:** `$FF8265` non-zero then `$FF8264 = 0`; 16 extra pixels in the line's left
   border.
8. **Hidden 400-line colour:** GLUE high-res timing, Shifter medium; 501 lines of 2-tick pixels.
9. **Reset:** clears the timing latch and sync cell; the Shifter keeps `02` (`$FF8260 = 02` readback); the
   next field is colour-timed 60 Hz with the mono plane.
10. **Mid-line palette write:** lands on its pixel's tick.
11. **Mid-line resolution switch:** the run width changes at the write's tick (4 → 2 ticks).
12. **Mid-field base write (#492):** a `$FF8201`/`$FF8203`/`$FF820D` store inside the active display leaves
    the field's remaining lines on the old screen; the next frame's reload takes the stored base.

### 8.3 Gate and landing

Re-base all checks and run the gate (`scripts/validate.sh` in the worktree, Debug and Release); run the
boot folds and post both pairs if the blessed fold moves; correct `scn.reset.timing`'s Steem column with a
dated note (Steem's own reset selects NTSC; Hatari's reset does not re-run its machine); add the dated
pointers in `design/video.md` (§Raster timing revision marked superseded), `design/system-control-unit.md`
(§18/§19) and `design/emulator-limitations.md`.

## 9. Why the demo techniques are consequences

| technique | mechanism in this model |
|---|---|
| bottom / top border | a frequency write between two vertical tests changes which test matches at its line; `DE` stays open to the next matching V test; the tube picture shows painted rows where the border was |
| right / left border | a write before the `H = FALSE` / `PRELOAD` test opens or closes the window from its cycle; the line's ticks are unchanged (2048) while its painted span grows |
| fullscreen | the same on both axes; the window owns the extra internal slots; the tube picture shows the pixels in the old border columns |
| sync scroll | the display window's fetched word count is the line's length in bytes; the address counter advances per fetch; the swept cells are whatever the counter fetched — no special case |
| 4-px hardscroll / stabiliser | the Shifter's IR/RR reload and reload-miss; the stopped clock and its resume; the shift is the pipeline's state |
| 50/60 mid-field | the vertical tests read the live sync latch (with its one-clock lag): the field ends at the first matching wrap |
| hidden 400-line colour, mixed resolution per line | the plane latch's pixel clock inside the timing machine's window; the sweep cells are ticks, so runs change width mid-line |
| STE hardware scroll, 16-px trick, prefetch | the fetch address/stride registers and `PRELOAD`; the extra fetch and the early window appear as more/earlier cells |
| Spectrum 512 / palette per line | the palette is read at each emitted pixel's tick |
| 0-byte lines, sync-disrupting tricks | the H tests' `BLANK`/`HSYNC` edges are part of the same machine; a line without `DE` is a row of border cells |

## 10. What is not modelled, and open readings

- **Not modelled (by design):** the analog CRT (spot size, phosphor, flyback, geometry, convergence); a monitor losing lock (flagged, not animated — no rolling); genlock / external sync (`$FF820A` bit 0 stored, ignored); STF wakestates (an STF property; the STE's GSTMCU closes them); the blitter's bus occupancy and the DMA sound interrupt surfaces (their own tickets); speed-up / VGA mods; TT/Falcon shifter modes.
- **Open readings (named, not invented):** the vertical-counter residue when both wrap tests are dodged (the community model calls the line count "likely decided when the screen starts — untested"; the live tests are what the border tricks prove); the hi-res sync pulse placement and the exact constant of the Shifter's output latency; the early-GLUE top border (47) is not modelled (the modern 63 is taken); the one-clock FREQ lag (community model) is carried but not separately witnessed.
- **The tree's own deltas that this model deliberately fixes:** `DeAssertOffset` 56 ticks → 56 CPU clocks (224 ticks); the Shifter `Mode` currently reading only `$FF8260`; the two-buffer / committed-picture split replaced by the tube's sweep buffer and its committed picture (the beam field is a debug capture); the `Raster`-per-call selection deleted.

## 11. Tickets

| ticket | title |
|---|---|
| **#403** (parent) | Beam raster: live GSTMCU/Shifter state machine, the simulated tube, the beam-field debug capture |
| **#404** T1 | GSTMCU live raster: H/V tests, live latches, emergent field |
| **#405** T2 | Shifter plane latch and the IR/RR pixel pipeline |
| **#406** T3 | The simulated tube: the machine's display output; the beam-field debug capture |
| **#407** T4 | Emulator: host the tube picture (FrameSnapshot, geometry, view checks) |
| **#408** T5 | Beam raster witnesses: check-beam, suite re-basing, boot folds, docs |

The brief to implement and test the whole is `docs/handoffs/the-st-beam-raster.md`.

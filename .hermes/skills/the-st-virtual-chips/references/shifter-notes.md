# The Shifter's paint: one buffer, three wirings

> **The STE video address registers.** Base is `$FF8201` (high) / `$FF8203` (middle) / `$FF820D` (low,
> A7–A0; bit 0 ignored), and writing the high or middle byte resets the low byte to zero. The video counter
> is `$FF8205`/`$FF8207`/`$FF8209` (high/middle/low): all three answer the running address and are writable
> on the STE, and a store updates the running counter in place (A0 ignored). `$FF820F` is the line step.
> The swapped map (`$FF8205` as base low, `$FF820D` as a line-offset latch) boots EmuTOS fine because both
> its desktop and most titles use a zero base low byte — a non-zero base-low witness in the picture/counter
> checks is the row that catches the swap, and every harness script writing base low must use `$FF820D`.
> The correction is recorded in `design/system-control-unit.md` §15.

`Video` (U401, the GST Shifter) is the one chip where the *display mode* is not a branch in the code but a
wiring. Sources: `research/gst-shifter-implementation.md` §3.3–§3.5, §4.1–§4.3 (ijor's die reading of the
ST Shifter family, transferred where the STE did not change the structure). `design/video.md` is the shape;
this page is what a session implementing or auditing the paint needs to keep in mind.

## The structure, and the names the model uses

| the part | the model (`src/TheST.Machine/Chips/Video.cs`) |
|---|---|
| 16-cell × 4-row word buffer (the study's **IR**); a `LOAD` pushes a word in, the oldest falls out | `_ir[4]`, `Load(word)` |
| four-stage `LOAD` shift register | `_loadStages` |
| 4-bit pixel counter, wrapping at 16 | `_pixelsSinceReload` (saturating) |
| shift path (the **RR**): the reload's four rows | `_rr[4]` |
| the reload: **four `LOAD`s AND sixteen pixel clocks** | `ReloadDue` — never an `if (group % 4 == 0)` |
| clock mux: 8 / 16 / 32 MHz | `PixelTicks(mode)` = 4 / 2 / 1 |
| the chaining, and the palette stage's mask | `Chains(mode)` = 4 / 2 / 1, `PixelsPerGroup(mode)` = 16 × (4 ÷ chains) |

The group is the **buffer's depth**, not the mode: four words in every mode, one chunk write a group, 4 000
a group frame whatever is on screen. Because a group spans 16, 32 or 64 pixel clocks, the counter has always
wrapped by the time the fourth word lands — that is *why* the same four words buy 16, 32 or 64 pixels.

## The mode table

| mode | pixel clock | ticks a pixel | chains | index bits | pixels a group | columns a pixel | memory a 16-pixel raster |
|---|---|---|---|---|---|---|---|
| low (`00`) | 8 MHz | 4 | 4 × 16-bit | 4 | 16 | 2 | 4 plane words (8 bytes) |
| medium (`01`) | 16 MHz | 2 | 2 × 32-bit | 2 | 32 | 1 | 2 words: plane 0 then plane 1 (4 bytes) |
| mono (`10`) | 32 MHz | 1 | 1 × 64-bit | 1 | 64 | 1 (own raster) | 1 word (2 bytes) |

The index width is not a choice: it is the palette stage masking the rows that no longer line up. Medium
therefore reads words 0–1 as planes 0 and 1 for pixels 0–15, and words 2–3 for pixels 16–31.

## Prove the layout before you seed a fixture

A fixture whose seed and whose expected pixels both come from the same wrong reading of the layout agrees
with itself and grades green over a wrong paint. Read the layout off the vendored converters first:

- Steem's med-res scanline reads a **pair** per sixteen pixels — `*(DWORD*)&w[0] = LPEEK(source); source += 4`
  (`steem/code/draw_c/draw_c.cpp`, `GET_SCREEN_DATA_INTO_REGS_AND_INC_SA_MEDRES`) — so a medium line is
  160 bytes of word-interleaved plane pairs, not two 80-byte plane blocks;
- Hatari says the same in one sentence where it handles STE scrolling: *"in med res, 16 pixels are 4 bytes,
  not 8 as in low res"* (`hatari/src/video.c`);
- low res is the same principle with four planes (8 bytes a sixteen-pixel group), which is what makes the
  System Control Unit's `+2` fetch walk correct in every mode.

A right-looking total by the wrong route ("640 ÷ 16 = 40 × 2 planes") is the classic way this goes wrong.

## The palette's pixel grid

The chip samples `$FF8240–$FF825F` **at each emitted pixel**, and a pixel is the mode's ticks: a store's
instants inside a group are `held + ticks·p`, so a journal replay with `held + 4·p` puts every write inside
a medium group at twice its column and reads as a colour seam at the group's tail, not as an exception. The
row that catches it writes a colour twice inside one group and reads the spans back (8 / 12 / 12 for stores
at pixels 8 and 20 of a 32-pixel group; a × 4 cursor reads 8 / 2 / 22).

## Mono is its own law, on its own raster

Same buffer, same reload, different everything else: one 64-bit chain, the SM124's 736 × 501 raster at its
own frame period, the palette bypassed, colour 0's bit 0 inverting the fetched pixels, and the border always
black. A `"one loop for three modes"` refactor is the failure this page exists to prevent — share the buffer
and the reload control, never the paint loop.

## The live raster and the tube (the beam model)

When the GSTMCU's tests run live and the output is a simulated tube's face (design/beam-raster.md), the
rules below are what the model's shape depends on — each one was a red picture before it was a rule.

- **The vertical compares run at cycle 502 of the line (cycle 220 in hi-res) and decide the line that
  begins after the compare; the wrap test stays at the line's end.** Compare against `_line + 1` (the next
  line) so the table's line 63 is still the first line whose `DE` opens — the geometry's Display rect,
  lines 63…263. Two wrong placements to avoid: at the line's *start* the vertical compares and the wrap
  decision fall on the same instant, so the bottom-border trick (60 Hz across the compare, 50 Hz again
  before the line ends) is impossible — any 60 Hz at that boundary wraps the field at 263 instead of
  keeping V TRUE to VBLANK at 308; at cycle 502 but comparing against the *same* line the active window
  shifts one line down. Both halves are needed: compare at 502 against the next line, and sample the
  sync frequency for the wrap inside `EndRasterLine`.
- **The pixel counter's wrap owns its increment.** A reload that also sets `_pixelCounter = 0`
  double-increments at the wrap and shifts the reload grid one clock per group: the picture smears
  (`DeDesskSk` — every glyph repeated a few pixels in), the fetched data is right and the emission is late.
  After a reload the wrap's own `(_pixelCounter + 1) & 15` is the only increment (15 → 0); without a reload
  the same increment takes 15 → 0 too.
- **Border fill must not clear painted cells.** A span clear/fill of the non-window region wipes the emitted
  pixels that spill past `DE` (the mono pipeline does, before its gate), so `FillUnpainted` fills only cells
  whose painted flag is clear and span-fills only the stretches outside the painted range. The flag rides in
  bit 15 of the 0RGB cell (bits 12–15 are free), so the tube keeps one `ushort[]` arena: paint stores the
  marked word (`rgb | 0x8000`, a 4-tick pixel as one 64-bit store), `FillUnpainted` tests the bit, and
  `Project`/`CaptureField` mask `& 0x0FFF` on read — the face and the captured `Signal` stay pure 0RGB.
- **The mono pipeline is pinned by `DE`, not by its reload grid.** Four `LOAD`s are 64 pixels in mono, so the
  first reload lands 48 ticks after `DE` opens; the carry across the line boundary is what puts pixel 0 at
  tick 16. Model it as a line-length-dependent emission shift (`_emitShift = 48` when the line is
  896 ticks / hi-res timing), applied to the paint tick *and* to the gate: a mono pixel paints only where
  its *pin* tick (machine tick − shift) lies in the line's `DE` span (record that span in `DeEdge`). Colour
  lines need no shift (PRELOAD delivers their four words inside the line). Without the gate's pin time the
  stale `RR` bits after the window paint white over the border; without the shift the 640 mono pixels sit
  at ticks 64..704 and the Display crop (16…656) clips the desktop's right 48 columns.
- **The border colour follows the plane latch.** Palette 0 is sampled at pixel time for the border;
  switching `$FF8260`/`$FF8261` changes what colour 0 renders as (white in TOS's low-res palette, black in
  mono), so a plane change must also record a border edge (`BorderEdge(instant, BorderColour())`), not only
  a mode edge. A mono boot that keeps a white surround is that missing edge, not the border colour's law.
- **A mid-line mode write retimes the line from its cycle and never backdates.** A line started colour that
  turns hi-res before its cycle-56 test takes the 896-tick length there (only if the clock has not already
  passed 896); a line that already had its length keeps it until the next line.
- **The video counter reloads per line from the video base plus the field's fetch offset.** Accumulate
  `2 × wordsFetched + 2 × LINEWID` for each line that fetched (wider windows fetch more — the sum is the
  stride, not a constant), reload `VideoBase + offset` at each line's start and zero the offset at the
  wrap. The counter inside a line is arithmetic on the line's fetch grid (`firstWordTick + 16k`, clamped to
  the line's word cap), not a stored field advanced by `DeliverGroup`: words are *derived* — scheduling one
  wake per word is the forbidden per-byte shape (4× the wakes, measured on G8); one wake per completed group
  (the fourth word's instant) is enough for the Shifter, which derives the four load instants from it.
- **A derived accessor read between wakes answers the chip's last wake.** `VideoAddress` reads `Clock`;
  a bench that stops `Engine.Run` between wakes must ask `VideoAddressAt(sampleInstant)` (after running to
  it), and a *future* sample taken before the line's own PRELOAD test ran answers the previous line's state
  (first-word tick −1 → zero words). `Engine.MachineTime` does not advance to the `Run` argument either.

- **The Shifter owns its line and reads `DE` as a level from the wire log.** When the tube is the
  model's output the GSTMCU does not call into the Shifter and the Shifter does not read the GSTMCU's
  fields: it consumes `Wires.De` as a level up to each pixel's pin tick, adopts the current line from the
  reader (`LineGeometryAt(Clock)`) on its own dated wake (the line end, plus one look after cycle 56
  where the line's length is decided) and derives the mono emission shift from the line's length. A
  refactor that leaves even one back-reference (a cast to the driving chip, a `VerticalActive` pull) is
  the thing this shape exists to prevent.
- **The tube is a declared pin-level device seam, not a crossing.** It is off-board: no record, no wake,
  no subscription (and therefore no entry in the crossing catalogue). Every input (`BeginLine`,
  `EndLine`, `DeEdge`, `BlankEdge`, `ModeEdge`, `BorderEdge`, `Paint`, `SealField`) carries the machine
  instant that drove it and the tube files it by that instant into its own line, so the order in which
  the GSTMCU and the Shifter reach it within one instant does not matter. Border colour and plane mode
  carry across the line pulse — a CRT does not reset them there; only blanking clears cells. The tube
  commits and projects its field at the field wrap (VSYNC), where the old per-line-plan model committed
  at the last active group: the harness's first desktop frame (`frames_to_desktop`) can therefore land one
  frame apart between a parent on the old seam and a child on the tube, which is why the G8 gate's
  like-for-like guard accepts windows one frame apart. Expect the ±1 and do not read it as a regression.
- **A reload is always 64 bits of RR, consumed over 64 ticks whatever the mode — and a missed reload
  clears RR only when the RR was exhausted.** The reload check runs on the 16-pixel-clock wrap, which in
  medium (2 ticks a pixel) and mono (1 tick a pixel) fires two or three times inside a group with 1–3
  loads pending; those are not missed reloads. Clearing RR and the bit cursor at every pending wrap turns
  medium and mono to garbage from the first partial wrap (measured: first bad pixel at 16). Clear to
  palette 0 only when the bit cursor has reached the mode's capacity (16 / 32 / 64 bits) and treat the
  partial wraps as no-ops.
- **`$FF8265` prefetch is the line's 21st group; `$FF8264` fine scroll without prefetch loses the two
  edge groups.** Prefetch adds four words to the line's cap (80 low-res, 40 mono) and the groups stay on
  the 64-tick grid. With a non-zero scroll value and no prefetch the pixel counter's phase is off, so the
  Shifter never loads the line's first and last group (the group record's low byte is the group index):
  the RR's exhausted reload then shows palette 0 for the edge 16 pixels (32 columns in low res) and the
  groups in between land at their normal instants.
- **A stopped clock or a mode change leaves the pixel grid off the line's phase; snap it back at line
  start.** In the Shifter's line adoption, before deriving the counter phase, move `_nextPixelTick` onto
  the line's own grid (`delta = ((target − next) % pt + pt) % pt; next += delta; k = (target − next) / pt`,
  `target` = line start + first-group tick). Without the snap a mode-3 stop (the clock resumes at
  `max(next, resumeInstant)`, off the 4-tick grid) or a mode change leaves every following line truncating
  `k`, and the row garbles — pixels still in pairs but shifted by columns. With it the stop moves only the
  rest of the stopped line and the next row is the plain one.
- **Scripted bench writes to the Shifter's registers go through `Video.RegisterShifter` (byte offset =
  address − `$FF8200`), not `SCU.WriteRegister`.** `SCU.WriteRegister(0xFF8265, 1, t)` only stores in the
  SCU's own register array: the prefetch stays off and the line fetches 80 words instead of 84. `$FF8260`
  goes to *both* chips' latches (`Video.RegisterShifter(Video.ModeRegister, v, true, t)` and
  `SCU.TimingLatchWrite(v, t)` — the overload taking an instant records the store so `/RESET` can order
  against it); palette through `Video.RegisterPalette(t, index, word, true)`; sync through
  `SCU.SyncLatchWrite(v, t)`, which takes effect 4 ticks later (one clock), so a write meant for a test at
  tick T must be issued by T − 4.
- **Drive `/RESET` in a scripted bench with `Machine.Reset()` and the reset vector pointed at a `STOP`.**
  `Machine.Reset()` is the host reset hold (assert, run 496 ticks, release) and runs every receiver's
  reset edge; put `STOP #$2700` (`4E72 2700`) at `$200` and the reset vector PC at `$200` so the CPU
  executes nothing, set the latches through their entry points at instants before the assert, read them
  after the release.
- **Measure the face columns and beam spans with one probe run before encoding the expectation.**
  Hand-derived picture numbers are wrong at the edges: an opened right border's `DE` span ends where H
  falls — the HSYNC rise's `H=FALSE` at `LINE − 52` (cycle 460, tick 1 840, 1 616 ticks), not at BLANK at
  cycle 448; a mid-line 8-cycle stop moves the rest of that line 16 face columns (4 medium px), not 8; the
  stopped span itself carries the carried border colour; a per-pixel `$AAAA` pattern's first red column is
  column 114, two after the white pair. Print the row's columns / the beam line's spans once, then encode
  the mechanism-derived figure with the measured one, and treat the design's shorthand ("shifts following
  rows 4 px", "16 extra pixels in the left border") as a claim to test: assert what the mechanism does and
  name the divergence to the owner rather than bending the row to the prose.
- **A block end that comes due on the chip's own clock must re-check, not throw.** In a 448 896-tick
  field the Sound chip's block period equals the field period, so its date and the GSTMCU's field wrap
  can fall on the same instant and the scheduler runs the Sound first, before the frame origin has turned
  over. Treating `next <= Clock` as a fault kills the coroutine (the host then shows no picture at all);
  waking one tick later finds the origin moved and publishes the block. Expect a partial block in a
  short field to publish at the next wrap, so a bench asserting a snapshot on a 501-line field must run
  past the second field, not one.

- **Emission is lazy: a pixel is emitted only when the clock moves past its tick, never ahead of an event.**
  A palette or mode store at instant T advances the pixel clock to T before the latch changes, so pixels
  before T keep the old value and the pixel at T reads the new one (the palette row that writes a colour
  twice inside one group). Any fast path that precomputes a reload's 16 colours must hold them
  (`_held[16]` + `_heldStart`) and paint on flush (`AdvancePixelClockBefore` top, `AdoptLine`,
  `SealField`): a store inside the span splits the block — paint the prefix, then hand the rest of the
  reload back to the general path with `_pixelBit = n`, `_pixelCounter = (15 + n) & 15`,
  `_nextPixelTick = start + 4n`. Flushing late must also file by instant (the tube's `LineOf` path).
- **DE is a wire-log level whose records can arrive after the group record.** The SCU is a separate
  coroutine, so a DE edge for an instant inside a precomputed block may be appended after the Shifter
  has seen the group record. Re-check DE at flush (`_deLevel` and `NextDeInstant() > lastPinTick`): a
  block fast path drops the pixels where DE is low and counts `PixelsEmitted` only for DE-high ones —
  the counters are in the digest, so a faster path that counts differently moves it.
- **The reload ordering rule when `ProcessGroup` merges its advances.** IR is read only at a
  pixel-counter wrap, so a wrap pixel at tick W must see exactly the loads whose instants are ≤ W and
  none after: `ProcessGroup` may run the clock to the next wrap pixel (or the group tick) instead of
  stepping at every word instant, loading on the way the words whose instant has come, and a break-out
  must still load the remaining words in order. Steady state for the plain low-res window: at
  `ProcessGroup(g)` entry the previous group's 16 pixels are still pending (`_nextPixelTick == g − 64`,
  counter 15, bit ≥ 16, four words staged in IR) — the reload fires for that pending group, then the
  record's own four words load.

### Verifying a raster/tube model without the full harness

Two scratch probes (a standalone console project under the scratch dir referencing `TheST.Machine`, never
in the tree) pay for themselves before any `check-*` is re-based:

1. **Synthetic, pixel-exact, per mode.** Set the latches and base through the chip's register writes, seed
   the screen memory with a non-trivial random pattern, run two fields, and compare every pixel of the tube
   face against the pattern decoded from RAM (low/med at the `DE` window, mono at tick 16; decode offset by
   `(16, 0, 0, 0, 0, 0, 1, 1, 1, 0)` planes). This is what isolates an emission/pipeline fault from a
   boot-guess; the RAM decode must be written from the layout, never from the model's helper.
2. **Boot picture vs the parent commit.** Dump the face to a PPM (or raw `ushort`) and build the same probe
   against a detached worktree at the parent commit: the parent's own picture is the triage between "our
   fault" and "the emulator draws that" (the EmuTOS desktop really is a white + green dither in colour and
   a grey dither on the mono face). Compute the column offset of a row against the parent's picture before
   calling a clip (a 48-column offset was the mono pipeline, not the crop), and compare RAM's own screen
   words when the two trees disagree.

3. **Scripted beam witnesses (the `check-beam` shape).** Construct a `Machine`, set `Tube.Capture = true`,
   launch only the System Control Unit and the Shifter (`SystemControlUnit.Launch(); Video.Launch()`), and
   drive the raster by `Engine.Run(t)` followed by a register entry point at exactly `t` (a write is
   RunTo(t) then the call — the engine must already stand at the instant the store lands; never call the
   chip method "for the future"). Read the beam through `Tube.Beam` — `Beam.Lines[i].Ticks`, `StartTick`,
   `Window` / `Modes` spans, `WordsFetched` — valid only after a field seals (run past the wrap), and the
   picture through `Tube.Face`; a colour face row for field line `L` at 313 lines over 758 rows is
   `ceil(L·758/313 − 0.5)`, and a hi-res-timed line on the colour face is black outside its 896 ticks. A
   bench screen at base `$020000` filled `$FF` gives colour 15 (palette default `$0777` → `$0EEE` white),
   and palette 0 set to `$0700` (`$0E00` red) makes border vs pixel visible.

When the machine hangs with no exception, add a temporary guard to the suspect coroutine (`if (next <= Clock)
throw new InvalidOperationException($"<chip> spin: clock={Clock} next={next} …")`, or a time-based watchdog
in `Engine.Run`) rather than reading the model; a 4-second watchdog must be removed before committing
(a slow gate host would trip it). A failed probe build leaves the *old* binary running and prints the old
numbers — check the build's error count before reading a measurement. Locate a frame-time regression with
temporary static `Stopwatch` accumulators around the hot methods (emission, group, line end, seal, sound
block) and delete them before the commit.

**A bench that assumes the 50 Hz colour geometry must select it.** After `/RESET` the sync latch is 60 Hz
(263 lines of 2 032 ticks, active from line 34), so a check written for 2 048-tick lines active from 63 and
`DE` at tick 224 (the counter rows, the stride scenario) writes `$FF820A = 2` at start of bench; the
oracle-suite rows' "ours" column then moves with the model (mid-line switch accepted, sync 00=263 02=313,
reset timing 263, mode 3 / `$FF8261` = high-res) and is re-quoted with a dated note, never edited silently.
A bench that bypasses the bus to set a mode (calling `Video.RegisterShifter` directly) must also tell the
gate array's timing latch (`SCU.TimingLatchWrite(mode)`) — the two latches are different chips' state, and
writing only the Shifter's leaves a "mono" bench walking the 313-line colour raster.

**Re-base the checks from the outside in, and expect each one to test premises, not just numbers.** The
geometry table and the seam rows (`check-geometry`, `check-seam`, `check-io-widths`) re-base first
because they are fast and self-contained; then the benches whose expectations encode the old raster
(`check-view`: `DisplayStart = FirstActiveLine × LineTicks + 224`, the committed picture freezing between
VSYNCs, `OutOfRange` flags instead of null pictures). The big per-pixel checks (`check-video`,
`check-picture`, `check-palette`) still assert the old 840×284 / 736×501 frames — their 50 Hz bench write
is not enough; their row arithmetic and border/picture offsets need re-deriving from the face layout.
When a check's failure survives a change that is plainly in the source, suspect the harness's own
referenced assembly before the model: `dotnet build --no-incremental` the harness and check
`bin/Debug/net11.0/TheST.Machine.dll`'s mtime against the file you edited (an incremental build that
found nothing to do leaves the old assembly in place and the check repeats the pre-fix numbers).

**The raster change reaches checks outside the video family — search the harness for the old raster's
numbers.** A gate run after a raster/tube change reds rows in other suites whose fixtures encode the
old geometry or slot law: `check-scu-registers` and `check-io-polls` (the video counter is the live
address: line start + two bytes per fetched word on the 16-tick grid from tick 176 in 50 Hz, capped at
the window's 80 words; and the SCU answers a bus read at its own wake instant, later than the request,
so sample the counter where the word count is stable — the pre-first-word stretch (line start …
+176) or the post-window plateau (last word tick 1 440 to the next line's first word) — never pin an
exact low byte at an instant the answer drifts across a word slot), `check-phases` (`DeAssertOffset` is
224 ticks = cycle 56, fourteen windows, not the old 56), `check-ipl` (in the default 60 Hz field VBLANK
rises at cycle 502 of line 257 = tick 524 232 and is held to the wrap at 534 416; a line end is 2 032
ticks apart, so line 10 ends at 20 320), `check-timers-interrupts` (Timer B's DE edges from the 60 Hz
window: lines 34…233, opening tick 224, release tick 1 488, 1 264 ticks; and a guest program that
relies on "both timers expired before the unmask" needs hundreds of NOPs of margin — a few hundred
NOPs is a race the raster's bus-answer timing decided), and `check-drive-sound` / `check-host-loop`
(their pre-allocated pixel buffers must be `Columns * Rows * 4` — the tube face's RGBA size: the old
840×284-sized buffers are too small, `Mailbox.TryTake` returns false on a short buffer and the row
reads as "heard no sound" or "0 taken, N was the newest"). A geometry bench that wants the old 50 Hz
colour raster selects it explicitly (`SyncLatchWrite(0x02, 0)` before start), since after `/RESET` the
machine is 60 Hz; and a bench that stubs or drives a chip through a synthetic 50 Hz field uses the
60 Hz numbers unless it selects 50 Hz.

## `$FF820F` (LINEWIDTH) is extra words after the normal line, not a mode

Both vendored oracles read N as a **count of extra words skipped after the normal line fetch**: low-res
stride `160 + 2N`, mono stride `80 + 2N` (Hatari `pVideoRaster += LineWidth*2`; Steem `vc += LINEWID*2`).
N = 1 gives 162 bytes, never 320; N = 2 gives 164, never 640; the register is ignored by no mode. The
model's `0/1/2 → 160/320/640` ladder is therefore a defect, not a wide-line reading. A bench that wants a
plain screen writes no LINEWIDTH — and says so in its comment, or a later session "fixes" the omission in
and shifts the whole fetch.

## CPU-facing register laws (both oracles unless marked a split)

The video block is not just the paint: a CPU probe sees these rules, and a survey suite should pin each
one before touching the model.

- **Byte lanes of the palette**: `$FF8240–$FF825F` returns the high byte at an even address and the low
  byte at an odd address (`io_read_b` / `IoMem_bget` both lane-select); returning the full word for both
  lanes makes a `move.b` at `$FF8240` read blue instead of the red/green high byte.
- **Address masks**: STE base high `$FF8201` and counter high `$FF8205` mask writes to `$3F` (4 MiB
  address space); a counter write clears bit 0 of the low word. The low base byte resets when high or
  middle is written; the counter updates in place.
- **Decode holes fault**: `$FF8210–$FF823F` and `$FF8280–$FF82FF` are BERR in Hatari and Steem; a
  catch-all `$FF` answer accepts stores and hides the missing decode.
- **Void STE registers read `$00`, stores ignored**: `$FF820B`, `$FF8262/$FF8263`, `$FF8266–$FF827F`
  (Steem answers `$00` on STE, Hatari's `IoMem_VoidRead_00`). `$FF8262/$FF8263` are not Shifter latches.
  Even-byte holes `$FF8200…` split between Hatari `$FF` and Steem `$FE`; `$FF820D` bit 0 readback splits
  (Hatari raw, Steem masked at store) — mark those `oracle-split`.
- **Two mode latches, not one**: `$FF8260` feeds GLUE's timing raster (bit 1 = high-res / 501 lines, and
  value 3 also takes the high-res path) while `$FF8261` is the Shifter's plane-mode register. A single
  latch both mis-reads `$FF8261` as dead storage and keeps a mono plane after `/RESET`; the Shifter's
  plane/scroll latches have no reset pin while GLUE's timing latch resets, so `/RESET` clears the
  timing latch and rounds the sync cell to 60 Hz: the next field is colour-timed, 60 Hz, 263 lines of
  2 032 ticks, with the Shifter's plane latch still whatever it was (a mono plane after `/RESET` on a
  machine a guest had left in mono). Both oracles read `$FF820A` = `$FC` after reset (`scn.reset.regs`). A colour→mono write inside an active line must be
  accepted at its instant; re-timing the raster onto an earlier tick trips the scheduler's backdating
  assertion.
- **Scroll pair shares one 4-bit latch**: `$FF8264` and `$FF8265` hold the same HSCROLL value, masked to
  `$0F`. Byte-lane readback is a split — Hatari keeps two masked byte cells; Steem's word-addressed
  Shifter returns the value only on the odd lane. Word readback therefore differs across all three
  implementations; keep our byte-cell choice as `oracle-split` rather than "fixing" it to one side.
- **Sync**: `$FF820A` readback ORs bits 2–7 high in both oracles. Value `$00` selects the **60 Hz**
  count (263 lines of 2 032 ticks: V on at line 34, V off at 234, VBLANK 258, wrap 263) and `$02`
  selects **PAL 50 Hz** (313 lines of 2 048: V on at 63, V off at 263, VBLANK 308, wrap 313) — both
  oracles agree (`scn.sync.60hz`: 00=263 02=313), and the reset value 0 is 60 Hz. A store takes effect
  four ticks later (one CPU clock), so the vertical compares at cycle 502 and the line's own tests
  must be targeted a store earlier than the test tick; bit 0's external-sync use stays stored and
  ignored. A PAL machine is not a strap: only software's later `$FF820A = $02` (which TOS/EmuTOS writes
  in its first frames) makes the 50 Hz field.
- **Counter arithmetic**: the running counter advances 2 bytes per 16-tick slot continuously (Hatari's
  `Video_CalculateAddress`, Steem's `UpdateVideoCounter`); moving 4 words at once when a group is
  delivered quantises a CPU poll to 8 bytes per 64 ticks and lags the beam. A timed sampling scenario
  must account for the harness's bus-answer latency (see `references/check-rows.md`): sample with
  separate one-read benches or staged reads so the answer lands at the intended instant.

A survey suite for this class is two tables — fixed bus-script probes (`check-*-oracles` rows) and timed
stateful scenarios — with `ours` recording the model's current law; the adjudication belongs in
`research/<subsystem>-oracle-comparison.md`, not in a fix diff.

## Cost, and how to measure it

The paint is on the frame-time budget, so the loop's *shape* matters even when its law is right: walking the
group a chain-word at a time (four rows hoisted out of the pixel loop, the bit counted down, the column
stepped, one mask for the mode's index width) costs the same as the old low-res loop; an inner loop per
chain plus one per column costs 0.3–0.7 ms a frame on a G8 boot. Measure with **alternating pairs** against
a detached parent worktree, same command, same `pops_per_frame` on both sides — never three runs of one
tree.

**A tick-accurate tube is a cost of its own against a chunk-plan parent.** Painting per 32 MHz tick (one
arena cell per tick, a lazy per-pixel emitter, spans, `FillUnpainted`, the 1.55 MB face projection) costs
the same screen roughly +0.5–0.9 ms of a desktop frame on G8 — price it against the parent *before*
landing, and record the flat scalar floor once measured: per group the reload, the 16-pixel colour
lookup, the cell stores and the lazy flush; every batching or table shape tried inside it (run buffers,
packed flags, vector or nibble-table gathers, held blocks, wider window runs) measured neutral or small.
That floor is a ruling conversation (the G8 budget), not another inner-loop rewrite.

## The witnesses a paint change owes

- a fixture per mode, compared pixel by pixel against the RAM bits the pattern was seeded from — the full
  window (64 000 low-res pixels, 128 000 medium, 256 000 mono), one row that isolates each plane, and one
  that says the picture is the window's width (a doubled law leaves the tail as border);
- the group and chunk counts of a frame (they must be equal, 4 000 a colour frame);
- an in-group palette row per colour mode, plus the projection row that says the mode reaches the host
  (`MachineHost.Mode`, `FrameModes.ResolutionOf`, `PointerScale.Of`);
- the boot pair **unmoved**: the paint writes no record and takes no wake, so a moved digest or stream is
a finding, never a bless request.

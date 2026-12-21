# The host-side half: a projection in `TheST.Emulator`

A device's *view* is not a chip ticket — the renderer is host-side by design
(`design/disk-drive-model.md` §6) and ADR 0016 puts "the snapshot/view model" in `TheST.Emulator`, which
may not grow a window. Learned on #126's drive view (`a3dcb12`).

## The rules

- **The projection is a pure function of one sample** — `Of(DriveView)`, no state, no cached angle, no clock
  — and that is what makes it checkable: assert that the same sample answers identically whenever it is
  asked, and that a *stale* sample still draws its own instant after the drive has moved on. A renderer that
  keeps its own head fails the second row, which is the drift §3 of the design exists to prevent.
- **Some of the contract is the host's by arithmetic, not by taste.** A timeline is a rolling buffer over
  successive samples, so a pure function of one sample cannot own it; say so in the design's dated note and
  in the ticket, or the next session reads the gap as an omission.
- **Draw the window where the head is inside it.** A write gate opens ~15 bytes before the data mark, so at
  the gate's own instant `SectorUnderHead` is 0 and "the window of the sector under the head" draws nothing.
  Scan the map's Data blocks for the one whose `[Start, Start + CoveredBytes)` contains `BytePosition`, with
  the wrap.
- **Do not re-derive a rule the Machine already has.** #129's span (`ceil(bytes × Length / 6 250)`) lived in
  `DiskDrive`'s private helper; the renderer needed it too, so it was promoted to
  `DiskLayout.CoveredBytes` and both callers use it. An Emulator copy of a Machine formula is the drift a
  check then has to catch — promote instead.
- **Mirror the Machine's enums, and guard the mirror at runtime.** No `TheST.Machine` type belongs in what a
  host binds to — the view's records and enums — so they are re-declared and the projection's switches throw
  on an unnamed value; a check row asserts by reflection that each mirror names exactly the model's members,
  because C#'s exhaustiveness warning cannot see another assembly's enum. **A member added to a Machine enum
  (`BlockFlags` and `TrackBlockFlags` are the standing pair) must land in the mirror and its projection in the
  same commit** — the compiler cannot see the omission, and the gate catches it only when `check-view` runs;
  run that check after any model enum edit, before the full gate. **The rule is the view model's,
  not the entry point's**: `Of` must accept the Machine's sample (`DriveViewProjection.Of(DriveView)` always
  did), so a surface row that walks every exported type fails on the seam it is meant to protect. Walk the
  `View` namespace's types minus the projections, and say so in the row's own detail sentence.
- **A phase is often an index, not the lines' bits.** A chip that keeps its encoder as `0..3` and advances it
  by arithmetic names its four states in a table (`0 = 00, 1 = 01, 2 = 11, 3 = 10`); a view that prints the
  index's bits draws `10` where the machine says `11`. Draw the table, and check the *sequence of states*,
  never the number. The port nibble may carry the index too — say which one the picture means, and do not
  "fix" the chip to make the two agree.
- **A drawn byte read at an idle instant is not asserted.** A DR1/status-style row that happens to sample the
  walk at a column with nothing closed passes with the byte forced to zero — the mutation that stays green
  is the finding. Walk to the instant the closed cell's own column is lit and assert the bit there.
- **A view of a chip's *frame* state needs the chip to commit it; copying the live buffer is a tear.**
  Both host-facing screens here are buffers the chip writes *during* the frame — `Video.ColourScreen` row by
  row from line 39 to 238, `Sound`'s block entry by entry as the sample clock wakes it — so a snapshot taken
  at the host's own boundary holds one frame's bottom under the next one's top. The chips publish a second,
  completed copy (`Video.Frame` at the last group of the last active line, `Sound.Block` at the frame
  boundary) and the projection copies that; measured on #161, at frame 149 the raster in flight already
  differs from the completed picture in 238 432 of 238 560 words. **And a chip that suspends only on its own
  clock never arms the frame boundary**: the requester's date was `_nextSample` while playing, so a sounding
  chip's block published up to one sample interval late (5 120 ticks at 6.25 kHz) and a host reading at the
  boundary got the previous frame — the fix is `Math.Min(_nextSample, _blockStart + Ticks.Frame)`, because the
  design's "fourth run event" is every chip's, not only a stopped one's.
- **The frame's reference is the silicon's VBL period; the round number the model chose is the departure —
  and a snapshot must say which grid each stamp sits on.** A frame is the GSTMCU's vertical-sync period
  (`research/gstmcu-silicon-implementation.md` §5.3: 313 lines of 512 clocks = 160 256 clocks = **641 024
  ticks** here = 20.032 ms, 49.92 Hz); the sound path's 5 000 × 128 = 640 000 (20.000 ms) is ADR 0001's
  **declared departure**, taken so the four sample rates divide it exactly. So `Video.FrameCompletions` and
  `Sound.BlockCompletions` name the same frame for a run's first 148 frames, the picture then trails one frame
  per 626 (641 024 ÷ 1 024), and only 227 of those 626 host boundaries meet a whole raster. Carry each half's
  own first tick and completion count, have the check recompute the beat from `313 × 2 048` rather than judge
  agreement, and treat "one frame snapshot" as a claim to witness, not an invariant: adopting the VBL period
  moves every line payload and the boot pair, so it is the owner's bless. **Name the sides right** — the newest
  study's period is the reference and the ADR's round number is the departure to justify, never the reverse (a
  session that called the raster's 313 lines a "keeper's rounding" of the model's 640 000 was corrected for it).
- **A raster is a raster, not a size: the colour tube and the SM124 are different monitors.** The monitor is a
  **power-on input** — the host names the tube before the chips launch (ADR 0016: a device is the host's, and
  a real monitor is not swapped mid-run) — while `$FF8260`'s low bits are software's mode. A mono machine must
  never receive the colour picture relabelled 640 × 400: the SM124's raster is its own period (501 lines ×
  224 clocks = 112 224 clocks = 14.028 ms, ~71 Hz; `hatari/src/clocks_timings.c`'s
  `ATARI_STF_CYCLES_PER_VBL_HI`, `steem/headers/parameters.h`'s `GLU_MONO_SCANLINES`), one bit a pixel, palette
  bypassed, border black. Model it as **the raster's own geometry plus a nullable picture** (`Colour` → 840 ×
  284 with the buffer; `Mono` → 640 × 400 and *no* picture while nothing paints it), mirror the enum, hold the
  the mirror by reflection, and have the row write the mode register both ways and back. "No picture" is honest; a
  resized colour buffer or an empty picture is the fabrication the field exists to prevent. **Superseded for the
  display output by the owner's beam-raster ruling** (`design/beam-raster.md` §6.5): the machine's output is a
  fixed-size tube face (`TubePicture` — colour 1024 × 758, mono 896 × 555) with an `OutOfRange` flag instead of a
  null picture; the tube device (face geometry, projection of the swept lines at the VSYNC wrap — vertical by
  time within the field, horizontal by tick against the tube's reference sweep) lives in `TheST.Machine`, and the
  Emulator only copies. The nullable-picture shape above is the tree before that ruling — migrate it in the
  raster ticket, never extend it. The per-tick beam field is an opt-in debug capture, not the host path.
- **A record's payload is the producer's own word, not a field with a name.** The group record carries
  `index | line << 8`, so its low byte is the group's index and its high byte is the line's own byte — which
  *wraps* above line 255 on a 313-line raster (line 312 reads 56). A view that prints that byte as "line"
  draws a line that does not exist: name the index, take the line from the raster's own accessor
  (`SystemControlUnit.LineNow`), and say in the type's comment why the record cannot carry it. The general
  shape: when a payload packs two fields into one word, decide per field whether the record has room for it
  before the view promises it.
- **A span over a rolling ring is clamped, and what it cannot draw it counts.** A group log holds its newest
  256 groups while the payload log holds ~64 groups' worth of `MD` records, and `ValueLog.IndexBefore(seq)`
  is a cursor that throws in Debug when the sequence it is asked about fell out of the window — so a span
  easily outruns the payload even when the group is still held. Clamp `from` at `OldestInstant`, skip a group
  whose four words are gone, and report the count (`Undrawn`) in the answer; filling the row from whatever
  record was nearest is another driver's data, which is the defect the by-sequence rule exists to prevent.

## Creating the project

Four edits, and one of them lies:

1. `src/TheST.Emulator/TheST.Emulator.csproj` — `net11.0`, `<TreatWarningsAsErrors>`, references the
   Machine and only the Machine.
2. The harness's `ProjectReference` to it — a tool may reference the layer it tests (ADR 0016 §1).
3. A hand-edited `TheST.sln` entry. **`dotnet sln add` prints "added" and writes nothing on this BOM'd
   file**: add the `Project(...)` block, the six Debug/Release × Any CPU/x64/x86 `ActiveCfg`/`Build.0`
   pairs, and the `NestedProjects` line under the `src` folder GUID yourself.
4. `scripts/check-layers.sh` with its `validate.sh` step, as ADR 0016 §5 asks of the first host project:
   the graph, the TFMs, the Machine's banned host facts, the Emulator's portability.

## What bites in the harness

- **`check-layers.sh` greps must exclude `obj`/`bin`** (the generated `GlobalUsings.g.cs` contains
  `using System.IO`, which fails the Machine's purity row) and must match `ProjectReference.*tools/` rather
  than a bare path, because a csproj *comment* mentioning a tool is not a reference. Name the one legitimate
  exception by file (the Machine's `#if DEBUG` `Stopwatch` in `Engine.cs`) so a second one fails.
- **`DriveView` is ambiguous** once both namespaces are imported; alias the Machine's
  (`using Sample = TheST.Machine.Chips.DriveView;`) rather than renaming the Emulator's — ADR 0016 §2 names
  the Emulator's type `DriveView`.
- **A write's payload is the whole gate content** (12 × `$00`, `A1A1A1`, the mark, 512 bytes, the CRC, the
  first gap-3 byte), not 512 bytes of fill: `DiskMedia.Replace` writes at `window.Start`, so a bare 512-byte
  buffer overwrites the data mark, the track stops carrying a Data block, and `WindowOf(sector)` answers null
  for the rest of the test. After a bulk write the only instant the view can show the window is between the
  gate's start and `EndTick + EraseOff` — sample a little inside, not at `StartTick` on a long track (the
  tick→byte→tick round trip truncates by a byte there).
- **`ImmutableArray<T>` compares by reference inside record equality**: two identical projections are not
  `==` on their face/strip. Compare fields or `Blocks.SequenceEqual`.
- **The projection allocates one small struct per block per call** (~82 on a 9-sector track). Fine at 50 Hz
  for a UI panel — but it is not in the boot path, and it must not be put there without a
  `the-st-perf-measurement` run: G8 is marginal on this host (9.2–10.1 ms of 10.00 for byte-identical code).

## What the check owes

One printed row per acceptance sentence of the design's visual contract, with the measured value in the
unit the design uses (mm, degrees, bytes, ticks) — and where a row is about *agreement at a tick*, drive the
real machine and project at the same instant rather than comparing two literals.

# the-st — next: #165, the decode flip — the block answers, and the desktop is the witness

**Repo**: `/opt/data/the-st-wt/165-decode` (worktree off `/opt/data/the-st`'s clone) — `date -u` at
writing **2026-12-09**. `main` is **`aa7a773`**, and it carries #164 (the engine), #163 (the wire set),
#162 (the CPU's arbitration), #180 (the mono raster), #185 (the palette per pixel), **#182 (the desktop
paints inside the boot's window, and the pair was blessed)**, #184 (the sound frame and the 50 066-Hz
family), #186 (the fetch timeline), #91 and #92. **Every number below was re-taken on that tip**
(2026-12-09), not inherited from #164's brief, from this file's first writing (2026-12-06, `98ee62b`)
or from the ticket.
**Ticket handed over**: **#165** — *"The decode flip: `$FF8A00–$FF8A3F` answers, and the desktop is
pixel-identical"*, `wayfinder:task` on map **#30** (the map itself is **closed** — this is its last
open task), **0 blockers** since #164 and #182 closed.
**Next ticket after this one**: none is charted — #12 (the host layer) is interactive, #103 needs a
board, #176 is G8's host reading and #93/#88/#87/#86/#85 are the silicon map's, so the frontier is the
owner's to chart once the desktop has been seen.
**Session type**: a build with **one non-negotiable witness** — the owner's eyes on a frame. One
sitting for the decode and the captures, a second for the record once he has looked.

---

## 0. The paste-ready kickoff prompt

```
Work the-st's decode flip: ticket https://github.com/laurentprudhon/the-st/issues/165 ("The decode
flip: $FF8A00–$FF8A3F answers, and the desktop is pixel-identical"), on map #30. #164 built U101's
engine behind the pads; #165 is the one commit that lets the guest reach it, and its witness is the
desktop.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh api -X POST repos/laurentprudhon/the-st/issues/165/assignees -f assignees[]=laurentprudhon
git worktree add /opt/data/the-st-wt/165-decode -b 165-decode origin/main

# the two git-ignored links a fresh worktree does not have — the suite needs both
ln -s /opt/data/the-st/tests/680x0/mame  tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full  tests/680x0/full
# research/vendor is #190's problem, not yours: it is tracked as a symlink that points at itself
# (ELOOP), nothing in the gate reads it, and the RTL it names is not on this host. Do not re-create it.
cp -a /opt/data/the-st/roms/. roms/          # the ROMs check out empty (0 bytes) or boot refuses them

export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                  # 0 Warning(s), 0 Error(s)

# the four quick readings, with what they must say on this tip
tools/validation-harness/bin/Debug/net11.0/validation-harness check-blitter        # PASS, 98 ok
tools/validation-harness/bin/Debug/net11.0/validation-harness check-bus            # PASS, 17 ok
tools/validation-harness/bin/Debug/net11.0/validation-harness check-arbitration    # PASS, 30 ok
tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 \
    --screen-out runs/quick/pre.bin --out runs/quick/boot
    # frames_run=1177, frames_to_desktop=786, paint_frame=1027, digest=5d3389ce…, stream=05ff0dc3…,
    # face_bar=389, face_desktop=1307, screen sha256 927dd1f2…, instructions 7 332 834,
    # bus_cycles 17 815 297, pops 37 650.5 a frame, interrupts 5 864
    # (the slow one: cpu-tests --corpus mame = 317 500 / 317 500, ~11 min)

Read first: the ticket body, design/blitter.md §8 (with its "what the flip inherits" block), §2's
dated correction and §8.1, research/blitter-implementation.md §3.3–§3.4, ADR 0019, and §1–§5 below —
they name the seams in the tree and the traps in the order they bite.

Deliver, in this order:
 1. the decode: SystemControlUnit.AccessIo's $FF8A00–$FF8A3F fault becomes a select that hands the
    access to Blitter.Register(offset, value, isWrite, size, instant) — the offset with its lane, and
    $3E/$3F answering zero inside the window;
 2. the ticket's gate: the pre-flip capture and the post-flip comparison, on the gate's own image;
 3. the instrument: check-scu-trace's absence probe names this range and asserts a bus fault — move it
    to a range that is still empty and quote the new line;
 4. one new check-blitter row that a cycle through the CPU's own bus reaches the register file (a 68000
    program, not a direct call to Register);
 5. the record: the pixels, both pairs, the counts, and the re-bless request.

Then: the desktop pixel-identical (M1, the owner's eyes), check-blitter / check-bus / check-arbitration
green, cpu-tests 317 500/317 500, G3 silent, the gate green with G8's own numbers and the load it was
measured at, and the boot pair's movement posted as both pairs with a re-bless request. Do not move the
6.68 ms bar.

Two things this brief inherited from #182 and #184 that its first writing (2026-12-06) could not know:

  * **the baseline must be the painted desktop.** Until #182 the boot's window shut at frame 936, 87
    frames before the desktop drew anything, so a pre-flip capture taken then was the AES's shell tree
    and the pattern — that is the whole of #182. It now settles 150 frames after the desktop's own
    `_evnt_multi` (frame 1 027), so `--frames 1400` runs to 1 177 and its `--screen-out` is the desktop's
    face. Compare those 32 000 bytes byte for byte, and quote `face_bar`/`face_desktop` as the quick
    reading (389 and 1 307 on the pre-flip tip; the pointer's own 72 is inside the second count).
    Prove the dump is not mid-animation with two `--keep-frames` runs at different frames — the same
    screen sha256 is the proof and it costs two boots.
  * **the mono fold row is red on this tip by design.** `EXPECT_MONO_DIGEST` is `65a4ca59…` and the tip
    reads `e0b21e33…`; that is #184's landing and the one constant *its* bless owns, not this ticket's.
    Do not bless it and do not chase it; say so when the shape check is quoted.
```

---

## 1. The frontier, counted 2026-12-09

| ticket | what | blocked_by | takeable |
|---|---|---|---|
| **#165** the decode flip | task | **0** | **yes — this file** |
| #176 G8's absolute budget | a host reading, two runs minutes apart | 0 | a session with a quiet host; not a fix |
| #12 the host layer | grilling, HITL | 0 | interactive only, not this file's work |
| #103 U101's four open measurements | research, needs a board | — | not a session's |

Since this file was first written (`98ee62b`, 2026-12-06) seven landings have moved everything a boot
quotes, and three of them change what this session does:

- **#182 (the desktop's face)** — the settle window now counts from the desktop's own `_evnt_multi`
  (frame 1 027) instead of `_deskstart` (786), because the app spends 241 frames in TOS's own floppy
  probes before it draws. Every run is 241 frames longer, the pair was **blessed** (`dd51e23`,
  `5d3389ce… / 05ff0dc3…`), and `boot` now counts the desktop's face from the screen RAM
  (`face_bar`, `face_desktop`, `paint_frame`). **A pre-flip capture taken by the old brief would have
  been of an unpainted desktop** — the flip's witness is only meaningful from this tree on.
- **#184 (the block's frame and the 50 066-Hz family)** — the colour pair did not move; the mono one did
  (`e0b21e33… / dc2c47a1…`) and its `EXPECT_MONO_DIGEST` is still `65a4ca59…`, so the shape check's
  mono row is red on this tip until the owner blesses that one constant. Not this ticket's.
- **#180 / #185 / #186 / #91 / #92** — the mono raster, the palette per pixel, the view's fetch
  timeline, and two CPU campaigns. None of them touches this ticket's seams; all of them are why the
  counts below differ from the 2026-12-06 text.

#164 closed 2026-12-06: the register file (31 words, the counters the counters, the byte fields on
their own strobes), the loop at one bus access a resume, the window's 64-access counter over both
masters' `AS` edges, `INT` = `BUSY` as a pin level, and `check-blitter` (98 assertions today) as the
witness. **The block still faults**: `SystemControlUnit.AccessIo`'s branch is untouched, so no guest
path exists and the boot pair did not move.

## 2. Environment (verified 2026-12-09)

- .NET **11.0.100** at `/opt/data/.dotnet` (not on PATH); invariant globalization; `nproc` 20.
- **The corpus is not committed**: `tests/680x0/mame` symlinked from `/opt/data/the-st/tests/680x0/mame`.
- **The ROMs are not committed either, and a fresh worktree checks them out empty** (0 bytes): copy
  `roms/` into the new tree (`cp -a /opt/data/the-st/roms/. <tree>/roms/`) or `boot` fails with
  "is not the image the manifest names".
- **The gate**: `bash scripts/validate.sh` — ~15 minutes (it grew two boot rows with #182), and on
  main's last green stamp (**#184's** `runs/20261209T002059Z`, **exit 0**, G8 **6.38 ms** a frame of
  6.68, 6.00 on the desktop, `loadavg` **0.56**) it reads green end to end; #182's own stamp on the
  blessed tree read **1 284 `ok` rows** with G8's absolute the only red, on a host carrying a sibling
  session's boot. **G8's bar is 6.68 ms** (the owner's third of a 20.032 ms frame). This host is
  shared — a wall-clock row measured alone means nothing, so quote the load beside it.
- **The boot pair at this tip** (canonical, `--frames 1400`, Debug, re-taken 2026-12-09 on `aa7a773`):
  **`5d3389ce…` / `05ff0dc3…`**, `frames_run` **1 177**, desktop executed **786** (`paint_frame` 1 027),
  `face_bar` 389, `face_desktop` 1 307, the screen's sha256 **`927dd1f2…`**, `instructions` 7 332 834,
  `bus_cycles` 17 815 297, `interrupts` 5 864, `pops` 26 335 955 `batches` / **37 650.5 a frame** — and
  the same two digest bytes `scripts/cpu-shape-check.sh` carries (`EXPECT_DIGEST=5d3389ce`,
  `EXPECT_STREAM=05ff0dc3`). **The mono pair** is `e0b21e33… / dc2c47a1…`, `frames_run` 1 163, desktop
  776, `paint_frame` 1 013, 7 162 780 instructions, 30 767 709 `batches`, 40 302.8 pops a frame — its
  stream is unchanged from #182's, its digest is not, and `EXPECT_MONO_DIGEST` still says `65a4ca59`.
  Read `EXPECT_*` on the tip before quoting a pair: a brief's figure is a measurement of one commit,
  and `main` moves.
- **The host is shared**: work in `/opt/data/the-st-wt/165-decode`, never in `/opt/data/the-st`.

## 3. What #164 leaves in the tree, line by line

- **`src/TheST.Machine/Chips/Blitter.cs`** — the chip. `Register(int offset, ushort value, bool
  isWrite, int size, long instant)` is the door: `offset` is the **byte offset from `$FF8A00` with the
  byte's lane already in bit 0** (the bus has no `A0`; the System Control Unit puts the lane back
  before the decode), `size` is 1 for a word and 0 for a byte, and the answer is the value on the
  lanes. The rules it already implements, which the decode must preserve: a word write lands both
  halves; a **byte write lands only on `$3A`/`$3B`/`$3C`/`$3D`** and is dropped on a word register; a
  **byte read is answered** (the mux drives the word); `$3E`/`$3F` answer zero. `Pads.Int` is `BUSY`,
  `Pads.BR`/`BGACK`/`BGI`/`BGO`/`BGKI` are the #163 surfaces, and `Accesses`/`SourceReads`/
  `DestinationReads`/`Writes`/`Grants`/`Yields`/`AsEdges`/`CompletedAt` are the instruments.
- **`SystemControlUnit.MasterWordCycle(instant, address, isWrite, value)`** — a granted master's own
  word cycle: the same decode the CPU's cycles use, **no record**. It is how the loop's accesses reach
  RAM, and it is also the method a decode flip does *not* need to touch.
- **`Channels.BlitterCommand`** (internal slot `0x44`) — the control write's log, and the only thing
  that wakes the chip. `$FF8A3C` is answered synchronously (it has to be: the lanes are needed at the
  bus cycle's instant), so the write appends here and the coroutine subscribes.
- **`Machine`** — the Blitter is constructed with `(grant, SystemControlUnit, Timers)`: the grant
  chain, the memory decode, and the MFP's `IGpipPins` for `GPIP3`. It is `Engine.Add`ed **last** and
  `Launch`ed in `Start()`; its coroutine holds one subscription while idle and appends no record,
  which is why the pair cannot move today.
- **`SystemControlUnit.AccessIo`** — **the line to remove**: the `address >= 0xFF8A00 && address <=
  0xFF8A3F` branch that sets `faulted`. Everything else in the I/O page's decode is above it and stays.
- **`check-blitter`** (`tools/validation-harness/CheckBlitter.cs`, 98 assertions) and its
  `scripts/validate.sh` row. The rows the flip must keep are the two byte-field ones and the
  `tas $FF8A3C`-shaped status read — they are the guest's own path.
- **`check-scu-trace`'s absence probe** — it asserts a **bus fault** in this range ("the absence probe
  reached the Blitter's empty range and was refused — 1 bus fault(s) over 127 exchange(s)"). It is the
  one existing row that the flip reddens by design.

## 4. The design, where each sentence lives

- **`design/blitter.md` §8** — the absent/stub contract and the decode flip, plus the dated block
  *"What the flip inherits"*: no-HOG + `tas`, the byte writes, `$3E/$3F`, the line to remove, the
  instrument to move, and that **the pair will move**.
- **§2 and its dated correction** — the strobes are the decode: the four byte fields, the dropped byte
  write to a word register, the answered byte read. EmuTOS's `include/blitter.h` declares
  `UBYTE hop; UBYTE op; volatile UBYTE status; UBYTE skew`.
- **§8.1** — the as-built block: one word is one location, the word in flight surviving a release,
  the window's wrap (and the halted guest), the intervals, the seam that records nothing, the
  pin-level interrupt, and the two source divergences (`NFSR`'s exchange, the suppressed read's
  remainder).
- **`research/blitter-implementation.md` §3.3** — the map's arithmetic: 62 bytes = 31 words, the four
  byte fields packed into `$3A`–`$3D`, and `$3E/$3F` outside the map. **§3.4** — the pad ring, `FC0–2`
  and the two grant segments.
- **`docs/adr/0019-the-bus-is-owned-in-turns.md` §5–§6** — the bus cycle is the quantum, and the
  window is the master's own counter. Nothing in the flip touches either.
- **The study's §4.1 correction** (below the step table) — `FXSR` is gated; the model gates it (B11).

### 4.1 The reading list, issue by issue

| issue | read |
|---|---|
| [#164](https://github.com/laurentprudhon/the-st/issues/164) | its **closing comment** — the engine's record, the two premise corrections, the oracle table, the mutation campaign |
| [#30](https://github.com/laurentprudhon/the-st/issues/30) | the rulings behind ADR 0019 (the window as the chip's counter, the relay, politeness) and its closure comment |
| [#162](https://github.com/laurentprudhon/the-st/issues/162) | the CPU's BUS CONTROL unit and `check-arbitration`'s 30 rows — the machine the flip must not move |
| [#163](https://github.com/laurentprudhon/the-st/issues/163) | the wire set, the relay station and the disk's burst — `check-bus`'s 17 rows |
| [#10](https://github.com/laurentprudhon/the-st/issues/10) | why the absence is a **decode** fact (`design/walking-skeleton.md` §1) — the sentence this ticket retires |
| [#103](https://github.com/laurentprudhon/the-st/issues/103) | the four board measurements that become decidable once the block answers |
| [#12](https://github.com/laurentprudhon/the-st/issues/12) | M1 — the owner's eyes; the witness, not a ticket to open |

And in the tree: EmuTOS's `roms/emutos-1.4/emutos-src-1.4.tar.gz` → `include/blitter.h` (the `UBYTE`
fields), `vdi/vdi_raster.c` 390–420 (the no-HOG start and the `tas` loop), `vdi/vdi_line.c` 200–260 (the
halftone RAM and `X COUNT = 1`); `hatari/src/blitter.c` 1413–1530 (the control write, the byte registers,
`Blitter_CheckAccess_Byte`); the recovered RTL `stBlitter.sv` (the decode: `selected`, `SEL`, `wrWordSel`,
`csRdSel` — and the `4'hF` zero); the study's §3.3 (the map's arithmetic), §3.4 (the pad ring), §4.3 (the
window), §4.5 (the interrupt).

## 5. The traps, in the order they will bite

1. **The ticket's "boot pair unchanged" cannot hold, and that is not a defect.** EmuTOS detects the
   blitter *by the bus error* (§8); the moment the block answers, the detection succeeds, the AES
   takes the blit path, and the record stream changes. The witness is the **pixels** (M1, the owner's
   eyes), not the pair: capture the pre-flip desktop, compare the post-flip one byte for byte, and
   post **both** pairs plus the counts and `frames_to_desktop` **measured on the tip you are about to
   push** with a re-bless request. A blessing that names a pre-rebase commit is a blessing of a tree
   nobody has.
2. **The guest's path is no-HOG and polls.** `vdi_raster.c:398`: `BLITTER->status = BUSY` (the `HOG`
   bit clear) and then `lea 0xFFFF8A3C,a0 / 0: tas (a0) / nop / jbmi 0b`. Three consequences: the
   status **byte** must answer while the transfer runs; the window must give the bus back at 64 counted
   edges and re-request after the guest's own 64 (§8.1); and the `tas` loop *is* the pump — a shared
   blit advances because the guest's poll makes bus cycles. `tas` writes back `$80 | byte`, a **byte
   write with `BUSY` = 1**: a mid-blit control write that must not restart the transfer (the chip
   treats it as a live write and moves no bus).
3. **The decode must carry `size` and the lane.** `Access`'s `instant` is the System Control Unit's own
   wake (`#125`: a cycle is answered at the instant the chip is actually awake), and `address` already
   has `| (lane & 1)` applied for a byte. Hand `Blitter.Register((int)(address - 0xFF8A00), value,
   isWrite, size, instant)` and put the answer on `data`; do **not** fault, and do **not** widen the
   range to make a bank of zeroes.
4. **`$3E/$3F` answer zero — they do not fault.** The RTL's decode is 16 word selects
   (`SEL[i] = selected & iABUS[5] & (iABUS[4:1] == i)`) and the last answers `4'hF: ioOut = '0`. A
   model that faults on them is a decode of 30 locations, and the difference shows up only on a
   `move.w $FF8A3E` a test program writes.
5. **`check-scu-trace`'s absence probe is an instrument, not a design claim.** It asserts that the
   chosen range faults, and its sentence names the Blitter. Re-point it at a range that is still empty
   (a cartridge address, an undecoded page) and quote the new line in the record; deleting the row
   would remove the only proof that a range is empty.
6. **G8 and a desktop that blits.** The VDI's line/raster paths take the blitter on redraws; a
   full-screen masked copy is 48 000 accesses, 1.4–4.2 ms of host time at the boot's ~88 ns a pop
   (`design/blitter.md` §1). The desktop is drawn once, so the steady state may be cheap — measure, and
   read `pops_per_frame`/`bus_cycles` beside G8 (`run.state`): a higher `pops_per_frame` at an
   unchanged `pops`/`bus` ratio is the *guest's* bill (its poll loop is real now), never an emulator
   regression. Do not move the 6.68 ms bar; a re-cut is the owner's word.
7. **The interrupt goes live.** `INT` = `BUSY` now drives `GPIP3` on every blit. The AES polls rather
   than enabling I3, so nothing should interrupt — but a pending bit that was never cleared can
   surface: read `GPIP`, `AER`, `IER` and the boot's `interrupts` count before and after.
8. **The halftone RAM starts at `$FF8A00` and the VDI writes sixteen words** (`vdi_line.c:207`). A
   decode that starts at `$FF8A02`, or that loses the even lane of a word write, shifts every pattern
   by one line — which is a *plausible* desktop, so the comparison is byte-for-byte or it is nothing.

## 6. Done criteria, and who witnesses each

| what | witness |
|---|---|
| the block answers, and `$3E/$3F` answer zero | a 68000 program's cycle through the CPU's own bus (`check-blitter`'s new row); `check-scu-registers`' sweep extended to the block |
| the desktop is pixel-identical | the pre/post captures, then **the owner's eyes** (M1 is never automated) |
| the AES uses the blitter | `BUSY`/`BINT` counts non-zero in the boot's report, and `pops`/`bus_cycles` moving with it |
| the handshake did not move | `check-bus` 17, `check-arbitration` 30, `check-blitter` 98 |
| the rest of the machine did not move | `cpu-tests --corpus mame` 317 500/317 500; G3 silent through the boot |
| nothing added to the frame | `validate.sh` green (G8 6.68), quoted with the load it was measured at |
| the pair's movement is blessed | both pairs, the counts and `frames_to_desktop` on the pushed tip, the owner's word |

## 7. What #165 leaves

- **The frontier after the flip is the owner's**: #12 (the host layer, interactive) and #103 (the four
  board measurements) are the open nodes, and the map gains whatever observing a real AES blit
  suggests. Nothing is blocked on #165 except its own two witnesses.
- **`#103`'s tests 1, 4, 5, 7 and 8 become decidable on a board** once the block answers: the window's
  63/64 (the model's scripted-edge row is the software half), the mask arithmetic's one pixel (B5),
  the fill's `AS` span (B11), and the grant chain's order. If a real STE turns up, those are the runs.
- **B7's coverage stays open**: the four sign/`FXSR`/`NFSR` combinations at `X COUNT = 1` are
  unenumerated, and `hatari/tests/blitter/blitemu.c` is the harness to enumerate them in.

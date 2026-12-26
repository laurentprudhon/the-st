# Running the vendored Hatari as an oracle (headless, realtime, mid-run disk swap, differential snapshots)

When a guest halts or glitches in the-st and the question is "would silicon do that?", the vendored Hatari build
(`/opt/data/cache/hatari-build/src/hatari`, 2.6.1-devel, SDL in `/opt/data/cache/sdl-prefix/lib`) answers it without
a GUI. Recipe proven on the braindamage 3D part:

## Screens, PC, disk swaps

- Env: `SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy`, `LD_LIBRARY_PATH=/opt/data/cache/sdl-prefix/lib`, an isolated
  `HOME` (so the config lands in scratch).
- Machine: `--machine ste --memsize 1 --cpuclock 8 --sound off --vsync off --statusbar off --confirm-quit off
  --tos emutos-1.4/etos256uk.img --patch-tos off --disk-a <first disk>`.
- **Drive it through `--control-socket <unix-socket>`**, not `--cmd-fifo`: the fifo path prints an EAGAIN read error
  every loop iteration and floods the log. Hatari is the *client*: the driver creates an `AF_UNIX` stream socket,
  binds/listens, starts Hatari with `--control-socket <path>`, `accept()`s, then writes command lines:
  `hatari-debug m w 0x<addr>-0x<end>\n`, `hatari-debug r\n`, `hatari-debug screenshot <file.bmp>\n`,
  `hatari-option --disk-a <new image>\n` (hot-swaps drive A: `Change_Options` sets `bFloppyInsert` and the floppy is
  re-inserted without a reset — no dialog, headless-safe). Numbers need `0x`/`$` prefixes; a bare `0f01fe` is parsed
  as decimal and refused. **Every debugger command must carry the `hatari-debug ` prefix** — sending a bare `b …`
  answers `missing arg or unrecognized command: 'b'`.
- **Realtime only.** `--fast-forward on` is unusable on a timing-sensitive guest (braindamage looped on its first
  starfield screen); without it Hatari runs ~realtime and matches the-st's timeline (same swap -> demo start ~40 s).
- Screenshots: **`.bmp`** only in this build (no libpng; `.png` is refused as an unknown dump extension). Convert
  with PIL outside.
- Swap on a guest condition, not a wall clock: poll `hatari-debug m w 0x000f01fe-0x000f0202` every ~0.4 s and send
  `hatari-option --disk-a <B>` when the loader's poll word reads its expected magic (`c60a` for braindamage A).
- Debugger output goes to Hatari's stdout/log; clear a mark before each command and parse only the new tail.
- A guest that fills the screen will not show the oracle's PC unless asked: send `hatari-debug r` (`Next PC:` line)
  beside each screenshot, and remember the-st's crash instant in wall seconds is the swap-to-crash frame delta / 50.
- **A "decoded `.st`" left by a throwaway script can be half a disk.** MSA track decoding (82×2×10 = 839 680 B) vs a
  single-sided reconstruction (419 840 B): a 419 840-byte `.st` boots a loader into a spin or drops the second side
  silently. Boot the store `.msa` directly (`boot --floppy` reads it) or re-decode both sides under a new name first.

## Breakpoints, memory dumps and instruction traces

- Conditional breakpoint with an action file: `hatari-debug b pc = $<addr> :<skip> :trace :once :file <cmds.txt>`.
  `:<skip>` fires only on every Nth match (and must be **>= 2** — `:1` is refused; omit it to hit the first match);
  `:trace` stops Hatari dropping into the interactive debugger; `:once` deletes the breakpoint after the hit;
  `:file` runs debugger commands on the hit. The commands file holds e.g.
  `savebin /path/h.bin $0 $100000` (full 1 MiB physical RAM), `trace cpu_disasm` / `trace none`, `evaluate <expr>`.
- Several breakpoints at different skip counts can be armed in **one** run, giving a ladder of snapshots
  (skips 3, 5, 9, 17, 33, 65 → one savebin each); this bisects a divergence in one 3-minute realtime run.
- Instruction trace: a `:file` with `trace cpu_disasm` enables `<addr8> <opcode…> <disasm>` lines to the log;
  a later breakpoint's file turns it off with `trace none`. Hatari symbol-loading lines (`_bootflags`, …) are
  interleaved in the log — match trace lines with `^0*[0-9a-f]{6} [0-9a-f]{4,6}` and skip everything else.
- To stop an oracle run, kill by PID or process name (`pkill -x hatari`, `kill <pid>`), never
  `pgrep -f <pattern>` inside the same shell command: the pattern matches the wrapper shell's own command line and
  the kill takes your command down with it.

## Differential snapshot against the-st (find where two machines first part ways)

1. Pick a guest instruction executed at a stable point (e.g. a demo handler entry hit once per field) and count its
   hits. the-st side: a scratch probe (`tools`-external, referencing `TheST.Emulator`) dumps 1 MiB on the Nth hit of a
   PC range from the instruction `Observer`; Hatari side: the breakpoint above at the same address with the same
   skip count. After the first hit, the two sides' hit numbering agrees only if the state at hit 1 agreed.
2. Compare the dumps by category, not just a byte count: scene/graphics buffers, stack top (below the initial SP),
   demo variables, and known device state (e.g. the STE DMA-sound pointer + sample buffer differ from the start and
   are usually noise for a graphics question). A matched dump at hit 1 with only device noise confirms the
   divergence starts later; a ladder of hits brackets the first field whose dump shows graphics bytes.
3. At the bracket, diff the *instruction streams*: the-st `--trace F0:F1` (Observer line `frame clock pc opcode`,
   clock in machine ticks) against Hatari's `trace cpu_disasm`. Align both on the anchor instruction's first line
   and find the first PC that differs. A VBL/timer interrupt landing N instructions apart is a *symptom* of a
   cycle drift; the cause is in the field budget.
4. Measure the field budget: count instructions per VBL segment (`$C3062`/VBL entry to entry) and count a known
   tight idle loop (e.g. `bra.s *`) in both streams. Same instruction mix + different per-field counts = one machine
   spends more cycles per field. Break the work into key addresses' clock spans on the-st side and compare each
   against the nominal 68000/blitter cost to see which stall or wait-state is inflated.

## the-st probe side (scratch instruments)

- Scratch probe options that paid off: `--frames N`, `--insert-at FRAME:PATH`, `--frames-csv` (per-frame picture
  digest + fields), `--picture-at F,…` (PPM of the committed tube picture), `--ram-at F,…`, `--ram-hit N[,N…]`
  (1 MiB RAM on the Nth hit of a `--call-lo/--call-hi` range, logged with raster line/cycle from
  `SystemControlUnit.LineGeometryAt(clock)`), `--trace F0:F1`, `--call-max/--ring`, `--write-watch/--read-watch`
  with `--watch-from/--watch-to`.
- **Install the instruction Observer only when the observed window begins** (`--call-from F`): a per-instruction
  observer active from frame 0 makes the run and, in a Debug build, a ~15-frame window cost minutes; installing at
  the window frame costs nothing. `CycleObserver` (bus read/write watch) exists only in DEBUG builds of
  `TheST.Emulator`; a Debug probe without the observer is still ~4× slower than Release, so prefer Release plus
  narrower observation.
- Probe-side pitfalls: the probe's per-frame boundary (`Ticks.Frame` = 641 024 ticks) is **not** raster line 0 — it
  sits mid-field (about line 206 cycle 128 on 50 Hz colour), so take the line from `LineGeometryAt(clock)` rather
  than dividing the tick. A probe that prints `pc` reads the prefetch address (`M68000.PC => _au`): a parked
  `bra.s *` at `$31A` reports `$31E`.
- `--call-from F` installs the Observer lazily at frame F and **restarts hit numbering at 0 from that
  frame**; compare RAM dumps only between runs with the same `--call-from` (or none, numbering from
  boot). `--picture-at` needs the snapshot the probe computes for the requested frames; a Debug probe
  is ~6× slower (Release ~95 s to frame 9 400 against Debug ~9.5 min), so use Release for full replays.
- `LineGeometryAt(clock)` line/cycle can disagree by ±4 between runs for the same clock; quote it as a
  region, not an exact line.

## The second reference emulator — Steem SSE 4.2.0 R10

Vendored beside the repo at `/opt/data/the-st/steemsse-V4.2.0_R10/steem` (the source is the oracle; no
build needed). Read it when the owner asks what another emulator does, or when a frame-timing rule
needs a second opinion beside Hatari — quote file, function and constant.

- **Where the frame timing lives**: `glue.cpp` — `TGlue::GetNextVideoEvent` (the event roster: which
event is next and at what instant), `TGLue::Vbl`, `VBLInterrupt` (the level-4 trap: stacks SR/PC,
autovectors `$70`, clears `vbl_pending`), `update_ipl` (MFP 6 > VBL 4 > HBL 2); `run.cpp` —
`event_start_vbl`, `event_trigger_vbi`, `event_vbl_interrupt`; `cpu.cpp` calls `VBLInterrupt()` when
`Glue.vbl_pending`; constants in `headers/parameters.h` (`GLU_PAL_SCANLINES` 313,
`GLU_NTSC_SCANLINES` 263, `GLU_MONO_SCANLINES` 501, `GLU_RELOADVC_50` 70, `GLU_RELOADVC_70` 0,
`GLU_ENABLEVBI_50` 64, `GLU_HBL_SHIFT` 0; `TICKS8` 4 on a 64-bit build, 1 on the 8 MHz build;
`HblShift = GLU_HBL_SHIFT * TICKS8`).
- **Its frame model (what to quote)**: the counter copies `vbase` (`Mmu.VideoCounter =
shifter_draw_pointer = vbase`, "we copy at start and stop") at `VCount == nLines−3` in colour
(`event_start_vbl`, cycle `GLU_RELOADVC_50` = 70; 60 Hz `RELOAD_VC_50 − 4` = 66, i.e. line 260/66) and at
`VCount == nLines−1` in mono (line 500, cycle 0); the VBL is pending at `VCount == 0` at
`ScanlineTiming[ENABLE_VBI]` = 64 cycles (+4 on STE = 68) in colour and 0 in mono; `VBLANK` is on "a
couple of scanlines" earlier. The reload precedes the request on every tube.
- **Its comments cite real-hardware ordering** ("Video counter is reloaded 3 lines before the end of the
frame (colour); VBLANK is already on since a couple of scanlines") — citable for an ordering, never
above Hatari or the silicon study.
- **Compare three facts, not two**: reload instant, request instant, ordering. Where Steem and Hatari
differ from each other on an instant (Steem's request 68 cycles into line 0, Hatari HBL 0; reload at
line 310 cycle 70 vs HBL 310 cycle 48) and the model lands between them, the ordering is what a witness
grades and the instants are named as residues.

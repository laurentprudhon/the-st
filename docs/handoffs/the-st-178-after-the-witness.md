# #178 after-record — the picture was the bus, not the guest

**Tree**: `/opt/data/the-st-wt/178-brief` (branch `178-brief`, off `main`'s `3179ad9`), **2026-12-06**,
host `870297b033e658`. The gate stamp and the pair are below; every figure is copied from a
`runs/<stamp>/` file, not retyped.
**Landed**: four commits; the fix moves **no record** and leaves the blessed pair byte-identical.
**Held**: #165 still does not land — its second criterion (a boot that blits) is blocked by a *guest*
defect this session found and could not close: the AES's text and icon bitmaps never reach the screen.

## The commits, by slice

| sha | what it was allowed | what moved |
|---|---|---|
| `df9bf5a` | the row: `check-picture` writes a known four-plane pattern into RAM at two bases, points the Shifter at it through `$FF8201/03/05`, and compares all 64 000 window pixels of `Video.Frame` to the RAM bit, plane by plane, at each base | `check-picture` 10 `ok`; `validate.sh` gains a step; nothing else |
| `f6a6caa` | **the fix**: `Video.PaintGroup` takes the four `MD` words from the group record's *sequence*, not from "the last four records at this instant" (`ValueLog.IndexBefore(seq)`); `design/video.md` §2 carries the dated correction | the picture (`68e13082…` → `ccdf5c1b…`), the screen comparison (19 074 → 0 of 64 000 pixels); the pair, the counts and the rate rows **identical** |
| `35b856e` | the instrument: `boot --screen-out PATH` — the 32 000 bytes at `_v_bas_ad` plus the sixteen palette words, with both bases and the hash in the report | nothing (an inert reading: same pair, same instructions, same desktop frame) |
| `e4459b7` | the instrument: `boot --click X Y` — a pointer script through the IKBD (origin pin, walk, left button held), and a `pointer` line in the report | nothing (inert unless asked; the click run's own pair is not a blessed reading) |

## The defect, in one paragraph

`MD0–MD15` is the machine's **data bus**, not a private wire between the fetch and the Shifter. The
System Control Unit writes a record on it for the four video words *and* for every CPU read and every
interrupt acknowledge (`PerformBusCycle`). `PaintGroup` read the group's four words as
`IndexAtOrBefore(instant) - 3`, i.e. "whatever was last on the bus at this 500 ns" — so whenever the guest
read the bus inside the group, the paint shifted its planes onto the intruder's word. Measured on the
blessed tree: **19 074 of the desktop window's 64 000 pixels (29.8 %) painted from another record's data**,
stably across runs, and different between two trees that differ only in how many bus reads the guest makes.
The four words belong to the group record by sequence — the controller writes them and then the group
record in one step, so nothing can interleave — and `ValueLog.IndexBefore` is that read.

## The four questions

**Q1 — is the painted picture the screen, pixel for pixel?** It is now, and it was not. Two defects, and
the brief's hand decode was the third:

- the *hand decode* used a plane-sequential layout (`40 bytes a plane`). The ST's low-res line is
  **group-interleaved**: `base + line*160 + (x/16)*8 + plane*2`, which is why the fetch walks with a `+2`
  step. That is the 23.6 %: not a paint bug, a decode bug. The lesson is written into the skill's
  `references/picture-instrument.md` §2.
- the *paint* was wrong for the reason above. `check-picture`, 64 000 pixels a base at `$0F0000` and
  `$0F8020` (both with `A16` set, the second mid-group):

  ```
     ok    every window pixel of the committed picture is the RAM bit it comes from — 64,000 pixels compared: 200 rows × 320, plane order and all
     ok    each logical pixel is written twice — the low-res pixel is two columns at 16 MHz — 640 window columns, one value in each pair
     ok    a row whose pattern is one plane reads that plane — the four bits land where §4 puts them — rows 0–3: plane p alone is $0→$0222, $1→$0444, $2→$0888, $3→$0111
  ```

  Falsified both ways, restored, rebuilt: dropping `A16` from `VideoBase` (`& 0xFE`) turns 6 rows red
  (`VideoBase = $0E0000`, `60,084 of 64,000 differ`); taking the group's words from the wrong index
  (`- 3` → `- 1`) turns 4 red (`63,936 of 64,000 differ`).
- the *boot's own bytes*: at frames 800 and 1400 the picture decodes to the screen at `_v_bas_ad` with
  **0 of 64 000 pixels differing** (`runs/fix-800`, `runs/fix-1400`), and the picture is the same hash at
  both (`ccdf5c1b…`) — the picture no longer moves frame to frame.

**Q2 — does the AES draw glyphs and icon bitmaps at all?** No. The screen at `$0F8000` holds, after 1 400
frames: rows 0–9 palette 0 (white, no glyph), row 10 colour 15 across the **whole width** (the menu bar's
rule), rows 11–199 the 1 × 1 checkerboard of colours 0 and 2 with the row phase alternating, and the
pointer (its 72 black pixels at rows 92–105, x 152–165 in this run). **No glyph, no icon, no trash.** The
paint is faithful (Q1), so the guest never wrote them: it is the VDI's text/bitmap path, and the trace says
where to look next —
`_v_gtext` ($E1C566) executes **282 instructions in the whole 800-frame boot** (a prologue and an early
return, not a glyph walk), `_vro_cpyfm` 397, while the blit core underneath runs (`_normal_blit` 6 820,
`_linea_blit` 304, `vdi_raster.o` 69) and `_vsf_interior` 33 draws the bar and the pattern. Fills work;
text and bitmap copies do not. **Filed as #182** — `output_text`'s `count <= 0` quick-out
(`vdi/vdi_text.c`, `count` = `CONTRL[3]`) and the clip test are the first two suspects, and the next
instrument is a trace inside `v_gtext` with `CONTRL`, the clip rectangle and the font pointer from the
`.sym`.

**Q3 — why does the picture move when `has_blitter` = 1 and nothing blits?** It does not, any more. The
movement was Q1's: the paint read the data bus, and the flip changes *when the guest reads it*, so the race
resolved differently on every group. Measured:

| tree | picture at frame 800 | picture at frame 1400 | screen |
|---|---|---|---|
| before the fix | `66d4c24a…` | `68e13082…` | `2a63c182…` (identical at both) |
| after the fix | `ccdf5c1b…` | `ccdf5c1b…` | `2a63c182…` |
| after the fix + the flip (`b123977`, a scratch worktree) | `ccdf5c1b…` | `ccdf5c1b…` | `2a63c182…` |

The first divergent instruction, from two 80-frame `--trace` runs, is the one **after** the detection's
read (line 7 594 of `cpu.trace`): the flip executes `$E00C4A nop` at instant 1 512 968; without it the read
of `$FF8A3C` faults and the ROM's handler resumes at `$E00C4E` at 1 513 304, 336 ticks later, with `SP` at
`$F0E` instead of `$F1C` and `D0 = 0` (`1` with the flip). The symbol is `_check_read_byte`, `$E00C44`
(`bios/vectors.S:1382`). So the guest's behaviour really does differ — at the blitter detection and
nowhere else — and the picture difference was the model's, not the guest's.

**Q4 — how does a boot make the AES blit?** It still cannot, and the blocker is Q2. `boot --click 30 6`
(after the desktop: pin at the origin, walk to the menu bar, hold the left button) posts 3 events, the
IKBD reports **11 mouse records**, the button is down at the end, and the pointer is drawn at the menu bar
— the input path works, the AES simply draws nothing on the press, and `Blitter.Transfers`/`Accesses` stay
**0**. A menu is text and boxes; the guest cannot draw either. So #165's "a boot blits" is blocked on the
same ticket, not on the input path.

## #165's state, re-taken on this tree

Re-taken, same host, Debug, `--frames 1400` (each figure from its own `run.state`):

| tree | pair (`digest` / `stream`) | picture | `instructions` | `batches` | `frames_to_desktop` |
|---|---|---|---|---|---|
| `main` + the fix | `998610ee…` / `e2b4fd2b…` | `ccdf5c1b…` | 6 203 508 | 21 791 253 | 787 |
| + the flip (`a7b3c29`) | `b6b708ae…` / `3824273a…` | `ccdf5c1b…` | 6 203 511 | 21 791 114 | 787 |

The flip's pair is **unchanged** by the fix (it emitted no record), and the flip's own pair is the one the
brief's table names. `check-blitter` on the flip tree: **103 `ok`**, as the brief promises. So #165's third
criterion (the desk's painting is unchanged by the flip) is now *met* — the picture is identical — and its
second (a boot that blits) is what remains, blocked on the VDI ticket.

## Found beside the ticket

- **The plane layout in the brief and in the skill's picture reference was wrong** (`40 bytes a plane`).
  Corrected in `references/picture-instrument.md` §2 with the layout and the symptom ("23 % different at
  every shift → suspect the layout"), and in `design/video.md`'s §2 correction block.
- **The shared data bus** deserves the rule, not the incident: `references/picture-instrument.md` §7 —
  "when two drivers share a wire, anchor to the record, never to the instant".
- **The AES's text/bitmap path** — **#182**, with the counts above.

## The traps that were real

1. **A check that builds its own screen proves the paint, not the boot.** `check-picture` is the row that
   makes `--frame-out` evidence; before it, every "the desktop is identical" claim was a claim about an
   unchecked instrument.
2. **`IndexAtOrBefore` on a shared channel is a race with a name.** It reads as exact ("the last record at
   or before") and is only exact when one driver owns the channel. The `MD` channel has three.
3. **A picture that changes between two frames of one run is not the guest.** The screen was byte-identical
   at frames 800 and 1 400 while the picture moved 25 021 pixels: that alone said "the paint is the
   variable".
4. **The pixel phase of a picture is not a shift.** No shift of 0…16 px improved the comparison (0.707 at
   every offset); the difference was a *bit* assignment, i.e. the plane order, not the geometry.
5. **A mouse click that draws nothing is a finding about the guest, not the input.** The counters separate
   them in one line: 11 mouse records and a button down, zero blitter accesses, an unchanged screen.

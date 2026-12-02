# the-st — #130, the book's rows: five video behaviours, one register bound, and the printing other tickets closed

> **EXECUTED — #130's work is done (2026-12-02); the ticket stays OPEN on one word: the pair's blessing.**
> The commits are `9a66dce` (the five behaviours and
> `check-video`, 17 assertions), `7bda9e8` (the book's pass, 4.5/4.6/4.8 and two dated corrections in
> `design/video.md`, one in `research/gst-shifter-implementation.md` §4.7) and `398cfc5` (both scripted
> witnesses and both boot chains re-blessed — one record, the same wake counts), rebased onto
> `origin/main` `c84ea60` (#146's keyboard landed while this session ran). Gate `runs/20261202T063940Z`
> **PASS**, exit 0, G8 **10.70 ms** at n 799 (load 1.23); the
> parent-versus-child series is parent 10.62/10.77/10.40 against child 10.80/10.64/10.60 at load
> 0.34–0.80. **§4's prediction "no pair movement" for the bound was wrong**: the store used to fall off
> the array, so landing it adds one anchor — `$FF8265`'s write at EmuTOS's `Setrez`
> (`roms/emutos-1.4/src/bios/screen.c:586`). The pair is `abfac41f…` / `527c8500…` against the parent's
> `6eb496a1…` / `383024f4…`, every count identical (`instructions=8751322`, `bus_cycles=20921735`,
> `groups=5084000`, `chunks=5084000`, `de_records=508400`, `frames_to_desktop=1123`,
> `pops_per_frame=40486.2`), `run.stream` differing in **one** word — the blessing is asked on the issue
> and not assumed. Everything else in §1–§7 stands as written; §3's `Rows line - FirstActiveLine outside
> [0, 200)` describes the pre-fix guard, and the fix maps a row to its line, not line − 39. Successor:
> `docs/handoffs/the-st-after-130-the-open-frontier.md`.

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — worktree at `/opt/data/the-st-wt/130-book`.
**Ticket**: [#130](https://github.com/laurentprudhon/the-st/issues/130) (`wayfinder:task`, unassigned).
**Tip when written**: `0a50888` (`#145` on `#138` on `#140`), 2026-12-02. **Written after** #131 and #32 were
closed; this is the frontier of the CHIPS campaign's residue and the only ticket that holds a book claim open.

## 0. The ticket moved under the campaign — drive from the book's cells, not from #130's table

#130 was written when thirteen rows of part 4.5/4.6 read `code to follow`. Four were closed by other tickets
(#136, #137, #140) and one landed silently inside #134/#135's surface work. The rows are the book's, not
this ticket's memory; read them in `book/part-4/4.5-the-customs-modelled.md` and `4.6-the-peripherals-modelled.md`.

| #130's row | the book's cell (claim → `state` / `declared`) | today | what #130 does |
|---|---|---|---|
| 1 · fine scroll + the 21st group | §3 ¶`$FF8264`/`$FF8265` shift the line → `not modelled` / `by ruling (payload)`; §2 ¶a non-zero `$FF8265` costs one extra group → `not modelled` / **`code to follow`** | the shift is payload; **the rate is not built** | **build the 21st group**; leave the shift payload |
| 2 · the mode register selects medium and mono | §3 ¶the mode register selects medium and mono → `not modelled` / `by ruling (payload)` | `_mono` is allocated and never painted | **nothing** — it is payload; a `declared` correction only if its wording lies |
| 3 · the port-to-channel map | §2 ¶the sixteen sources → `approximated` / `code to follow` | **closed by #136** | print `modelled` |
| 4 · Timer A | §2 ¶Timer A counts `TAI`/`SINT` → `not modelled` / `code to follow` | **closed by #137** | print `modelled` |
| 5 · the even byte | §2 ¶the window answers odd bytes only → `approximated` / `code to follow` | **closed by #137** | print `modelled` |
| 6 · the video counter's readback | §2 ¶the video counter is software-readable at `$FF8205/07/09` → `not modelled` / `code to follow` | **landed** in #134/#135's surface: `SystemControlUnit.Surface.cs` answers `$FF8207/09` from `_videoAddress`, and `check-scu-registers` asserts it | print `modelled` |
| 7 · a byte write duplicates into both halves | §3 ¶`move.b #7,$FF8240` reads back `$0707` → `approximated` / `code to follow` | `RegisterPalette` stores the word it is handed | **build** |
| 8 · the palette's nibble order, rotated at the pixel | §3 ¶the register nibble is `0 3 2 1` … rotated into RGB → `approximated` / `code to follow` | stored and emitted unrotated | **build** |
| 9 · the border on all 284 rows | §3 ¶the border is written … on every one of the frame's 284 rows → `approximated` / `code to follow` | `FillBorder` paints the active line's two ends only | **build** |
| — · the pixel counter at the window's edges | §3 ¶the pixel counter, not the FIFO, decides which pixel is emitted → `approximated` / `code to follow` | `_column` is a flat 32 columns a group; `PixelOffset` is computed and never used | **build** |
| 10 · the PSG's select | §6 ¶the sixteen registers through the select at `$FF8800` → `not modelled` / `code to follow (#26)`; ¶an unwritten port reads `$FF` | #26's | **nothing** |
| 11 · the pen's registers | §7 ¶the pen's two position registers → `not modelled` / `code to follow` | #147's (the port block); the pen itself is ruled out | **nothing** — re-home by comment if #147 does not name it |
| 12 · the disk wired | §3 (the FDC table) → `code to follow (#125)` | #125's (open: the boot with a disk mounted is owed) | **nothing** |
| 13 · `Read Track` | §3 ¶`Read Track` returns the track's byte stream → `code to follow (#127)` | #127's | **nothing** |

**So this ticket is five video behaviours, one register bound, and a printing pass over cells other tickets
already earned.** Nothing of the PSG, the pen, the disk or the mono screen is in scope; building them to flip
a row is the mistake this table exists to prevent.

## 1. The five behaviours, with the code as it stands

Read `design/video.md` §3 (the pixel counter), §4 (the register file), §5–§5.1 (the two screens and their
constants), §6 (scroll — the offset and the extra group) and `research/gst-shifter-implementation.md` §3.6
(the `1 8 4 2` order), §4.7 (the offset is added in the shift path), §5 item 6 (`$FF8260` is two registers).
ADR 0012 §1–§3 is the ruling that the shifter commits a screen.

1. **The palette's byte duplication** (`Video.RegisterPalette`, `SystemControlUnit.cs:881`). The MFP-side
   call is handed a `ushort writeValue`; a `move.b` arrives with the byte in one lane, and the register stores
   it unshifted. The part duplicates a byte into both halves. **The size is known only at the SCU**, which
   has `size` and `lane`; either duplicate there before the call or pass the size in — and **decide what the
   palette anchor records** (§4). The claim is the latch, not the pixel: `move.b #7,$FF8240` then
   `move.w $FF8240` must read `$0707`.
2. **The palette's rotation** (`Video._palette` and the emission at `PaintGroup`). The stored word is the
   part's order (`0 3 2 1` for the weights `1 8 4 2`); the RGB word is formed **at the pixel**. Today
   `_palette[colour]` is emitted as stored, so every non-zero colour is a nibble permutation of itself. Keep
   the latch in the hardware order (it reads back as written) and rotate in `PaintGroup` — `design/video.md`
   §5's 0RGB word.
3. **The border on all 284 rows** (`FillBorder`, called only at a delivered line's ends). Rows
   `line - FirstActiveLine` outside `[0, 200)` return before painting, so the top 39 and bottom 45 rows keep
   whatever the buffer was initialised to (black), not palette colour 0. Paint every row of the frame —
   blanked lines included — from palette colour 0. **This is invisible at boot** (palette 0 is `$0000`), which
   is why it needs a check, not a screenshot.
4. **The 21st group** (`SystemControlUnit.cs:328, :381`). `GroupsPerLine = DisplayTicks / GroupTicks` is a
   constant 20 and both the delivery and the group-index bound use it. `$FF8265 ≠ 0` asks for **one extra
   delivery per line — 21, 4 200 a frame** (`design/video.md` §6). The prefetch's stored bit is Video's
   (`_shifter[0x25]`); the SCU can read it through `Video` when it schedules, the way `$FF8260`'s direction
   already reaches the SCU with no wire (`SystemControlUnit.cs:83`). **G5's 4 000 a frame stays exact** because
   GEM does not scroll — that sentence belongs in the commit and in the book's deep dive.
5. **The pixel counter at the window's edges** (`PixelOffset`, `_column`, `PaintGroup`). `PixelOffset` is
   `(_shifter[0x20] & 0x0F) | (_shifter[0x21] & 0x0F)` — it reads `$FF8260` and `$FF8261`, the mode and the
   scroll, not `$FF8264/65`, and nothing uses it. `design/video.md` §3 (Option B) says the counter is state,
   enabled at `DE`'s edges, loaded with 31 at the last reload of a mid/mono line, and that the 1–2 unloaded
   words at the edges are the counter's, not the FIFO's. Whether the current flat 32-a-group arithmetic is
   the counter's step or the FIFO's fill is the question this row asks; the low-res path is the one to build.

**The shift itself (0–15 px) stays payload.** It is a value, not an instant — the book says so
(`by ruling (payload)`) and the skeleton's §5 deferred it. `$FF8264`'s "starts sixteen pixels late and ends
sixteen short" is the counter's consequence and follows the counter, not a new scroll model.

## 2. The register bound — a defect, and not a payload question

`Video._shifter` is `new byte[0x24]`, and `RegisterShifter` indexes it with `offset & 0x3F` where the SCU
passes `address - 0xFF8000` (`SystemControlUnit.cs:885`). `$FF8264` and `$FF8265` therefore index 0x24 and
0x25 — **past the array** — so their stores are dropped and their reads answer 0. That is why `PixelOffset`
cannot work even if something used it. The payload ruling covers the *shift*, not the register: a program
that writes `$FF8265` and reads it back must get its byte. Size the array to cover `$FF8265` and read the
offset from 0x24/0x25 — and note that no golden moves today because GEM writes neither.

## 3. Nothing in the gate can see a pixel

`grep -rn 'ColourScreen\|MonoScreen' tools/` is empty. G5 counts groups, `DE` and chunks; G6 reads the boot's
own symbols; M1 (the picture) is the owner's eyes and is never automated. So every behaviour above needs a
check of its own, and the shape is `check-disk`'s: a **68000 program through the real bus** (the decode is
what the claim is about), then assertions on the chip's committed state (`machine.Video.ColourScreen`,
`machine.Video.RegisterPalette`, `scu.Video…`). Add `tools/validation-harness/CheckVideo.cs`, register it in
`Program.cs` and the `usage:` block, and add the row to `scripts/validate.sh`.

Rows the check should own, one per behaviour, in the book's words:

- `move.b #7,$FF8240` reads back `$0707`, and the pixel emitted for colour 7 is the rotation of the word the
  program wrote (assert both — the latch and the pixel).
- a non-zero `$FF8265` makes the line 21 deliveries (count `GroupDeliveries` across one line), and the frame
  4 200; with `$FF8265 = 0` it is 20 and 4 000.
- `$FF8264 = n` starts the line's first active pixel 16 columns late and ends it 16 short.
- every one of the 284 rows carries palette colour 0 outside the window — set palette 0 to a non-zero value
  first, or the assertion proves nothing.
- `$FF8264`/`$FF8265` read back what was written (the bound).

## 4. The pair, and what is allowed to move it

- **Duplication moves the pair if it happens before `Video`'s anchor.** `RegisterPalette` logs
  `Anchor(Channels.Slot(1, "palette"), value)` — a *record*, so `$0007` → `$0707` changes the digest. Decide
  the anchor's meaning first (record the bus's byte, or the register's word) and say it in the commit; then
  measure `boot --frames 1400`, post both shas with the counts (instructions, bus cycles, pops a frame,
  desktop frame), and **ask the owner — a re-bless is asked with both shas, never assumed**.
- **Rotation should not move the pair** (pixels are not records): say it with the counts, not with silence.
- **The border and the mono screen are display state** — no record, no pair movement; the check asserts the
  buffer.
- **The 21st group only exists on a scrolled line.** GEM does not scroll, so the boot pair should be
  byte-identical; verify with `batches`, `GroupDeliveries` and `pops_per_frame` before claiming it.
- If a fold moves and the counts move with it, that is a finding against the change, not a blessing to ask
  for. ADR 0015 and `scripts/cpu-shape-check.sh`'s `EXPECT_*` are the CPU's; this ticket's pair is the boot's.

## 5. The printing pass

Do it **after** the code, one commit, and keep the two levels consistent (4.4 §6: a detail row flipping means
its summary row's `state`/`declared` moves too):

- `4.6 §2`: the Timer A row, the channel-map row, the falling-edge row and the even-byte row → `modelled`
  (`#136`, `#137`; the re-homing comment of 2026-11-30 is on #130). The section's opening sentences — "Timer
  A is absent, the port-to-channel map numbers its lines by bit, an edge is detected by level, and the window
  answers the even byte" — are the book's own claims and are now false; rewrite them, do not strike them.
- `4.6`'s summary row for `U203`: `declared: code to follow: Timer A, the port-to-channel map, the edge rule,
  the even byte` → what is actually left (`—`).
- `4.5 §2`'s video-counter row → `modelled`, and the "In one page" sentence that says the counter cannot be
  read back.
- `4.5 §3`'s palette / border / pixel-counter rows → `modelled` as their commits land; the mode and the two
  scroll registers stay `by ruling (payload)`, and the deep dive on `$FF8265`'s extra group keeps its point
  (a deferred value that moved a rate) with the rate now built.
- **Do not print `4.6 §4`'s ACIA rows** — #146 wires the part and owns that flip; `check-acia` already runs,
  and the book still says `Stubs.cs` because the part is not in `Machine`.

`bash scripts/verify-book.sh` is the book's gate; run it with the code gate. Rows are claims — a row is never
softened to match the code, and never printed before the code carries it.

## 6. Order, gate, commits

1. **The bound** (`_shifter` to cover `$FF8265`, `PixelOffset` from 0x24/0x25) + `CheckVideo.cs` with the
   readback row. No pair movement; no book change yet.
2. **The palette** — duplication and rotation, one commit each: the first asks the pair question.
3. **The border** — 284 rows; the check sets palette 0 non-zero.
4. **The count and the counter** — the 21st group, then the pixel counter's edges; G5's sentence and the deep
   dive.
5. **The printing pass** — every cell from §5 in one commit.

One commit per gate-green point: `bash scripts/validate.sh` (G1–G8, none waived), and the book's
`verify-book.sh` whenever a `.md` under `book/` changes. Worktree only — the primary clone is shared with
other sessions.

## 7. Traps this week paid for

- **#130's own table is stale**: row 6 landed, row 2 is payload, row 11 is #147's, rows 12–13 are #125/#127.
  Drive from the book's cells and the code, never from the ticket's summary.
- **`by ruling (payload)` is not `code to follow`.** Building the mono screen or the 0–15 px shift to flip a
  cell is scope the owner deferred; the two cells that look like gaps and are not are the mode and the scroll.
- **The `_shifter` bound is a defect, not a ruling** — a store that falls off an array is not "payload".
- **An anchor's value is a record.** A behaviour that changes what is logged moves the pair even when the
  screen does not.
- **G5's 4 000 groups is exact for GEM**; 4 200 on a scrolled line is the row's whole point. Never widen G5 to
  make a scrolled check pass.
- **The book is two levels** (part summary + section rows) and both must agree; 4.5 §1 and 4.4 §6 say why.
- **Do not read §6's PSG rows or §7's pen rows as yours** — #26 and #147 own them, and the pen is ruled out of
  the machine entirely (the owner: *we don't emulate the pen and the paddle*).

## 8. References

`design/video.md` §3–§6, §9–§10; `docs/adr/0012-the-shifter-commits-a-screen.md` §1–§3, §5;
`research/gst-shifter-implementation.md` §3.6, §4.7, §5 item 6; `design/walking-skeleton.md` §5 (the payload
deferral this ticket is allowed to respect); `book/part-4/4.4-what-is-not-modelled.md` §1, §6 (the four states
and the five `declared` values); `book/part-4/4.5`, `4.6`; `src/TheST.Machine/Chips/Video.cs`;
`Chips/SystemControlUnit.cs` and `.Surface.cs`; `tools/validation-harness/CheckDisk.cs` (the check's shape);
#125's comment of 2026-11-29 (why a check drives a program through the bus).

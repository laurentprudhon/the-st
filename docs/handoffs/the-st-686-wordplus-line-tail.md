# #686 — 1st Word Plus 2.02 draws garbage cell bitmaps after the end of a line (mono high res)

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `7aee8325`; sources unchanged since
> `bb719785` (where the sitting's measurements were taken): `git ls-tree -r HEAD -- src tools tests '*.sln' |
> sha256sum` = `ab6334d7…` on both, `src/TheST.Machine` = `1cfd9ee2…`. Ticket: #686 (`bug`, filed from the
> sitting #412). Branch: `686-wordplus-line-tail`. The sitting's probe scripts and dumps:
> `/opt/data/cache/the-st-wordplus-sitting/` (README there names each file).
> `faadfc2f` above it is docs-only (#690's brief): sources byte-identical, `ab6334d7…` both sides.

## Next ticket

**#686** — the second of the sitting's three findings (parallel frontier: #685 the keystroke Shift, #686 here,
#687 the TOS 1.62 halt). This is a search first: the paint and the page are proven faithful, the guest's screen
bytes carry the band, and no witness in the tree yet names the routine that writes it.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 686-wordplus-line-tail /opt/data/the-st-wt/686-wordplus-line-tail origin/main
cd /opt/data/the-st-wt/686-wordplus-line-tail
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-686; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-view         | grep -c '   ok '    # 96 ok, 0 FAIL
$H check-picture      | grep -c '   ok '    # 23 ok, 0 FAIL
$H check-frame-rgba   | grep -c '   ok '    # 11 ok, 0 FAIL
$H check-frame-rect   | grep -c '   ok '    # 17 ok, 0 FAIL
$H check-boot-image   | grep -c '   ok '    # 27 ok, 0 FAIL
$H check-seam         | grep -c '   ok '    # 23 ok, 0 FAIL
$H check-host-loop    | grep -c '   ok '    # 27 ok, 0 FAIL
```

Taken on `7aee8325` in a throwaway worktree (`/opt/data/the-st-wt/briefs-685-687`).

## 1. What the tree hands you

| the ticket's claim | the tree today |
|---|---|
| the paint is faithful to the guest's screen bytes | 0 of 256 000 sampled pixels disagree between the face the shell delivers and the 32 000 bytes at `_v_bas_ad` (`$00044E`, `MemoryView.VideoBaseAddress`, `src/TheST.Emulator/Debugger/MemoryView.cs:64`; the base is `$0F8000`). Do not chase the page or the frame path. |
| the band is in screen memory, deterministic | `/opt/data/cache/the-st-wordplus-sitting/screen-after-typing.bin` — 32 000 bytes, sha256 `de0e93312d80bcf6a08bd44db4b3617f7007f54f9db0a1004f6a4056d7ba0190`; three dumps a second apart identical. The render is `screen-after-typing.png`. The after-Return page (`screen-after-return.png`) carries the same dither cells across the blank page. |
| the cells are dither bitmaps, not glyphs | e.g. the dither run at `$0F8A03` = `$55` in the dump (row 32 of 80 bytes, bytes `80 e0 35 55 55 …`); in the after-Return dump, 39 cells of `11 11 11 11 01 00 01 00 00 00 00 00 00 01 00 01 …`-class 8 × 16 patterns and 20 of the `ff ff ff 55 aa 55 aa ff` class, 608 cells sampled with 296 distinct bitmaps. |
| not the VDI blitter | `screen-after-typing-blitter-off.bin` (poked EmuTOS `_blitter_is_enabled` `$00359A` 1 → 0 while paused, resumed, retyped) differs from the on dump in **9 bytes, all rows 122–131** — the one changed character's cell; the band is identical. |
| how the sitting reached the state | Release `TheST.Host` from the sitting's `bb719785` shell, `--port 8081 --store` a copy of the owner's, EmuTOS 1.4 UK, `monitor mono`: `power off`, `disk-insert 0:718297d3b38e787b`, `power on`, 12 s; drive the desktop by seam `pointer` posts (picture px, zoom 1, mono scale x 1 / y 1.108 host px per count): Disk A icon (33, 44) double-click ×2; window scroll-down arrow (308, 252) `×6`; `WORDPLUS.PRG` icon (218, 196) double-click; ~12 s to the OPEN FILE dialog, OK (252, 358), then the "This file does not exist" dialog OK (269, 232); type `key-down`/`key-up` posts. Scripts: `launch-mono.py`, `seam-client.py`, `screen-memory.py`, `blitter-toggle.py` in the sitting directory. |
| the TOS 1.62 comparison is blocked | #687: the same disk under TOS 1.62 UK mono halts at `$00171A` before drawing. |
| the search instruments in the tree | seam `debug-break mem:<addr>` fires on a RAM write and pauses (`Breaks.MemoryChanges`, `src/TheST.Machine/Breaks.cs:83–108`; parsed `src/TheST.Emulator/Seam/Debug.cs:140–151`); `debug-mem <addr>:<len>` returns each cell's `value/setAt/previous/previousSetAt` (`CellHistory`, `MemoryView.cs:12–17`) — `setAt` dates the write; `debug-cpu`/`debug-disasm` read the PC and the words; harness `boot --trace` writes `cpu.trace` (`tools/validation-harness/BootCommand.cs:166, 475, 564`) and `--ring` appends the last instructions. |
| the harness has no door to launch the app | `--click X Y` is a single press-and-hold (`BootCommand.cs:150–162`), not a double-click sequence; the witness today is a seam-driven probe shell. |

## 2. The asks, in the order to take them

1. **A1 — name the writer.** Reproduce the state in a probe shell (the table's steps), then arm
   `debug-break mem:f8a03` (or another band byte from the dump) and trigger the redraw (type a key; Return
   redraws the page). On the condition pause read `debug-state`, `debug-cpu` (pc, next) and `debug-mem` of the
   band cells (their `setAt`); if the PC is in TOS/EmuTOS resolve it with `debug-emutos`, if in the app disassemble
   around it with `debug-disasm`. Deliverable: a comment on #686 naming the routine and what it reads (the
   app's line buffer, a font/pattern source, or a VDI call) — the fix is not sized before this is answered.
2. **A2 — cut the cause the search names.** If the writer is the app's own renderer reading a buffer, find why
   the buffer holds garbage under this machine where the owner's real ST shows white (a TOS call's answer, a
   hardware register's read, uninitialised memory we hand differently); if it is a TOS/EmuTOS VDI pattern fill,
   the path is the VDI and the machine's part underneath it. Do not touch the paint.
3. **A3 — a witness that can fail.** Today's witness is a seam scenario: after typing one character on a fresh
   document, screen memory at `_v_bas_ad` reads `00` (white) right of the cursor to the window edge and in the
   lines below, where the dump has dither/noise cells. A gate row needs a harness door to launch an app from the
   desktop; file that door as an instrument ticket rather than fudging a row, and quote the seam scenario in the
   record meanwhile.

## 3. The bar to reproduce

- `check-view` 96, `check-picture` 23, `check-frame-rgba` 11, `check-frame-rect` 17, `check-boot-image` 27,
  `check-seam` 23, `check-host-loop` 27 — 0 FAIL; `scripts/validate.sh` as the tree leaves it (G8 is the box's —
  quote it with the host and `loadavg`).
- `src/TheST.Machine` stays `1cfd9ee2f836…` unless the search lands the fault in a chip — then a machine landing's
  rules apply (quote old/new colour and mono pairs and ask the owner's blessing).
- The record `docs/handoffs/the-st-686-after-wordplus-line-tail.md`: the writer's PC and routine, the before/after
  screen-memory rows, the seam scenario quoted.

## 4. Traps

1. **The paint is not the defect**: face = screen memory on 256 000 sampled pixels; a change to the paint would be
   wrong until a screen-memory reading moves.
2. **Mono screen memory is inverted**: bit 1 = ink, `$00` is white (the app clears to `$00`). Do not read bit 0 as
   ink.
3. **A face row is not a memory row**: the face is 896 × 555 with the 640 × 400 picture drawn into the Display
   rectangle at (16, 73.1), 1.108 face rows per picture row (`screen-geometry` projection) — map with the
   projection, not by eye.
4. **`_v_bas_ad` is `$00044E`**, not `$04F2`; projection arguments travel as `arg` (not `argument`) and are hex
   `addr:len`; `debug-poke`/`debug-break` need the machine paused or a condition.
5. **`debug-break mem:` fires at a batch boundary after the write** — the `debug-cpu` PC can sit a few instructions
   past the store; read the cells' `setAt` and `debug-disasm` around the PC before naming the instruction.
6. **TOS 1.62 comparison is blocked by #687** — do not spend a sitting on the OS split until it lands.
7. **The owner's host on port 8080 is his session**: probe on another port with a copy of the store.

## 5. Reading list

- **#686** (body and the sitting's measurements); **#412** (the sitting); **#685**, **#687** (the sibling briefs).
- `tools/validation-harness/CheckPicture.cs`, `CheckFrameWire.cs`, `CheckView.cs`, `BootCommand.cs`
  (`--click` :150, `--trace` :166, `--screen-out` :137); `src/TheST.Emulator/Seam/Debug.cs` (:40–190 the break descriptors, :208–300 `debug-mem`/`debug-poke`); `src/TheST.Machine/Breaks.cs` (:83–108);
  `src/TheST.Emulator/Debugger/MemoryView.cs` (:12–17, :64).
- `design/emulator-limitations.md` (the register a reading would move) and `design/host-layer.md` §6 (the seam's
  debug doors).
- `/opt/data/cache/the-st-wordplus-sitting/README.md`, its dumps and scripts.

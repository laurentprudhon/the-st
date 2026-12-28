# #686 — 1st Word Plus 2.02 draws garbage cell bitmaps after the end of a line (mono high res)

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `7aee8325`; sources unchanged since
> `bb719785` (where the sitting's measurements were taken): `git ls-tree -r HEAD -- src tools tests '*.sln' |
> sha256sum` = `ab6334d7…` on both, `src/TheST.Machine` = `1cfd9ee2…`. Ticket: #686 (`bug`, filed from the
> sitting #412). Branch: `686-wordplus-line-tail`. The sitting's probe scripts and dumps:
> `/opt/data/cache/the-st-wordplus-sitting/` (README there names each file).
> `faadfc2f` above it is docs-only (#690's brief): sources byte-identical, `ab6334d7…` both sides.
>
> **Revised after the search (2026-12-28, record `the-st-686-after-wordplus-line-tail.md`, readings re-taken on
> `e58547bc`):** A1 answered (the writer is EmuTOS's VDI `vro_cpyfm` → `bit_blt` on the blitter), and after the
> #687 landing **A2 fixed** on `f38da28e` (the model's `FXSR` extra read stepped the source by the line's Y
> instead of X — `Blitter.cs` `FetchSource`, one condition; `check-blitter` 106 → 108 rows; the EmuTOS colour
> and mono fold pairs unmoved). **A3 remains**: the gate row waits on #698 and on the disk (not in the tree) —
> see the record's §6. The §1 table carries the corrections (the earlier "not the blitter" row was wrong: the
> flag is re-enabled before the drawing).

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
| not the VDI blitter | **CORRECTED — it is the blitter.** `screen-after-typing-blitter-off.bin` (poked EmuTOS `_blitter_is_enabled` `$00359A` 1 → 0 while paused, resumed, retyped) differs from the on dump in **9 bytes, all rows 122–131** because the flag is **re-enabled before the drawing**: it reads `1` again at the editor (the desktop's `Blitmode(G.g_blitter)`, then the app — driver log 2026-12-28: poked at desktop 0, `flag at editor = 1`). Poked 0 *at the editor* and read back at each key, the CPU path draws clean; the blitter path is the faulty one, and the fix is one condition in `Blitter.cs` `FetchSource` (§1 of the record). |
| how the sitting reached the state | Release `TheST.Host` from the sitting's `bb719785` shell, `--port 8081 --store` a copy of the owner's, EmuTOS 1.4 UK, `monitor mono`: `power off`, `disk-insert 0:718297d3b38e787b`, `power on`, 12 s; drive the desktop by seam `pointer` posts (picture px, zoom 1, mono scale x 1 / y 1.108 host px per count): Disk A icon (33, 44) double-click ×2; window scroll-down arrow (308, 252) `×6`; `WORDPLUS.PRG` icon (218, 196) double-click; ~12 s to the OPEN FILE dialog, OK (252, 358), then the "This file does not exist" dialog OK (269, 232); type `key-down`/`key-up` posts. Scripts: `launch-mono.py`, `seam-client.py`, `screen-memory.py`, `blitter-toggle.py` in the sitting directory. |
| the TOS 1.62 comparison is blocked | #687: the same disk under TOS 1.62 UK mono halts at `$00171A` before drawing. **Landed** (#706, `f38da28e`) — the comparison is open again, and 1st Word Plus reaches its editor under TOS 1.62. |
| the search instruments in the tree | seam `debug-break mem:<addr>` fires on a RAM write and pauses (`Breaks.MemoryChanges`, `src/TheST.Machine/Breaks.cs:83–108`; parsed `src/TheST.Emulator/Seam/Debug.cs:140–151`); `debug-mem <addr>:<len>` returns each cell's `value/setAt/previous/previousSetAt` (`CellHistory`, `MemoryView.cs:12–17`) — `setAt` dates the write; `debug-cpu`/`debug-disasm` read the PC and the words; harness `boot --trace` writes `cpu.trace` (`tools/validation-harness/BootCommand.cs:166, 475, 564`) and `--ring` appends the last instructions. |
| the harness has no door to launch the app | `--click X Y` is one press pair at one position (`BootCommand.cs:1019–1056`: down +6, up +40, down +46, up +52 after the desktop paint — a select + double-click since #262); there is **no sequence** of clicks with waits on the guest's state; the witness today is a seam-driven probe shell or the Machine-API driver. Filed as **#698** (the A3 instrument ticket; corrected there on 2026-12-28: the click pair exists, the scripted sequence is the door). Note the sitting's icon coordinates are window-layout dependent — `WORDPLUS.PRG` was (225, 237) in another geometry, and the `OPEN FILE` selection must be checked (one run opened `A:\FORMATS\FORMAT.DOC`). |
| **who writes the band (A1, answered)** | EmuTOS's VDI: the app calls `vro_cpyfm` (op 109 = `$6D`, block `CONTRL` `$38EF0`) and `bit_blt()` (`vdi_raster.o` `$E1B600`) drives the blitter (`$FF8A3C` BUSY write, `tas` poll at `$E1B806–$E1B80A`; the `debug-break mem:fbe90` pause sits at PC `$E1B80C`). Source and destination are the **screen** (`fd_addr = 0`, `s_form = d_form = $0F8000`), not an app buffer: the 8 px line-insertion shift (e.g. (32,120)-(612,135) → (40,120)) and the 16 px Return page scroll (`vdi_info` `$8474`: 597 × 256 from (24,72) to (24,88), `skew_idx=2`, skew byte `$C8`). The VDI frame's blitter registers are right; the model's `FXSR` extra read stepped Y (record §1). Details on #686; the record has the figures. |
| **the cause and the fix (A2, answered)** | `src/TheST.Machine/Chips/Blitter.cs` `FetchSource`: `lastOfLine = extra || …` → `!extra && (…)` — the `FXSR` extra read takes the X increment (Hatari `blitter.c:736`, RTL `isX`), not the line's Y. Two new `check-blitter` rows (X 2 / Y 6 and the reversed X −2 / Y −8 case) fail on the parent and pass with it (108 rows). The drive's witness: before, the 8 px shift is 932 bits off the ideal; after, 0 bits off, page `$00`; EmuTOS colour/mono folds unmoved (§4 of the record). |
| the blit runs with `_blitter_is_enabled` poked off **before** the launch | **not a valid A/B** (the flag is re-set to 1 at the editor; the poked pair only re-copied the band). Poked 0 at the editor and read back at each key: the CPU `fast_bit_blt` path draws the line clean, the blitter path was the garbage. |

## 2. The asks, in the order to take them

1. **A1 — name the writer. ANSWERED (comment on #686, 2026-12-28).** The writer is EmuTOS's VDI, not the app:
   `vro_cpyfm` (op 109) → `cpy_raster` → `bit_blt` (`vdi_raster.o` `$E1B600`) drives the blitter (`$FF8A3C`), and the
   pause on `debug-break mem:fbe90` sits at PC `$E1B80C`. Both forms are the screen (`$0F8000`): a screen-to-screen
   copy. (The "blitter ruled out" sentence in the first version of this line was wrong — the flag-off pair was
   invalid; see the record §1.) Do not redo the search; read the record's §1.
2. **A2 — cut the cause the search names. ANSWERED AND FIXED (`686-blit-frame`, on `f38da28e`).** The cause was
   the blitter model's `FXSR` extra source read stepping by the line's Y instead of X (`Blitter.cs`
   `FetchSource`: `lastOfLine = extra || …` → `!extra && (…)`), not the frame — the VDI's registers for the
   8 px shift (`skew=$C8`, X −2, Y −8, 37 × 16, masks FFF8/FFFF/00FF) are what `vdi_raster.c` gives. Two
   `check-blitter` rows added (X 2 / Y 6; reversed X −2 / Y −8), failing on the parent and green with the fix;
   the driver's screen is clean (932 bits off the ideal shift → 0; page `$00`); EmuTOS colour/mono fold pairs
   unmoved (no re-bless). The record §1–§4 has the figures. Note: the earlier "blitter ruled out" was the
   `_blitter_is_enabled` flag being re-set at the editor (§1).
3. **A3 — a witness that can fail.** Remains. The witness exists as the driver scenario (record §3); a gate
   row in `validate.sh` is missing three things: the harness door (#698: `--click` is one press-and-hold, a
   double-click sequence with waits is not expressible); the owner's disk `718297d3b38e787b` is not in the
   tree (a gate row must skip cleanly without it, the TOS 1.62 row's convention); and the row itself
   (assert `_v_bas_ad` rows 56–71 right of the text and rows 72–343 all `$00` after typing `abc` at the
   editor — fails on `f38da28e`, passes with the fix). The TOS 1.62 variant is unblocked by #687 but shares
   the same door and needs the owner's TOS image.

## 3. The bar to reproduce

- `check-view` 96, `check-picture` 23, `check-frame-rgba` 11, `check-frame-rect` 17, `check-boot-image` 27,
  `check-seam` 23, `check-host-loop` 27 — 0 FAIL; `scripts/validate.sh` as the tree leaves it (G8 is the box's —
  quote it with the host and `loadavg`).
- `src/TheST.Machine` stays `1cfd9ee2f836…` unless the search lands the fault in a chip — then a machine landing's
  rules apply (quote old/new colour and mono pairs and ask the owner's blessing). **Landed:** the fault is in the
  blitter model (a chip); both EmuTOS fold pairs are unmoved (record §4), so no re-bless and no owner's word.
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
4. **`_v_bas_ad` is `$00044E`**, not `$04F2`; projection arguments travel as `arg` (not `argument`) and are **hex
   address, decimal length** (`debug-mem fbe90:20` = 20 bytes, not `$14`); `debug-poke`/`debug-break` need the
   machine paused or a condition. Seam `pointer` posts take **int** `dx`/`dy` — a float fails `DecodePost`'s
   `GetInt32()` and the server answers a bare `Error` with no id (the client hangs).
5. **`debug-break mem:` fires at a batch boundary after the write** — the `debug-cpu` PC can sit a few instructions
   past the store; read the cells' `setAt` and `debug-disasm` around the PC before naming the instruction.
6. **TOS 1.62 comparison is blocked by #687** — do not spend a sitting on the OS split until it lands.
7. **The owner's host on port 8080 is his session**: probe on another port with a copy of the store.
8. **`debug-disasm` misprints `move.b #imm,abs.W`** (`11FC 0002 8A3A` → `move.b #$02,$000002`): quote the words
   from `debug-mem` (#699). A break on `debug-break pc:e167f4` (`_GSX_ENTRY`) did not fire on a keystroke; a break
   on `mem:20ca` (the write at the VDI entry) does, but it pauses before the PTSIN copy — read the app's PTSIN
   through `debug-cpu` `d1`.

## 5. Reading list

- **#686** (body and the sitting's measurements); **#412** (the sitting); **#685**, **#687** (the sibling briefs).
- `tools/validation-harness/CheckPicture.cs`, `CheckFrameWire.cs`, `CheckView.cs`, `BootCommand.cs`
  (`--click` :150, `--trace` :166, `--screen-out` :137); `src/TheST.Emulator/Seam/Debug.cs` (:40–190 the break descriptors, :208–300 `debug-mem`/`debug-poke`); `src/TheST.Machine/Breaks.cs` (:83–108);
  `src/TheST.Emulator/Debugger/MemoryView.cs` (:12–17, :64).
- `design/emulator-limitations.md` (the register a reading would move) and `design/host-layer.md` §6 (the seam's
  debug doors).
- `/opt/data/cache/the-st-wordplus-sitting/README.md`, its dumps and scripts.

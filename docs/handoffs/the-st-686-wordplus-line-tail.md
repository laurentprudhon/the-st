# #686 — 1st Word Plus 2.02 draws garbage cell bitmaps after the end of a line (mono high res) — CLOSED

> **Closing state, 2026-12-28** (host wslc). Closed by the #698 landing (branch `698-desktop-script`, merged
> after `78b401ed`): the A3 witness row is in the tree. The record is
> `docs/handoffs/the-st-686-after-wordplus-line-tail.md` (§1 the cause, §2 the fix and its rows, §3 the
> driver's witness, §4 the folds, §6 the row); the door's record is
> `docs/handoffs/the-st-698-after-desktop-script.md`.
>
> **The tree today.** A1: the writer is EmuTOS's VDI (`vro_cpyfm` → `bit_blt` → the blitter), a
> screen-to-screen copy (`$0F8000`) — 8 px line shift and 16 px Return page scroll. A2: `Blitter.cs`
> `FetchSource` — the `FXSR` extra source read takes the X increment, not the line's Y (one condition; two
> `check-blitter` rows, 108 total, red on the parent, green here; the EmuTOS colour/mono folds unmoved). A3:
> `check-wordplus --floppy PATH` (the owner's disk, a documented skip without it) launches 1st Word Plus
> through #698's scripted pointer (Disk A → `WORDPLUS.PRG` → the two dialog OKs), types `abc` at frame 2250
> and Return at 2300, and grades the screen memory at `_v_bas_ad`: the typed cells hold ink, right of the
> cursor reads `$00`, the cursor is on line 2, the page below reads `$00` (8 assertions, PASS; on the
> pre-#710 model the band and the garbage page — FAIL). `validate.sh` runs it after `check-play`, skipping
> unless `WORDPLUS_DISK` names the disk.

## 1. what the tree hands you (the answers)

| the ticket's claim | the tree today |
|---|---|
| the paint is faithful, the band is screen memory | confirmed: 0 of 256 000 sampled pixels disagree; the dump is deterministic. The paint and the page were never in it. |
| who writes the band | EmuTOS's VDI: `vro_cpyfm` (op 109) → `cpy_raster` → `bit_blt` (`vdi_raster.o` `$E1B600`) drives the blitter (`$FF8A3C`); the app's calls are well-formed. `record §1`. |
| the blitter flag off? | **not a valid A/B**: `_blitter_is_enabled` (`$359A`) is re-set to 1 at the editor (desktop `Blitmode`, the app). Poked 0 at the editor, the CPU `fast_bit_blt` path draws clean — the blitter path was the faulty one (`record §1`). |
| the cause | `src/TheST.Machine/Chips/Blitter.cs` `FetchSource`: `lastOfLine = extra || …` made the `FXSR` extra read step by the line's Y instead of X (`Hatari blitter.c:736`, `bltCounters.isX`); the VDI's 8 px shift (`skew $C8 = FXSR|NFSR|8`, X −2, Y −8, 37×16, masks FFF8/FFFF/00FF) then read four words left per line. Fixed in #710 (`!extra && (…)`); `check-blitter` 106 → 108 rows. |
| the folds | unmoved: EmuTOS 1.4 colour `82335cea…`/`8c4f675e…`, mono `12c25539…`/`7ab87ff8…`, desktop 1121/1191, instructions 17 103 054 / 17 802 497 — no re-bless. |
| the witness | `check-wordplus --floppy PATH` (8 assertions), `scripts/validate.sh`'s wordplus row (`WORDPLUS_DISK`), `record §6`. |
| the TOS 1.62 comparison | unblocked by #687 (#706); 1st Word Plus reaches its editor under TOS 1.62. A TOS 1.62 variant of the witness would need the owner's TOS image (`TOS162_DIR` rows) — no ticket. |

## 2. residue — not #686's

- **#698** (the scripted pointer door) landed with this closing: `--click FRAME:X:Y[:d]` repeatable, the
  10-frame double press inside the AES's ~22-frame window (`gl_dclick`), the settle from the last scripted
  action (`the-st-698-after-desktop-script.md`).
- **#699** (`debug-disasm` misprints `move.b #imm,abs.W`) — open, unrelated.
- **#702-703**, **#705** — sibling briefs on other subjects.

## 3. traps worth keeping (from the record, §4)

1. The paint is not the defect; mono screen memory is inverted (bit 1 = ink).
2. `_v_bas_ad` is `$00044E`; `debug-mem` length is decimal, address hex; seam `pointer` `dx/dy` ints.
3. `debug-break mem:` fires a few instructions after the store — check the cells' `setAt`.
4. The blitter flag is re-enabled at the editor; an A/B must be poked at the drawing and read back there.
5. `--click`'s double press must sit inside ~22 frames (press +6, second press +16); a legacy `--click` at
   +6/+46 only selected.
6. The desktop's frame depends on drive A's media (381 with the disk, 1121 empty) — measure a launch
   script's frames with the disk mounted.
7. The app redraws line 1 on Return: the band is on the line without Return, the garbage on the page with it.

## 4. reading list

- `docs/handoffs/the-st-686-after-wordplus-line-tail.md` (all figures and stamps).
- `src/TheST.Machine/Chips/Blitter.cs` `FetchSource`; `tools/validation-harness/CheckBlitter.cs` (`TheSkew`,
  the two `FXSR` rows); `tools/validation-harness/CheckWordplus.cs`; `tools/validation-harness/BootCommand.cs`
  (`--click`).
- `emutos-src-1.4/vdi/vdi_raster.c` (`bit_blt`, `skew_flags`), `hatari/src/blitter.c:736`.

# #686 — after: 1st Word Plus 2.02 draws garbage cell bitmaps after the end of a line (mono high res)

> **Record, 2026-12-28** (host wslc; probe shell `--port 8186 --store` a copy of the owner's, Release `TheST.Host`
> built from the worktree, EmuTOS 1.4 UK, `monitor mono`). Brief executed as it stands on `origin/main` at
> `7ddb7bff`; the readings below are re-taken on `e58547bc` (`src/TheST.Machine` = `1cfd9ee2…` on both; the full
> `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` is `1b292f2e…` on `e58547bc` and on this docs commit
> — #690/#695 landed analysis sources and harness changes between the brief's `ab6334d7…` and `e58547bc`, none in
> the machine). Docs only: no source line moved.
>
> **Verdict: A1 answered — the writer is EmuTOS's VDI `vro_cpyfm` → `bit_blt` (a screen-to-screen copy of
> `_v_bas_ad`, not an app buffer) and the blitter chip is not the cause. A2 and A3 are not landed; the ticket
> stays open.** A1 is the comment on #686 (2026-12-28); findings beside it filed as #698 (harness desktop-launch
> door) and #699 (`debug-disasm` abs.W operand). The brief is revised in the same docs commit for the remainder.

## 1. the writer, measured (A1)

- **The break.** `debug-break mem:fbe90` (a dot in the page the Return redraw fills) fired on Return; at the
  pause `debug-cpu` PC = `$E1B80C`, inside EmuTOS `vdi_raster.o` (`$E1B600` in `etos256uk.sym`; `debug-emutos`
  names no statement there). The bytes around it are the VDI's blitter driver — `hwblit_raster()` inlined in
  `bit_blt()` (`vdi_raster.c` 365–415, 588–773):

  ```
  $E1B7E4  222F 003A       move.l 58(sp),d1
  $E1B7E8  31C1 8A38       move.w d1,$FFFF8A38   ; Y COUNT
  $E1B7EC  11C4 8A3B       move.b d4,$FFFF8A3B   ; LOP
  $E1B7F0  11FC 0002 8A3A  move.b #$02,$FFFF8A3A ; HOP = source
  $E1B7F8  11C0 8A3D       move.b d0,$FFFF8A3D   ; SKEW / FXSR / NFSR
  $E1B7FC  11FC FF80 8A3C  move.b #$80,$FFFF8A3C ; BUSY (start)
  $E1B802  41F8 8A3C       lea $FFFF8A3C,a0
  $E1B806  4AD0            tas.b (a0)
  $E1B808  4E71            nop
  $E1B80A  6BFA            bmi.s $E1B806        ; the wait loop
  ```

  (Words quoted from `debug-mem`; `debug-disasm` misprints the abs.W operands — see #699.)
- **The VDI call.** `vro_cpyfm`, opcode 109 = `$6D`, from the app's block (`CONTRL` `$38EF0`, `INTIN` `$38F06`,
  `PTSIN` copied to `$77E4`): `CONTRL` `[6D 0004 0000 0001 0001 0000 0002 0003 0003A2F4 0003A2F4]`. Source and
  destination MFDB are the same pointer `$0003A2F4`, whose `fd_addr` is 0 → **the screen** (`s_form = d_form =
  v_bas_ad = $0F8000`, `v_planes` `$20C6` = 1, `v_lin_wr` `$20C8` = 80, all read and right). No app buffer and no
  font source in the path: the copy reads the screen and writes the screen.
- **The two frames seen.** The character-insertion shift — PTSIN (32,120)-(612,135) → (40,120)-(620,135), the
  rest of the text line copied 8 px right (typing a character also calls `vswr_mode(3)` → `vsf_interior(1)` →
  `vr_recfl` of the new 8 × 16 cell `(24,56)-(31,71)` → `vswr_mode(0)`; the cell fill comes back white, no
  dots). The Return page scroll — `vdi_info` at `$8474`: `b_wd=597 b_ht=256 s_xmin=24 s_ymin=72 d_xmin=24
  d_ymin=88 s_xmax=620 s_ymax=327 d_ymax=343 plane_ct=1 s_form=d_form=$0F8000 s_nxln=d_nxln=80 op_tab=3`:
  (24,72)-(620,327) copied to (24,88).
- **The skew path.** For the 8 px shift `bit_blt()` takes `skew_idx=2` (equal spans, right-to-left, skew +8):
  `src_x_inc = dst_x_inc = -2`, skew byte `FXSR|NFSR|8 = $C8`, end masks `$00FF / $FFFF / $FFF8`.
- **The blitter is ruled out.** On a fresh power-on, `_blitter_is_enabled` (`$359A`) poked 1 → 0 **before**
  launching (read back `0000`): typing `ABCD` + Return gives the same dotted page as the flag-on run (screen
  memory `sum(byte != 0)` = 6775 in both; same page bytes). With the flag 0 the VDI runs `fast_bit_blt()`
  (`vdi_blit.S`, pure CPU) on the same frame and writes the same garbage. Two independent implementations
  produce it, so neither the blitter model nor a chip register is implicated.
- **When it starts.** On a fresh boot the first typed character on line 1 is clean (its cell fill is white);
  the dots appear with the next character — the first 8 px shift blit — and the Return scroll then copies the
  dotted line down the page. A `vr_recfl` cell fill is white, so the fill is not the writer.

## 2. the witness, before/after

| witness | before | after this session |
|---|---|---|
| band byte `$0F8A03` after typing on line 1 | `$55` | unchanged (no code changed) |
| `check-view` / `check-picture` / `check-frame-rgba` / `check-frame-rect` / `check-boot-image` / `check-seam` / `check-host-loop` | 96 / 23 / 11 / 17 / 27 / 23 / 27, 0 FAIL (brief, `7aee8325`) | 96 / 23 / 11 / 17 / 27 / 23 / 27, 0 FAIL on `e58547bc` (re-taken) |
| `src/TheST.Machine` | `1cfd9ee2…` | `1cfd9ee2…` (unchanged) |

The sharpest proof of the session is the break itself: the write that puts the dot into `$0FBE90` lands at
`$E1B80C`, inside the VDI's blitter driver started by a `vro_cpyfm` whose source is `$0F8000`.

## 3. what the tree hands the next session (A2)

- The two VDI blit paths (`bit_blt` on U101 when `_blitter_is_enabled`, `fast_bit_blt` on the CPU when 0) agree
  byte for byte on the same garbage: the common input is the 76-byte `blit_frame` (`vdi_info` at `$8474`) that
  `bit_blt()`/`cpy_raster()` build from PTSIN and the MFDBs, plus the screen bytes they read.
- Next concrete step: dump `vdi_info` (`$8474:76`) **at the `vro_cpyfm` entry of the 8 px shift** (the first
  character after the first — not the scroll), and check `s_addr`, `d_addr`, `s_xmax`, `d_xmax`, `inner_ct`,
  `dst_wr`, `src_wr` against `vdi_raster.c` 655–732 for the `skew_idx=2` case (s_addr/d_addr are computed for
  the lower-right corner there). The value seen at rest after a scroll was `s_addr=0x000177D6`,
  `d_addr=0x000FF8EC` — not the screen pointers that arithmetic gives; re-read it at the shift to see whether
  that is a stale field or the wrong arithmetic.
- Blocked on #687 for the OS split: the TOS 1.62 comparison of the same blit is still unavailable (C3 of
  `design/os-incompatibilities.md`).

## 4. traps that were real

1. **A seam `pointer` post's `dx`/`dy` must be integers.** A float (`-287.0`) fails `DecodePost`'s
   `GetInt32()`; the server answers a bare `Error` message with no `id`, so a request/answer client waits for a
   timeout that reads like a hung machine. The answer's `acted: 1` only proves a `Move()` call, not a moved
   cursor.
2. **`debug-mem <addr>:<len>` takes the length in decimal** (`:20` = 20 bytes; `:14` is 14 bytes, not `$14`).
3. **The VDI block read at `_GSX_ENTRY` is one call behind for PTSIN.** `local_pb` (`$20CA`) is written before
   the PTSIN copy loop, so a break on `mem:20ca` with PC `$E16806` gives the app's CONTRL/INTIN pointers (right)
   but the *previous* call's local PTSIN. Read the app's own PTSIN through `debug-cpu` `d1` (its parameter
   block) to see the current call's points.
4. **A `debug-break pc:<addr>` on `_GSX_ENTRY` (`$E167F4`) did not fire on a keystroke in 12 s**; a break on
   `mem:20ca` (the write at the entry) did. Use the memory write for VDI-call probes.
5. **The desktop/app drive by seam pointer posts is fragile**: icon and button coordinates depend on the
   window layout and scroll state (the sitting's `(218,196)` for `WORDPLUS.PRG` was `(225,237)` in another
   window geometry), the desktop pointer resets to the centre, and one run opened `A:\FORMATS\FORMAT.DOC`
   instead of `A:\UNTITLED.DOC` because the `OPEN FILE` selection was not the one assumed. Check the title bar
   (or the editor dump's hash) before trusting a run; the harness door is #698.
6. **`debug-disasm` misprints `move.b #imm,abs.W`** (the destination echoes the immediate — #699). Quote
   instruction words from `debug-mem`.
7. **The probe host reset the machine once mid-session** (frames and machineTime restarted; the screen kept
   the stale RAM image). Re-boot and check `status.frames` before comparing two dumps.

## 5. the bar as it stands

- The seven quick checks on `e58547bc`: `check-view` 96, `check-picture` 23, `check-frame-rgba` 11,
  `check-frame-rect` 17, `check-boot-image` 27, `check-seam` 23, `check-host-loop` 27 — 0 FAIL. `validate.sh`
  was not run in this docs-only sitting (no code changed); `src/TheST.Machine` stays `1cfd9ee2…`.
- The seam scenario quoted: on a fresh document after one typed character the line's tail is `$00` (white) on
  a correct machine; on this tree the 8 px shift blit writes the dot pattern (`$0FBE90` = `$80` at the break).

## 6. reading list for A2

- `design/os-incompatibilities.md` §2 C3 (this ticket's row; not an OS difference yet).
- `/opt/data/cache/scratch-686/` — this session's probe scripts (`probe686.py`, `trace-app-vdi.py`,
  `clean-run.py`, `capture-calls2.py`) and dumps (`fr-typedA.bin`, `fr-B.bin`, `fr-R1.bin`, `bl-off-return.bin`,
  `bl-on` not stored; `typed-A.bin` from the first probe).
- `emutos-src-1.4/vdi/vdi_raster.c` 588–773 (`bit_blt`), 365–415 (`hwblit_raster`), 79–90 (`skew_flags`),
  `vdi/vdi_blit.S` (`fast_bit_blt`).

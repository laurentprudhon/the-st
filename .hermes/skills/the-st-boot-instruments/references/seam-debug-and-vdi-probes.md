# Probing a running guest through the seam — the debug doors and the VDI's own block

Depth for §9: the loop that drives the guest and catches a write, the VDI call's shape, and the
EmuTOS 1.4 UK addresses measured for it (re-read them from `roms/emutos-1.4/etos256uk.sym` for another
image — the table is a transcription, not an ABI).

## 1. The probe shell

Start `TheST.Host` on a port of your own (`--port 818<sibling>`), with `--store` a **copy** of the
owner's store (the owner's host owns 8080 and siblings probe other ports), `--monitor mono`, Release
build; the token is printed once on stdout. The seam is a WebSocket at `/seam?token=…`; a page message
is JSON `{"type": …}`, and a binary frame starts with `TSTF`.

- **hello**: `{"type":"hello","audioRate":48000,"width":1400,"height":1000,"extensions":""}`.
- **command**: `{"type":"command","name":"power","arg":"off"}` — `power`, `monitor`, `disk-insert`
  (`0:<store hash>`), `pause`, `resume`, `debug-break` (`mem:<hexaddr>`, `pc:<hexaddr>`, `chip:i:n`,
  `time:<ticks>`, `record:<wire>`), `debug-break-clear`, `debug-poke <hexaddr>:<hex>`, `debug-disasm
  <hexaddr>:<count>`, `debug-mem <hexaddr>:<decimal len>`.
- **projection**: `{"type":"projection","kind":"debug-mem","arg":"fbe90:20"}` — the key is `arg`
  (not `argument`); kinds include `status`, `screen-geometry`, `debug-state`, `debug-cpu`, `debug-mem`,
  `debug-disasm` is **not** a projection but a command, `debug-emutos` (argument = hex address),
  `debug-input`, `debug-disk`.
- **post**: `{"type":"post","events":[…]}` — kinds `key-down`/`key-up` (`character`, `block`, `held`,
  `at`), `pointer` (`dx`, `dy`, `button`: 2 = left, 1 = right — **integers**), `stick`, `blur`. The answer
  is `post-ack` with `accepted`/`acted`/`ignored`; `acted: 1` says `Move()` was called, not that a cursor
  moved. A non-integer `dx` makes the decoder throw and the server answers a bare `Error` with no `id`.

A minimal client: `probe686.py` (this session's, in `/opt/data/cache/scratch-686/`) or the sitting's
`seam-client.py` — connect, send hello, start a reader task, `req(obj)` awaits the answer whose `id`
matches. `power off` → `disk-insert 0:<hash>` → `power on` → poll the screen dump until its non-zero
byte count is the desktop's (a fixed 12 s sleep is short on a contended host), then drive.

Drive the desktop with **pairs**: a single press only selects a GEM icon (it redraws inverted), a
double-click (press/release twice inside the AES's double-click window) opens it. The pointer starts at
picture (320, 200); move by posting the delta in counts (`x` scale = 1.0 host px/count, mono `y` =
1.108). Keep coordinates relative to what the last dump shows — they are not stable across window
shapes, and check the title bar after a file is chosen.

## 2. Catching a write

1. Take a 32 000-byte dump: `debug-mem` 256-byte chunks from `_v_bas_ad` (`$0F8000` mono; 80 bytes/
   row, 400 rows, bit 1 = ink, `$00` = white).
2. Do the action in two steps (e.g. type a key, then Return) and diff the dumps; pick an address the
   action changes.
3. `debug-break mem:<addr>`; do the action; poll `debug-state` for `conditionPaused`.
4. At the pause: `debug-cpu` (`pc`, `next`, `d1`, `sp`), `debug-mem <addr>:4` (the cell's `setAt`), a
   `debug-disasm` window around the PC (and trust `debug-mem`'s words), `debug-emutos <pc hex>` to ask
   whether the PC is in EmuTOS (a `null` `emutos` plus a `vdi_*.o` `.sym` range still means the ROM).
5. Resume with `debug-break-clear` (it drops the condition and its pause).

`debug-break mem:` fires at the next batch boundary after the store, so the PC can be a few
instructions past it — the cell's `setAt` is the instant of the write; read the registers the code
wrote (a blitter start shows as its register-block writes then `tas $FFFF8A3C`).

## 3. The VDI call in flight

- `_local_pb` (`$20CA`) holds five longs: CONTRL, INTIN, PTSIN (a local copy at `_vdishare` `$77E4`),
  INTOUT, PTSOUT. `_GSX_ENTRY` (`$E167F4`) writes the pointers first and copies PTSIN after — a break on
  the write to `_local_pb` (PC `$E16806`) gives the current CONTRL/INTIN pointers and the **previous**
  call's local PTSIN. The caller's parameter block pointer is in `debug-cpu` `d1` (it is `movea.l d1,a2`
  at the entry): five longs of the same five array pointers — read PTSIN there for the current call.
- `CONTRL[0]` = opcode, `CONTRL[1]` = PTSIN entry count (pairs of words), `CONTRL[7..8]` = source MFDB
  pointer, `CONTRL[9..10]` = destination MFDB pointer; `INTIN[0]` = the opcode's first argument.
- An MFDB is `{fd_addr (long), fd_w, fd_h, fd_wdwidth, fd_stand, fd_nplanes}`. `fd_addr == 0` means the
  screen: the VDI fills `s_form = d_form = v_bas_ad` and takes `v_planes`, `v_lin_wr` from the sysvars.
- Ops worth naming: `vro_cpyfm` 109 (`$6D`) copies a rectangle from the source MFDB to the destination
  MFDB (`PTSIN` = 4 points: source rect, destination rect; the destination rect's size is ignored,
  only its origin), `vrt_cpyfm` 121, `vr_recfl` 114 fills a rectangle with the workstation's fill
  interior/colour, `vswr_mode` 32, `vsf_interior` 23. In mono the editor's character drawing reads
  `vswr_mode(3)` → `vsf_interior(1)` → `vr_recfl` (the 8 × 16 cell, white) → `vswr_mode(0)`, and a
  character insertion shifts the rest of the line 8 px right with `vro_cpyfm` (source (x+8,y) →
  destination (x+16,y), overlapping, skew 8, `FXSR|NFSR`).

## 4. EmuTOS 1.4 UK (`etos256uk.img`, mapped at `$E00000`; ROM offset = address − `$E00000`)

| what | address | source |
|---|---|---|
| `_v_bas_ad` (long) | `$00044E` | sysvar (the base is `$0F8000` in mono) |
| `_v_planes` (word) | `$0020C6` | sysvar, 1 in mono |
| `_v_lin_wr` (word) | `$0020C8` | sysvar, 80 in mono (bytes per line) |
| `_blitter_is_enabled` (int) | `$00359A` | `has.h`; the VDI checks it on every raster op |
| `_local_pb` | `$0020CA` | the five array pointers above |
| `_vdishare` (local PTSIN) | `$0077E4` | `lcl_ptsin` |
| `_vditrap` / `_GSX_ENTRY` | `$E167D8` / `$E167F4` | entry prologue `48E7 7FFE`, `movea.l d1,a2`, `lea $20CA,a1` |
| `_screen` (C dispatcher) | `$E1A658` | `vdi_main.c` jump tables |
| `vdi_raster.o` | `$E1B600` | `bit_blt` / `hwblit_raster` / `cpy_raster` |
| blitter start block | `$E1B7E4`–`$E1B80A` | `move.w d1,$FFFF8A38` (Y COUNT), `move.b d4,$FFFF8A3B` (LOP), `move.b #$02,$FFFF8A3A` (HOP), `move.b d0,$FFFF8A3D` (SKEW/FXSR/NFSR), `move.b #$80,$FFFF8A3C` (BUSY), `lea $FFFF8A3C,a0 / tas.b (a0) / nop / bmi.s` |
| `vdi_info` (`struct blit_frame`) | `$008474` | static in `vdi_raster.c`, 76 bytes; filled by `setup_info()` |

`blit_frame` offsets (words unless noted): `b_wd` 0, `b_ht` 2, `plane_ct` 4, `fg_col` 6, `bg_col` 8,
`op_tab[4]` 10, `s_xmin` 14, `s_ymin` 16, `s_form` 18 (long), `s_nxwd` 22, `s_nxln` 24, `s_nxpl` 26,
`d_xmin` 28, `d_ymin` 30, `d_form` 32 (long), `d_nxwd` 36, `d_nxln` 38, `d_nxpl` 40, `p_addr` 42 (long),
`p_nxln` 46, `p_nxpl` 48, `p_mask` 50, `p_indx` 52, `s_addr` 54 (long), `s_xmax` 58, `s_ymax` 60,
`d_addr` 62 (long), `d_xmax` 66, `d_ymax` 68, `inner_ct` 70, `dst_wr` 72, `src_wr` 74.

`bit_blt()`'s skew choice (`vdi_raster.c` 600–732): `skew_idx` bit 0 = `skew < 0` (source x mod 16 greater
than destination's), bit 1 = spans equal, bit 2 = left-to-right (set when the copy does not reverse);
`skew_flags[8]` = `{NFSR, FXSR, NFSR+FXSR, 0, NFSR, FXSR, 0, NFSR+FXSR}`; skew byte = `(skew & 0x0F) |
skew_flags[skew_idx]`; a reversed blit sets `src_x_inc = dst_x_inc = -nxwd`, starts `s_addr/d_addr` at the
lower-right corner (`s_ymax`, `d_ymax`, `xmax_off`) and swaps end masks 1/3. `fast_bit_blt()`
(`vdi_blit.S`) is the CPU twin of the same frame; the VDI picks it when `_blitter_is_enabled == 0`.

## 5. The blitter register file read at a pause

`debug-mem f8a20:30` returns the live registers (the model's read mux): `8A20` source x increment (15-bit
signed, bit 0 not wired), `8A22` source y increment, `8A24/26` source address (high/low), `8A28/2A/2C`
end masks 1/2/3, `8A2E` dest x increment, `8A30` dest y increment, `8A32/34` dest address, `8A36` X COUNT
(remaining), `8A38` Y COUNT (remaining), `8A3A` HOP (bits 1–0), `8A3B` LOP (bits 3–0), `8A3C` control
(BUSY 7, HOG 6, SMUDGE 5, line number 0–3) — the low byte read there is SKEW/FXSR/NFSR (`8A3D`). Values
read after a completed transfer are the counters' end state: prefer `vdi_info`'s `s_addr/d_addr` for what
the VDI asked for.

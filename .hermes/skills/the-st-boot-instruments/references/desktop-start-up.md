# The desk's start-up, as a ladder of `.sym` names

Every name below is resolved from the booted image's own `.sym`
(`grep -n ' T _name' roms/emutos-1.4/<image>.sym`); the addresses move with the image and are never
quoted here — the harness reads the same file, so a `--watch` argument is just the name.

```bash
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H boot --frames 1400 --vdi-log /tmp/vdi.log --peek 0000d598:0180 \
   --watch _appl_init,_graf_handle,_wind_get,_wind_update,_desk_rs_init,_app_start,_shel_get,\
_app_blddesk,_win_start,_desk_verify,_objc_draw,_mn_bar,_evnt_multi --out /tmp/ladder
```

## 1. The stations, in the order a boot visits them

| frame band | `.sym` name | what it means |
|---|---|---|
| the mark the bar quotes | `_deskstart` | the AES handed the screen to the desktop app; `frames_to_desktop` |
| +1 | `_appl_init`, `_graf_handle`, `_wind_get` | the desk's own bindings; `graf_handle` is what sets `_gl_wchar`/`_gl_hchar` |
| +1 | `_desk_busy_on` → `_graf_mouse` | the busy pointer, inside a `wind_update` pair |
| next | `_desk_rs_init` | copies the ROM resource's OBJECTs and TEDINFOs to RAM |
| next | `_app_start` | reads the desktop's icons and `EMUDESK.INF` |
| next | `_shel_get`, then a floppy probe | the AES's shell buffer; if it has no signature the desk loads `EMUDESK.INF` from A: |
| next | `_win_start`, `_desk_verify`, `_app_blddesk` | the window list and the desktop's icon tree |
| +2 | `_objc_draw` | the icons |
| +2 | `_gsx_blt` → `vrt_cpyfm`, `_gsx_tblt` → `v_gtext` | each icon's bitmap and label |
| later | `_menu_bar` → `_mn_bar` → four `_gsx_tblt` | the bar's rule and the four titles |
| `paint_frame` | `_evnt_multi` | the paint is finished, the app waits on the keyboard |

The gap between `_deskstart` and `_evnt_multi` is the start-up cost, and most of it is TOS's own floppy
timeouts on an empty drive (`_dos_load_file` → `floppy.o` → `_timeout_gpip`); `_floprd` is never called
because the read comes through GEMDOS. That is why a window anchored on the hand-over ends before the
paint.

## 2. The doors, and who is behind them

- **`_GSX_ENTRY`** — the VDI's trap front end (`vdi/vdi_asm.S`). It copies the caller's five array
  pointers into `_local_pb` (`_CONTRL`, `_INTIN`, `_PTSIN`, `_INTOUT`, `_PTSOUT` are its fields), so any
dump taken inside a VDI routine is the caller's block. `jsr _screen` next.
- **`_screen`** — the VDI dispatcher (`vdi_main.c`). Reads `CONTRL[6]` (handle), refuses a call whose
  handle opens no workstation, then indexes the jump table on `CONTRL[0]`. It *zeroes and rewrites*
  `CONTRL[2]`/`CONTRL[4]` (the intout/ptsout counts) on every call, so those two words in a log are the
  previous call's outputs.
- **`_vdi_v_*`** — one routine a VDI opcode: `_vdi_v_gtext` (8), `_vdi_v_string` (31, the justified
  string), `_vdi_vsf_interior` (23), `_vdi_vsf_style` (24), `_vdi_vsf_color` (25), `_vdi_vswr_mode` (32),
  `_vdi_vsin_mode` (33), `_vdi_vr_recfl` (114), `_vdi_vst_height` (12), `_vdi_vq_extnd` (102),
  `_vdi_v_opnvwk` (100), `_vdi_vro_cpyfm` (109), `_vdi_vrt_cpyfm` (121, the one the desk's icons use).
- **`_gsx_tblt` / `_gsx_blt`** — the AES's text blit and bitmap blit: they set `contrl[0]` to 8 or 121
  and trap. `_gr_gtext`/`_gr_gicon` are the next level up (a rectangle plus the blit), `_ob_draw` draws an
  object subtree through `just_draw` on the `everyobj` walk.
- **`_mn_bar`** — the menu bar: `gsx_sclip(&gl_rzero)` (a zero rect means *no* clip), `ob_draw(tree, THEBAR,
  MAX_DEPTH)`, then the separator rule via `gsx_cline`. `_gl_mntree` is null while no app owns the bar.
- **`_sh_main`, `_sh_draw`** — the AES's own shell loop: `wm_init`/`ratinit`, `sh_draw(D.s_cmd, TRUE)`
  clears the screen by drawing `rs_trees[DESKTOP]` with the root's spec set to `CLEAR_SCREEN` (that is the
  pattern you see before any app has drawn), then `sh_ldapp` runs the desktop.

## 3. Opcode numbers worth knowing by sight

`1` open workstation · `8` `v_gtext` · `12` `vst_height` · `23/24/25` fill interior/style/colour ·
`31` `v_string` (justified) · `32` `vswr_mode` · `33` `vsin_mode` · `38` `vqt_attributes` · `100/102`
open/extended inquire · `109` `vro_cpyfm` · `114` `vr_recfl` · `121` `vrt_cpyfm` · `122/123` show/hide
cursor · `124` `vq_mouse` · `128` `vq_key_s` · `129` `vs_clip`.

## 4. Reading the desk's own data

- The shell's desktop tree is a pointer in RAM (`rs_trees[DESKTOP]`), not ROM: an OBJECT is 24 bytes
  (`ob_next`, `ob_head`, `ob_tail`, `ob_type`, `ob_flags`, `ob_state`, `ob_spec` long, `ob_x`, `ob_y`,
  `ob_w`, `ob_h`). Its text objects' `ob_spec` is a TEDINFO whose `te_ptext` is a *resource-relative*
  offset fixed up at load — a pointer into the ROM's own resource strings is normal, and an empty string
  is a legitimate `lcmd`.
- The AES's globals that answer a drawing question: `_gl_handle` (0 = the dispatcher drops every call),
  `_gl_ws` (the workstation words), `_gl_hchar`/`_gl_wchar` (`graf_handle` sets them), `_gl_hbox`,
  `_gl_clip`/`_gl_rzero`, `_gl_mntree`, `_gl_apid`.
- `grep -n ' T _vdi_' roms/emutos-1.4/<image>.sym` lists the VDI's entry points; the vendored EmuTOS
  source (`roms/emutos-1.4/emutos-src-1.4.tar.gz`, extract and read `vdi/` and `aes/`) is the authority
  for what a routine does with its block.

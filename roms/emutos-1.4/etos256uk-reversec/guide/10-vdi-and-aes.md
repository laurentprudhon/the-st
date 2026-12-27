# 10 — VDI and AES, and the desktop

The graphics layer sits on top of GEMDOS: the VDI (the Virtual Device Interface) draws lines,
text and bitmaps, and the AES (the Application Environment Services) gives programs windows,
menus, dialog boxes and an event loop. Both are entered through `trap #2`, and EmuTOS ships its
own desktop (`_deskmain`) and command shell (`_cmdmain`) on top of them.

## The VDI

The VDI's entry is `_GSX_ENTRY`. A program calls it with `d0` = 115, `d1` pointing at a control
block (`_contrl`), and further registers pointing at the input and output arrays (`_intin`,
`_ptsin`, `_intout`, `_ptsout`). The control block's first word is the function number; the VDI
dispatches on it to the `_vdi_v_…` functions **(static)**:

- **Workstation set-up**: `_vdi_v_opnvwk` opens a virtual workstation — it fills in the work
  station's device table (`_DEV_TAB`) and state, sets the default attributes, and returns the
  handle; `_vdi_v_clsvwk` closes it; `_vdi_v_clrwk` clears the screen.
- **Attributes**: `_vdi_vsl_color`, `_vdi_vsl_width`, `_vdi_vsl_type`, `_vdi_vsl_ends`,
  `_vdi_vsf_color`, `_vdi_vsf_interior`, `_vdi_vsf_style`, `_vdi_vst_height`, `_vdi_vst_color` and
  the query calls that read them back (`_vdi_vql_attributes`, `_vdi_vqf_attributes`,
  `_vdi_vqt_attributes`).
- **Drawing**: `_vdi_v_pline`, `_vdi_v_pmarker`, `_vdi_v_gtext`, `_vdi_v_fillarea`,
  `_vdi_v_contourfill`, `_vdi_v_rect`, `_vdi_v_rbox` — the rasterisers `_linea_line`,
  `_linea_rect`, `_linea_fill`, `_linea_polygon` and `_linea_blit` do the pixels. The `linea`
  prefix marks the routines that run as **line A** traps (`_int_linea` at vector 10): the VDI
  installs them in the line A vector during `_linea_init`, so drawing code can use the fastest
  path the machine has, including the blitter (`_direct_screen_blit`, `_fast_bit_blt`).
- **Bitmaps and transformations**: `_vdi_vro_cpyfm`, `_vdi_vrt_cpyfm`, `_vdi_vr_trnfm` and
  `_vdi_vr_recfl` copy, transform and fill rectangles, with `_linea_raster` and the blitter
  underneath.
- **Fonts**: `_font_init` loads the ROM's three system fonts — the 6×6, 8×8 and 8×16 `FontHead`
  records `_fnt_st_6x6`, `_fnt_st_8x8`, `_fnt_st_8x16` and their offset tables `_off_6x6_table`
  and `_off_8x8_table` (chapter 11) — and the text calls (`_vdi_vst_font`, `_vdi_vqt_name`,
  `_vdi_vqt_extent`) pick from them.
- **Mouse and input**: `_vdi_vq_mouse`, `_vdi_v_hide_c`/`_vdi_v_show_c` and `_vdimouse_init`
  connect drawing to the pointer; `_vdi_v_choice` and `_vdi_v_string` are the text-input dialogs.
- **Timers and exit**: `_vdi_vex_timv`, `_timer_init` and `_esc_init` set the escape handlers.

The coordinates the VDI works in are the screen's pixels; the screen is the Shifter's framebuffer
of chapter 3, and the palette is the sixteen words at `HW_SHIFTER_PALETTE_0`.


![The trap #2 parameter blocks](schemas/11-aespb-vdipb.svg)

*Figure 10.1 — trap #2 puts the entry opcode in d0.w and a block pointer in d1.l: VDIPB has five array pointers, AESPB six.*

## The AES and the desktop

The AES sits above the VDI and manages the application's objects **(static)**:

- `_aes_wheel` and `_gem_main` are the AES entry; `_gsx_init` and `_ap_init` initialise the
  graphics system and the application list at boot.
- `_evnt_multi`, `_evnt_button`, `_evnt_timer`, `_evnt_mouse` and `_evnt_dclick` deliver the event
  the application waits for; the event queue is `_fq` and `_dq` (`_evinsert`, `_evremove`).
- `_wind_get_grect`, `_wind_set`, `_wind_create_grect`, `_wind_open_grect`, `_wind_close` and
  `_wind_delete` manage windows; `_menu_bar`, `_form_do`, `_form_alert` and `_rsrc_load` manage
  menus and dialogs and load resource files (`_rs_fixit`, `_xlate_obj_array`).
- `_ob_draw`, `_ob_find`, `_ob_center` are the object-tree primitives the dialogs are built from.

EmuTOS's own desktop is the application that runs at boot when no program replaces it. `_deskmain`
is its main loop; it opens the desktop window, enumerates the drives and icons (`_desk_busy_on`,
`_win_start`, `_app_blddesk`), and reacts to the messages `_hndl_msg` dispatches. The command
shell is `_cmdmain`, with the parser `_parse_line` and the built-ins `_exec_program`,
`_lookup_builtin`. Between them they are the two applications every Atari ST user sees first.


![Two worlds behind trap #2](schemas/18-vdi-aes-call.svg)

*Figure 10.2 — the VDI path (_vditrap -> _GSX_ENTRY) and the AES path (_aestrap -> super), selected by the opcode in d0.w.*

## The call shape in reverse

In the reversible C, an AES or VDI call is not a single sugar like the BIOS trap calls: the
arguments live in the `_contrl`/`_intin`/`_ptsin` blocks, which are different for each call, so the
statements stay raw **(static)**. What a call looks like is a sequence of stores into the
workstation's control block (`*(u16*)… = function`), the `d1` pointer load, and `trap(2)`. The
`_GSX_ENTRY` function at `0x00E167F4` reads `d0` and the control word and jumps to the VDI
function. The trap entry `_vditrap` compares `d0.w` with `TRAP2_VDI_OPCODE` (0x73, 115) before
calling it; `_aestrap` compares `d0.w` with `TRAP2_AES_OPCODE` (200) and `TRAP2_AES_TRAP_OPCODE`
(201), and `_super` — the C entry that receives the AES control block — switches on the same
two opcodes. The names are enums in the declarations, so the comparisons read as protocol
constants rather than bare numbers **(static)**.

# #690 — after-record, fifth sitting: the continuation slots and the inline-header locations

**2026-12-29, host wslc.** Ticket **#690** stays open for the remainder. The sitting is on `main`
at the merge of PR #725 (`1941ec73`); the branch commits are `b6424e1a` (code and pins) and
`957b3ac8` (docs). Tooling-only: `git diff --stat 13fed004..1941ec73 -- src/TheST.Machine` is
empty and `scripts/validate.sh` was not run end to end.

## what landed

- **8 continuation slots take the owner's C source parameter name** (`CONTINUATION_PARAMETERS` in
  `scripts/derive-emutos-source.py`). A `<owner>_cont` is entered by a branch from its owner at a
  fixed stack delta D, so a slot the continuation sees at offset N is the owner's entry offset
  N + D — accepted only where the emitter's own linear stack delta equals the branch path's delta
  at every access statement of the slot, and the body uses it as that parameter:

  | continuation (head) | owner (head) | owner param (offset:width) | branch delta D | slot N | body evidence |
  |---|---|---|---:|---:|---|
  | `_ata_request_sense_cont` `0x00E06D58` | `_ata_request_sense` `0x00E06CA6` | `buflen` 6:2 | −4 | 10 | clamped to `0x12` (`min(buflen, REQSENSE_LENGTH)`), pushed as the `memcpy` length |
  | `_ata_request_sense_cont` `0x00E06D58` | same | `buffer` 8:4 | −4 | 12 | pushed as the `memcpy` source (`memcpy(buffer, &reqsense, …)`) |
  | `_flopfmt_cont` `0x00E065CA` | `_flopfmt` `0x00E063FE` | `track` 16:2 | −60 | 76 | pushed to `jsr _set_track` (`static WORD set_track(WORD track)`) |
  | `_flopfmt_cont` `0x00E065CA` | same | `side` 18:2 | −60 | 78 | pushed beside `dev` to `jsr _convert_drive_and_side` |
  | `_ide_rw_cont` `0x00E07B8E` | `_ide_rw` `0x00E07938` | `count` 10:2 | −72 | 82 | `count -= d3`, `test(count)` loop — the slot is an `inout` head parameter (named at its own width) |
  | `_fs_input_cont` `0x00E215DE` | `_fs_input` `0x00E20ECA` | `pisel` 8:4 | −252 | 260 | pushed to the `strcpy` on the caller's `pisel` |
  | `_fs_input_cont` `0x00E215DE` | same | `pbutton` 12:4 | −252 | 264 | `a0 = pbutton; *pbutton = d0` (`inf_what` result) |
  | `_ob_sst_cont` `0x00E25732` | `_ob_sst` `0x00E25674` | `pth` 30:4 | −8 | 38 | `a0 = pth; *(u16*)a0 = d0` |

- **3 `T` rows read their signature from the object's own `.c` definition** (`LOCATION_FIXES`),
  where the compiler's line info points at an inlined header line: `_set_all_files` `0x00E13F62`
  → `util/miscutil.c:52` `void set_all_files(char *target)` (`.src` said `include/string.h:40`,
  the inlined `strcpy` body), `_set_ctrl` `0x00E242F0` → `aes/geminput.c:189` `void set_ctrl(GRECT
  *pt)` and `_get_ctrl` `0x00E24308` → `aes/geminput.c:200` `void get_ctrl(GRECT *pt)` (`.src` said
  `include/rectfunc.h:25`, the inlined `rc_copy` body). The `.sym` name and every rename stay the
  symbol table's own — no `FunctionRenames` row was added.
- **`check-machine-vocabulary` gains the fifth-sitting row** (26 ok): the slot names, the
  `TryParameter` lookups at the continuation addresses, the three source definitions read back,
  the 1 782 / 127 counts and `Parameters.Length == 1989`.

## witnesses

| witness | before (`13fed004`) | after (`1941ec73`) |
|---|---|---|
| body slot locals | 1 909 = 1 772 named + 137 `arg_XX` | **1 909 = 1 782 named + 127 `arg_XX`**: 62 `.S`/assembly, 46 continuation, 19 beyond/other, 0 `sub_` |
| head parameters | 156 `out`/`inout` in 94 heads, 115 named at their own width | 156 in 94 heads, **116 named**, 40 positional; 23 heads / 25 `in` / 27 byte views (unchanged) |
| generator | 1 129 functions, 1 978 parameter rows | **1 132 functions, 1 981 C rows + 8 continuation rows = 1 989 `Parameters` rows** |
| artifact `project.json` | 3 978 487 B `843cbd7e…` | **3 978 449 B `f4884b6e74a238968a63863e68a50247316b103cddcb6c85600d551e7f6b0f89`** |
| `project.json.gz` | 842 707 B `0c4b2980…` | **842 710 B `41a8a0b6a7c2b1cf8330c2cd425eeceb6a2e2380d7cac680158a5827984ba243`** |
| census | 53 218 / 52 868 / 1 276 (tier 1 24 515 / 2 28 218 / 3 485) | unmoved |
| placed data | 483 pieces = 55 named + 428 `d_` views | unmoved |
| `check-machine-vocabulary` | 25 ok | **26 ok** |

The sharpest proof is the pairing of two facts per slot: the branch delta D was computed from the
project's own listing with a CFG dataflow (path delta, not the emitter's linear walk) and the
emitter's linear delta was confirmed equal at every access statement of the slot, so N + D is the
owner's entry offset both ways; and the source body was read to confirm the slot is used as that
parameter (`buflen` clamped to 18 and passed as the `memcpy` length, `buffer` as its source,
`track` to `set_track`, `side` beside `dev` to `convert_drive_and_side`, `count` decremented and
looped, `pisel` to `strcpy`, `*pbutton = d0`, `*pth = d0`). A wrong-offset row would compile
`equal: true` (the view bytes decide `compile --verify`), so `compile --verify` is not the witness
for a name — the delta arithmetic and the source body are.

## left positional, with the reason

- **`_convert_drive_and_side_cont` `out u16 arg_04 @ sp + 4`** — the offset equals the owner's
  `dev`, but the block stores `d0` there and branches to `0xE05820` (`bios/floppy.c:1405`
  `static UBYTE set_psg_porta(UBYTE n)`, which reads the byte at `sp + 5` after its own two
  pushes): the slot is the **outgoing argument** of a tail jump, not a parameter.
- **46 continuation slots** — the owners' own frame locals (negative owner offsets):
  `_gettime_cont`'s 12 byte slots (`sp + 47 … 58`, owner offsets −13 … −2), `_fs_input_cont`'s 10
  (`sp + 60 … 116`), `_output_text_cont`'s 3 (`46/50/52`, owner −10/−6/−4), `_ide_rw_cont`'s
  `50/56/62/66/72/134`, `_do_format_cont_2`, `_errmsg_cont_3`, `_numconv_cont`, `_flopfmt_cont`'s
  `51/52/60` (`arg_33`, `arg_34`, `arg_3c`), `_doprintf_cont`, `_inf_conf_cont_2`,
  `_app_save_cont_2`, `_app_start_cont`, `_wm_set_cont_2`, `_gr_mouse_cont_2`,
  `_handle_atapi_device_cont_2`, `_hwblit_raster_cont`. They are the owner's locals, not source
  parameters; naming them would be a source-local reading, not the `Parameters` table's.
- **19 beyond/other** — 11 in C functions (`_cprintf`, `_kprintf`, `_kcprintf`, `_dopanic`,
  `_sprintf`: the `&va_list` area at `a6 + 12`/`a6 + 16`; `_wind_set`'s four varargs at
  `sp + 8…14`; `_fun_alert_merge`'s vararg at `sp + 8`; `_fm_keybd`'s `arg_16` at `sp + 22`,
  blocked by #724) and 8 in runtime entries with no `.src` location (`_run_calibration`,
  `_coma_start`, `_find_pos` `sp + 4`, `_psetup` 2, `_normal_blit` 3).
- **62 `.S`/assembly slots** — 45 with a `.S` location and 17 libgcc/libc entries without one
  (`_memcpy` 3, `_bzero_nobuiltin` 2, `_setjmp` 1, `_scasb` 2, `_strlencpy` 2, `___mulsi3` 4,
  `___udivsi3` 3): no C prototype; left, as the brief says.

## findings beside the ticket

- **filed as #724** — the emitter's stack-delta simulation is linear across a run, so it is wrong
  after an `rts` inside a run: a CFG dataflow of the same listing differs at 6 882 of 52 868
  statements (1 777 unreachable, 145 unknown), and 29 positional slots in 14 functions get an
  offset that is not their entry offset. Concrete case: `_fm_keybd` `0x00E2070E` (`aes/gemfmlib.c:164`)
  `arg_16 @ sp + 22` is `movea.l 30(sp),a0; move.w d0,(a0)` at `0x00E20792` on a block reached from
  three branches after the `rts` at `0xE2077C` (true delta −16, true entry offset 14 = `pnew_obj`).
  Not worked around: a `Parameters` row at 22 would put a false entry offset in the table.
- **fixed in the same docs commit** — `README.md` and guide chapter 7 said "114 of the 156 head
  parameters named at their own width"; the base project already carried 115, and with
  `_ide_rw_cont`'s `count` it is 116 (guide 7 now reads 116 named / 40 positional).

## traps that turned out real

1. **A continuation's slot names are looked up by the run head's address.** The emitter calls
   `TryParameter(head, …)` with `head` = the continuation's address, so the owner's `Parameters`
   rows never reach `<owner>_cont`; the row has to be at the continuation address with the
   continuation's own offset (the owner's offset + D).
2. **An offset that equals an owner parameter can still be an outgoing argument.** Read the branch
   or jump target, not only the offset map (`_convert_drive_and_side_cont` → `set_psg_porta`).
3. **The compiler's `.src` line info can name the inlined header, not the function's `.c` file.**
   `_set_all_files` was located at `include/string.h:40`, `_set_ctrl`/`_get_ctrl` at
   `include/rectfunc.h:25`; the definition is in `util/miscutil.c:52` and `aes/geminput.c:189/200`.
   A signature that fails to parse may be the wrong file, not a reader defect.
4. **Never add a continuation row without checking path delta = linear delta at every access.** The
   emitter's linear delta is wrong after an `rts` in the same run (#724), so an offset can be
   self-consistent in the emitter and still not the entry offset.
5. **Naming one head parameter moves two counts**: the body-slot count only for read-only slots,
   and the "named at their own width" head count for an `out`/`inout` one (`_ide_rw_cont`'s
   `count` moved 115 → 116 and left `outInout` at 156).

## bar as it stands (on `1941ec73`)

`dotnet build TheST.sln -c Debug` and `-c Release`: Build succeeded; harness Debug and Release
`--no-incremental`: 0 errors. `check-reversec` 185 ok, `check-emutos-reversible` 18 ok (pins moved:
artifact 3 978 449 B / gzip 842 710 B), `check-emutos-step` 18 ok, `check-machine-vocabulary`
**26 ok**, `check-lowering-table` 17 ok, `check-citations` 22 ok, `check-st-calls` 48 ok,
`scripts/check-emutos-continuations.py` continuations PASS (142 continuations, 2 `run_`),
`scripts/census-emutos-unknown.py` residue census PASS (483 pieces), `scripts/check-layers.sh`
PASS, four Rick Dangerous `./verify` `equal: true`, `scripts/build-emutos-reversec.sh` twice
REBUILD-IDENTICAL, `compile --verify` `equal: true`.

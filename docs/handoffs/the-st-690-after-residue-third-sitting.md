# #690 — after: the residue after #690 — 61 more heads named (26 .S local labels, 35 static C functions)

**Verdict: partially met.** The third sitting named **61** of the 120 `sub_` heads the second sitting
left: **26 assembly `.S` local labels** matched by source order between the surrounding globals and
the instruction shape, and **35 static C functions** read body by body (the four twin pairs resolved
to distinct functions). `sub_` heads **120 → 59** (+ the 2 shared `run_` tails); body slot locals
**1 909 = 1 676 named + 233 `arg_XX`** (was 1 624 + 285); `out`/`inout` head parameters **156 in 94
heads**. Still open: the remaining 59 heads (56 C heads with no or two candidates, and 3 that are
not functions at all, filed as **#714**), the 233 `arg_XX` slots, the 432 `d_` views and the 551 raw
`(sp + 0x…)` accesses. Tooling-only: `src/TheST.Machine` untouched, no `scripts/validate.sh` end to
end.

Base `78b401ed` (origin/main when the sitting opened); branch `690-emutos-names-residue`; code
**`5b1d6d44`**, harness **`ca3126bb`**, docs **`fa392c60`**; merged as **`5d4d1eb1`** (#715). The
follow-up below names the landing. The brief for the remainder is
`docs/handoffs/the-st-690-emutos-names-residue.md`, rewritten in the same commit.

## Commits

1. **`5b1d6d44`** — `reversec(#690): the residue after #690 — 61 more EmuTOS names`:
   `STATIC_C_FUNCTIONS` 149 → 184 rows, new `ASM_LABELS` 26 rows appended to `FunctionRenames`
   (150 → 211), generator 1 039 → **1 074 functions / 1 877 parameter rows**, regenerated
   `EmutosSourceNames.cs` and artifact.
2. **`ca3126bb`** — `harness(#690)`: `CheckEmutosReversible` artifact pins; `CheckMachineVocabulary`
   sub/slot/row pins on the #618/#623/#690 rows, `_ata_request_sense`'s `uses()` row, and the
   third-sitting row (23 ok).
3. docs — README, design §5.5, guide ch 7/12, schemas 19–22, csproj comment, skill reference
   (`references/emutos-source-names.md`), this record and the brief.

## The 61 names

**26 `.S` local labels** (source order between the globals + instruction shape at the head):
`0xE00074 vbr_ok`, `0xE00088 not_falcon`, `0xE000B2 cache_done`, `0xE000D4 not_68030`,
`0xE000F2 resetvec` (also `mmu_done` at that address) — `bios/startup.S`; `0xE002F8
call_bzero_a0_a1`, `0xE0033C bus_detected`, `0xE00346 sync_data_cache` — `bios/memory.S`;
`0xE00364 _detect_cpu`, `0xE003E2 _detect_fpu` — `bios/processor.S`; `0xE00646
buggy_jit_save_registers_before_bus_error`, `0xE006E4 any_vec`, `0xE009E6 emulate_movep`,
`0xE00A6A movep_write_byte`, `0xE00B20 movep_read_byte`, `0xE00B8A movep_check_prot` —
`bios/vectors.S`; `0xE0A53E fail_natfeat` — `bios/natfeat.S`; `0xE12E32 fix_trap` — `bdos/rwa.S`;
`0xE16850 scrn_clip` — `vdi/vdi_asm.S`; `0xE1DAE8 p1_update`, `0xE1DE62 bit_blt`, `0xE1E0F8
get_fringe`, `0xE1E13C s_xy2addr`, `0xE1E152 d_xy2addr` — `vdi/vdi_blit.S`; `0xE1E340 norm_blt` —
`vdi/vdi_tblit.S`; `0xE1EC32 call_err` — `aes/gemdosif.S`.

**35 static C functions** (each read against the source body; the evidence is the comment on its
row): `aes/gemwmlib.c` `w_setup` 0xE285F4, `w_getxptr` 0xE28664, `w_setsize` 0xE286D6,
`w_setcolor` 0xE286FC, `get_pwin` 0xE2874A, `w_obadd` 0xE28828, `w_adjust` 0xE2887C;
`bios/ide.c` `ide_device_type` 0xE06A4E, `wait_for_not_BSY` 0xE06AAC, `ide_put_data` 0xE06B82,
`get_disk_size` 0xE06C7E, `wait_for_not_BSY_not_DRQ` 0xE06D82, `set_cylinder` 0xE06DB8,
`ide_select_device` 0xE06F1C, `ide_read` 0xE06FCA; `bios/initinfo.c` `set_margin` 0xE08CC2,
`pair_start` 0xE08D2A, `pair_end` 0xE08D78, `set_line` 0xE08D8E; `aes/gemrslib.c` `get_ciconblkptr`
0xE26A26, `rs_sglobe` 0xE26AB8; `bdos/bdosmain.c` `xgetver` 0xE0E100, `freetree` 0xE0E10C;
`desk/gembind.c` `gem_if0` 0xE2CFD0, `gem_if` 0xE2D010; `bios/dmasound.c` `write_microwire`
0xE04F3C; `desk/deskapp.c` `app_revit` 0xE2E45A; `desk/deskins.c` `install_window_icon` 0xE345BA;
`aes/gemshlib.c` `set_default_desktop` 0xE2743C; `vdi/vdi_gdp.c` `Isin` 0xE183A4; `vdi/vdi_text.c`
`act_siz` 0xE1BDD6; `vdi/vdi_textblit.c` `scaleup` 0xE1CF04; `aes/gemgsxif.c` `gsx_setmb` 0xE22FCE
(the arguments folded: `far_bcha`/`far_mcha` into the pointer slot, `gsx_0code(125 BUT_VECX)` and
`(126 MOT_VECX)`); `bdos/fsdir.c` `namlen` 0xE0F458 (`FNAMELEN` 11, `i == 9` adds the dot), 
`contains_wildcard_characters` 0xE0F484.

## The four twins, resolved on the body

| pair (one candidate matched both at signature depth) | resolved as |
|---|---|
| `0xE06A4E` / `0xE06C7E` (both `ide_device_type` under the signature) | `ide_device_type` (ifnum/dev bit index, `has_ide` bit, `type` test) / `get_disk_size` (`units[dev+18]` stride 18 base 0x2F58, `valid` + `size`) |
| `0xE26A26` / `0xE26AB8` (both `rs_sglobe`) | `get_ciconblkptr` (NEW_FORMAT_RSC bit of `rsh_vrsn`, `extarray = hdr + rsh_rssize`, `extarray[1]`) / `rs_sglobe` (`rs_global = p`, `rs_hdr = p->ap_rscmem`) |
| `0xE28664` / `0xE2887C` (a gemwmlib function) | `w_getxptr` (5-case switch, stride 132 on `w_handle`) / `w_adjust` (`W_ACTIVE[obj]` fields +16..22, tail call `w_obadd`) |
| `0xE2CFD0` / `0xE2D010` (both `gem_if0`) | `gem_if0` (`control[0..3]` = bitfields of the ctrlcode) / `gem_if` (calls `gem_if0`, `trap #2` opcode 200 with `gb`, returns `RET_CODE`) |

`0xE040D0`'s `byteswap` lead stays rejected (a range check, not the swap loop).

## The three heads that are not functions — filed as #714

`0xE08C98` (`initinfo.o` marker → the two-byte string `" "`), `0xE0A580` (`natfeats.o` marker → the
`"NF_NAME\0…"` table) and `0xE3AC28` (`icons.o` marker → a word ahead of `_icon_rs_iconblk`) are
`T`-typed object-name markers seeded on rodata by `Decompiler.DecompileRom`'s seed loop. They stay
`sub_`, recorded, and the seed filter is #714 (with the trap: most markers seed real code — a name
filter would drop ~112 real entries).

## Witnesses, before → after

| witness | before (`78b401ed`) | after (`ca3126bb`) |
|---|---|---|
| `sub_` heads in `project.json` | 120 (`+ run_` 2) | **59** (`+ run_` 2) |
| body slot locals | 1 909 = 1 624 named + 285 `arg_XX` | **1 909 = 1 676 named + 233 `arg_XX`** |
| head `out`/`inout` parameters | 155 in 94 heads | **156 in 94 heads** (19 heads 21 `in` params, 23 byte views) |
| generator output | 1 039 functions, 1 815 rows | **1 074 functions, 1 877 rows** |
| `STATIC_C_FUNCTIONS` / `ASM_LABELS` / `FunctionRenames` | 149 / – / 150 | **184 / 26 / 211** |
| artifact `project.json` | 4 039 864 B, sha256 `2aa832f5…` | **4 039 336 B**, sha256 `4cd98835733a4cbd84ac9c3b5f9793dd9516787dc82868f4c7da8ea2b330a899` |
| artifact `project.json.gz` | 846 739 B, sha256 `8e988d60…` | **847 079 B**, sha256 `7865a3eb04c8e1f270c88ad4fee63f8fd4fabdeb0c7677c401b3aabc3bba52fa` |
| census | 54 519 instructions, 54 169 statements, 1 282 functions, tiers 25 794 / 28 240 / 485 | **unmoved** |
| `compile --verify project.json` | `equal: true` | `equal: true` |
| `scripts/build-emutos-reversec.sh` twice | byte-identical | **byte-identical** (sha256 -c OK over two runs) |
| `check-reversec` | 185 ok | 185 ok |
| `check-emutos-reversible` | 18 ok | **18 ok** (pins moved with the artifact) |
| `check-emutos-step` | 18 ok | 18 ok (71.0 s of 120 s on a loaded host) |
| `check-machine-vocabulary` | 22 ok | **23 ok** (the third-sitting row) |
| `check-lowering-table` / `check-citations` / `check-st-calls` | 17 / 22 / 48 ok | 17 / 22 / 48 ok |
| `check-emutos-continuations.py` / `census-emutos-unknown.py` | PASS / PASS | PASS / PASS |
| `scripts/check-layers.sh` | PASS | PASS |
| four Rick Dangerous `./verify` (`ANALYSIS_CLI` = the worktree CLI) | `equal:true` | `equal:true` |
| `scripts/validate.sh` | — | **not run** — tooling-only ticket, `src/TheST.Machine` diff empty |
| generator run twice | — | identical |

## Traps the sitting confirmed

1. The brief said the 5 startup heads had "no local label": false — all 5 sit on `.S` labels
   (`vbr_ok`, `not_falcon`, `cache_done`, `not_68030`, `resetvec`), reached because a `movec` word
   the 68000 decoder refuses cuts the run and a `move.l #handler,vector` install seeds its target.
2. The matcher's hit list includes already-claimed functions; a head's candidates must be read with
   the object's *unclaimed* names and the body (the twins' candidates all matched by signature).
3. Renaming a head rewrites `uses()` in its callers: `_ata_request_sense() uses(_ide_device_type,
   _ide_read)` broke a pinned `CheckMachineVocabulary` string until updated.
4. `check-emutos-step` ran 71 s (budget 120 s) on a host carrying four sibling gates.
5. A `.S` label row brings no parameter rows: `_fix_trap` keeps its `arg_XX` slots.
6. A blanket text replace of a count hits SHA-256 strings (`...2aca241015...`) — patch hashes in full.

## Bar, as it now stands

Branch `690-emutos-names-residue` (`ca3126bb`); Debug and Release solutions and harness built
(`--no-incremental` for the harness); `check-reversec` 185 ok, `check-emutos-reversible` 18 ok,
`check-emutos-step` 18 ok, `check-machine-vocabulary` 23 ok, `check-lowering-table` 17 ok,
`check-citations` 22 ok, `check-st-calls` 48 ok, `check-emutos-continuations.py` PASS,
`census-emutos-unknown.py` PASS, `check-layers.sh` PASS, four Rick Dangerous `./verify`
`equal:true`, `build-emutos-reversec.sh` twice byte-identical, `compile --verify` `equal: true`,
generator run twice identical; `scripts/validate.sh` not run end to end (tooling-only,
`git diff --stat origin/main -- src/TheST.Machine` empty).

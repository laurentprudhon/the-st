# #690 — after: the EmuTOS names residue — 29 more heads named, the object-scoped 16 still open

**Verdict: partially met.** The deeper matcher named **29** of the 165 `sub_` heads that #623
left: 165 → **136** `sub_` heads (plus the 2 shared `run_` tails). The ticket's other asks did
not land in this sitting: the 16 object-scoped candidates are a **ruling put to the owner and
unanswered** (the question and its evidence table went out; silence is not accepted, so all 16
stay `sub_` — including `fdc_start_dma_write`, which was recognised by body reading and then put
back because it is one of the 16), the `.S` entries were examined and not landed, the 13
no-evidence heads are still unresolved, and no `arg_XX` slot, `d_` view or raw `(sp + 0x…)`
access moved (297 `arg_XX` left, 432 `d_` views, 551 raw accesses unchanged). The tree is
behaviourally untouched: tooling-only, `git diff --stat origin/main -- src/TheST.Machine` empty,
no `scripts/validate.sh` end to end.

Base `faadfc2f` (merge of the brief, #691); branch `690-emutos-names-residue`, worktree
`/opt/data/the-st-wt/690-emutos-names-residue`.

## Commits

1. **`1ab073b7` — `reversec: EmuTOS residue pass (#690) — the deeper matcher names 29 more sub_ heads`**:
   `scripts/derive-emutos-source.py` (`STATIC_C_FUNCTIONS` 104 → **133** rows, each with its
   evidence), the regenerated `EmutosSourceNames.cs` (1 023 functions, **1 795** parameter rows),
   the regenerated `project.json` / `project.json.gz`, the `TheST.Emulator.csproj` comment.
2. **`ab7e4f33` — `harness(#690): pin the residue artifact and grade the deeper matcher`**:
   `CheckEmutosReversible.cs` (sizes/sha), `CheckMachineVocabulary.cs` (moved count pins + the
   new #690 row, 22 `ok`).
3. **docs** — `README.md`, `design/analysis-toolchain.md` (§5.5 paragraph + the check table and
   the summary), the guide (`12-open-questions.md`, `07-the-trap-interface.md`, schemas
   19/20/21/22), this record and the #690 brief rewritten as the program for the remainder.

## The 29 names, and the evidence that carries each

Every row is the only candidate inside the object's `.c` source at its evidence depth (entry
slots, the named functions the body calls through macros and same-file static inlines, the data
symbols it reads, string literals, distinctive constants), and each was read against the source
before landing.

- **`bios/clock.c`** — `0xE02CF0 _int2bcd` (`/10` by `mulu #0xCCCD`, `<<4`), `0xE02D1C _bcd2int`
  (`(a & 0xF) + ((a >> 4) * 10)`), `0xE02D3E _extract_time` (shifts 11/5, masks 0x3F),
  `0xE02EEA _monstersetdt` (`uses(_extract_time, _int2bcd)`, year `+1980 % 100`, registers
  0/1/2/4/5/6; `extract_date` and `write_ds1307` inlined).
- **`bios/floppy.c`** — `0xE057C0 _switch_density` (`finfo[dev]` at 0x3148 stride 11,
  `drive_type +4`, `cur_density +5`, DENSITY_HD 3), `0xE05856 _convert_drive_and_side` (table
  0xE0682A `05 03` and default 7, side clears bit 0), `0xE05888 _set_fdc_reg` (control=reg,
  delay loop on 0x313C, data=value), `0xE059D2 _fdc_start_dma_read` (its one call site folded
  `count` to 1: 0x190 → 0x90 → data=1), `0xE059FA _get_fdc_reg` (`reg` folded to FDC_CS 0x80:
  control=0x80, delay, read data), `0xE05A10 _dummy_seek` (cur_dev 0x3138, `finfo` 0x3148,
  cur_track +6), `0xE05B8C _set_track` (compares cur_track, `set_fdc_reg(0x86)`,
  `flopcmd(actual_rate | 0x10)`), `0xE05BFE _decode_error` (returns EGENRL −12, ESECNF −8,
  EWRPRO −13, E_CRC −4, EDRVNR −2). `0xE05916` (`fdc_start_dma_write`) is one of the 16 and
  stays `sub_`.
- **`bios/acsi.c`** — `0xE01A74 _acsi_end` (`flock`, `hz_200`, next_acsi_time 0x25DC),
  `0xE01D86 _acsi_testunit` (`bzero`, `send_command`, `dskbufp`).
- **`bdos/fsio.c`** — `0xE11118 _addit` (OFD `o_dfd +4`, `o_dmd +8`, `o_bytnum +0x18`,
  `o_curbyt +0x22`, DFD `o_fileln +0x0A`, `o_flag |= 1`); **`bdos/fsdir.c`** — `0xE0F612 _freednd`
  (`xmfreblk`, recursive `freednd`, head param `inout u32 dn @ sp + 4`).
- **`bios/conout.c`** — `0xE039DC _cell_addr` (`v_cel_mx`, `v_cel_my`, `v_cel_wr`, `v_bas_ad`,
  `v_cur_of`, `v_planes`), `0xE03A32 _neg_cell` (`v_cel_ht`, `v_lin_wr`, `v_stat_0`, `v_planes`);
  **`bios/initinfo.c`** — `0xE08C9A _print_spaces` (`cprintf`); **`bios/vt52.c`** — `0xE0BC58 _nop`
  (the only empty function body in the file).
- **`vdi/vdi_col.c`** — `0xE169CC _vdi2ste` (`(col*3 + 100) / 200`, then
  `((col & 1) << 3) | (col >> 1)`, constants 100 and 200); **`vdi/vdi_fill.c`** —
  `0xE176C8 _get_color` (`v_planes`); **`vdi/vdi_text.c`** — `0xE1BD7C _trnsfont` (`FWIDTH`,
  `DELY`, `FBASE`), `0xE1BE24 _calc_width` (Fonthead `cur_font +4`, `first_ade +0x24`,
  `flags +0x42 & 8`, `off_table +0x48`, `scaled +0x46`, `dda_inc +8`, `style +0x1A`, calls
  `act_siz`).
- **`aes/gemevlib.c`** — `0xE1FC98 _ev_rets` (`mtrans` 0xCA38, `pr_xrat`, `pr_yrat`, `pr_button`,
  `xrat`, `yrat`, `button`, `kstate`); **`aes/gemrslib.c`** — `0xE26910 _get_sub` (`rs_hdr`
  0xCAB0); **`aes/gemwmlib.c`** — `0xE285BC _w_nilit`.
- **`desk/deskfun.c`** — `0xE30FEA _remove_one_level` (`filename_start`, `strcpy`, `+2`);
  **`desk/deskinf.c`** — `0xE32478 _scroll_conf_funkeys` (`inf_sset`, textpos 0xE77A, maxpos
  0xE778, amount at `sp + 12`).

## Witnesses, before → after

| witness | before (`faadfc2f`, sha `847167cf…`) | after (code `1ab073b7` + harness `ab7e4f33`) |
|---|---|---|
| `sub_` heads in `project.json` | 165 (`+ run_` 2) | **136** (`+ run_` 2) |
| body slot locals | 1 909 = 1 577 named + 332 `arg_XX` | **1 908 = 1 611 named + 297 `arg_XX`** |
| head `out`/`inout` parameters | 155 in 94 heads | 155 in 94 heads |
| generator output | 994 functions, 1 757 rows | **1 023 functions, 1 795 rows** |
| `STATIC_C_FUNCTIONS` / `FunctionRenames` | 104 / 105 | **133 / 134** |
| artifact `project.json` | 4 040 055 B, sha256 `847167cf…` | **4 039 815 B**, sha256 `bec18626…` |
| artifact `project.json.gz` | 846 653 B, sha256 `4ee94d80…` | **846 673 B**, sha256 `f2e5b35f…` |
| `compile --verify project.json` | `equal: true` | `equal: true` |
| `scripts/build-emutos-reversec.sh` twice | byte-identical | **byte-identical** (hashed before/after) |
| `check-reversec` | 185 ok | 185 ok |
| `check-emutos-reversible` | 18 ok | **18 ok** (sizes/shas moved) |
| `check-emutos-step` | 18 ok | **18 ok** (70.6 s of the 120 s budget; a first run at load 9.6 read 134 s and red the budget row — a host reading, the 17 other rows passed on both) |
| `check-machine-vocabulary` | 21 ok | **22 ok** (the new #690 row) |
| `check-lowering-table` | 17 ok | 17 ok |
| `check-citations` | 22 ok | 22 ok |
| `check-st-calls` | 48 ok | 48 ok |
| `check-emutos-continuations.py` | PASS | PASS |
| `census-emutos-unknown.py` | PASS | PASS (data untouched) |
| `check-layers.sh` | PASS | PASS |
| four Rick Dangerous `./verify` | `equal:true` | `equal:true` (worktree CLI on `ANALYSIS_CLI`) |
| `scripts/validate.sh` | — | **not run** — tooling-only ticket, `src/TheST.Machine` diff empty |

The sharpest proof is the new `check-machine-vocabulary` row: `_decode_error` at 0x00E05BFE
with `uses(_get_fdc_reg)`, `_monstersetdt` at 0x00E02EEA with `uses(_extract_time, _int2bcd)`,
`_convert_drive_and_side` at 0x00E05856 with its continuation, `_get_fdc_reg` at 0x00E059FA,
`_nop` at 0x00E0BC58, and `_invert_cell(inout u16 x @ sp + 4) uses(_cell_addr, _neg_cell)` — the
`uses(...)` edges of named callers now resolve to the new names.

## The 16 object-scoped candidates — the ruling, put and unanswered

The question went to the owner with the evidence table: *is the `.sym` object marker's
translation-unit scope enough evidence when the candidate fits the observed slots, calls and
data and is unique inside the object's source file (another file has a same-signature function)?*
The form timed out with no answer, so all 16 stay `sub_` (silence is not accepted) and their rows
were not added:

`0xE05916 fdc_start_dma_write`, `0xE07144 ata_request_sense`, `0xE0F0B4 create_chain`, `0xE13064
find_mpb`, `0xE16D8C build_vwk_chain`, `0xE1B600 hwblit_raster`, `0xE1BDA6 setup_width_height`,
`0xE1C41A make_header`, `0xE20D6C path_changed`, `0xE20DD0 select_drive`, `0xE218F4 gsx_xline`,
`0xE228CE gr_setup`, `0xE248F4 menu_fixup`, `0xE30B44 fl_free`, `0xE30F8A build_selected_path`,
`0xE34FF2 get_key`.

`0xE05916` is `fdc_start_dma_write` (writes 0x90 then 0x190 to the DMA control, count to the data
register, then the `cookie_mch == MCH_FALCON` modectl loop), recognised on a full-body read but
kept `sub_` because it is one of the 16. The ruling is the first thing the next sitting needs;
the evidence table with observed slots/calls/data per head is in the #690 brief.

## What the matcher found beside the ticket (and the false leads)

- The statement parser originally split functions at every column-0 line, so everything after
  a `L_…:` label was lost: the 79 ambiguous heads read as if their bodies were half missing.
  Reading until the closing `}` at column 0 fixes it; `monstersetdt` only resolves with the
  full body.
- The constants check is a discriminator, not a filter: requiring observed constants ⊆ source
  constants redded almost everything (the compiler rewrites `%10`/`/10` into `mulu #0xCCCD` and
  keeps shifts). Used as a score it picked `extract_time` (0xE02D3E) and `vdi2ste` (0xE169CC),
  which held up on reading; for 0xE02EEA it pointed at `extract_date`, and reading the body
  showed `monstersetdt` (the constants 9/15/31 came from the inlined `extract_date`).
- A candidate with no required names (a function that calls nothing and reads no data, e.g.
  `convert_drive_and_side`) matches any head with the same slots; the strict rule accepted
  `byteswap` for 0xE040D0 until the body was read (it is a range check, not the word-swap
  loop). That row was dropped.
- The two constant-propagation clones (`fdc_start_dma_read` called only with 1, `get_fdc_reg`
  called only with FDC_CS) have no param slot in the project — they are the compiler's own
  copies, named after the source function.
- The first `check-emutos-step` run redded its 120 s budget row on a host at load 9.6 (five
  sibling harnesses running: `scratch-686`, `scratch-687`, `331-disk-anytime`, `283-blitter`,
  `65`, and two more): 17 rows passed and the check took 134 s; the same tree on a quieter host
  (load 7.4) passed 18 ok in 70.6 s. Re-run rather than debug the tree.

## Residue after this sitting (re-measured on the branch)

136 `sub_` heads: 27 assembly entries, 16 object-scoped candidates awaiting the ruling, and the
rest with no source candidate (69 by the strict rule), ambiguous (22), or no evidence (2).
297 `arg_XX` body slots (167 in the 136 unnamed heads, 69 in assembly, 47 in continuation
bodies, 14 beyond the parameters/other), 432 `d_` views (73 467 B), 551 raw `(sp + 0x…)`
accesses — unchanged.

## Bar, as it now stands

Branch `690-emutos-names-residue` (`ab7e4f33`) on host `7aecd6e9d21c`; `dotnet build TheST.sln -c Debug` and
`-c Release` both `Build succeeded`, harness built Debug and Release with `--no-incremental`.
`check-reversec` 185 ok, `check-emutos-reversible` 18 ok, `check-machine-vocabulary` 22 ok,
`check-lowering-table` 17 ok, `check-citations` 22 ok, `check-st-calls` 48 ok,
`check-emutos-step` 18 ok (70.6 s of 120 s),
`check-emutos-continuations.py` PASS, `census-emutos-unknown.py` PASS, `check-layers.sh` PASS,
four Rick Dangerous `./verify` `equal:true`, two `scripts/build-emutos-reversec.sh` runs
byte-identical, `analysis-cli compile --verify project.json` `equal: true`; `scripts/validate.sh`
not run end to end (tooling-only ticket; `src/TheST.Machine` diff empty).

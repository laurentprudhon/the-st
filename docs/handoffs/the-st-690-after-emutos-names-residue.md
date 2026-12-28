# #690 — after: the EmuTOS names residue — 45 heads named, the residue left to its own brief

**Verdict: partially met.** Two sittings named **45** of the 165 `sub_` heads #623 left: 29 on a
deeper evidence matcher and 16 on the owner's ruling (accepted: a candidate unique inside its
object's `.c` source at the evidence depth is enough, another translation unit's same-signature
function does not disqualify it). `sub_` heads **165 → 120** (+ the 2 shared `run_` tails).
Still open: the remaining 120 heads, the 285 `arg_XX` slots, 432 `d_` views and 551 raw
`(sp + 0x…)` accesses. The tree is behaviourally untouched: tooling-only,
`git diff --stat faadfc2f..HEAD -- src/TheST.Machine` empty, no `scripts/validate.sh` end to end.

Base `faadfc2f` (merge of the brief, #691); branch `690-emutos-names-residue`; first landing
merged as `00ad9ee0` (#694); second landing `7571f022` (code) + `f3cf4740` (harness) + `bd78c5d3`
(docs), on `12a2908a`, merged as **`0ca042a4`** (#713). The ticket stays open; the closing brief for the residue is
`docs/handoffs/the-st-690-emutos-names-residue.md`.

## Commits

First landing (#694, merged `00ad9ee0`):
1. **`1ab073b7`** — `reversec: EmuTOS residue pass (#690)` — 29 deeper-matcher rows (STATIC_C_FUNCTIONS 104 → 133), generator 1 023 functions / 1 795 rows, regenerated artifact.
2. **`ab7e4f33`** — `harness(#690)` — artifact pins, count pins, the #690 row.
3. **`fbce391f`** — docs — README, design §5.5, guide, the first record and the brief for the remainder.

Second landing (owner ruling):
4. **`7571f022`** — `reversec(#690): the owner's ruling — the 16 object-scoped candidates take their names` — STATIC_C_FUNCTIONS 133 → 149 rows, generator 1 039 functions / 1 815 rows, FunctionRenames 150, regenerated artifact.
5. **`f3cf4740`** — `harness(#690): pin the ruling's artifact and grade the 16 rows`.
6. docs — README, design §5.5, guide ch 7/12 and schemas 19/20/21/22, this record, the closing brief (the handoff file for the residue).

## The 45 names

**29 on the deeper matcher** (each the only candidate in the object's `.c` source at its
evidence depth, read against the source): `0xE02CF0 _int2bcd`, `0xE02D1C _bcd2int`,
`0xE02D3E _extract_time`, `0xE02EEA _monstersetdt` (bios/clock.c); `0xE057C0 _switch_density`,
`0xE05856 _convert_drive_and_side`, `0xE05888 _set_fdc_reg`, `0xE059D2 _fdc_start_dma_read`
(count folded to 1), `0xE059FA _get_fdc_reg` (reg folded to FDC_CS), `0xE05A10 _dummy_seek`,
`0xE05B8C _set_track`, `0xE05BFE _decode_error` (bios/floppy.c); `0xE01A74 _acsi_end`,
`0xE01D86 _acsi_testunit` (bios/acsi.c); `0xE11118 _addit` (bdos/fsio.c); `0xE0F612 _freednd`
(bdos/fsdir.c); `0xE039DC _cell_addr`, `0xE03A32 _neg_cell` (bios/conout.c); `0xE08C9A _print_spaces`
(bios/initinfo.c); `0xE0BC58 _nop` (bios/vt52.c, the only empty body in the file); `0xE169CC _vdi2ste`
(vdi/vdi_col.c); `0xE176C8 _get_color` (vdi/vdi_fill.c); `0xE1BD7C _trnsfont`, `0xE1BE24 _calc_width`
(vdi/vdi_text.c); `0xE1FC98 _ev_rets` (aes/gemevlib.c); `0xE26910 _get_sub` (aes/gemrslib.c);
`0xE285BC _w_nilit` (aes/gemwmlib.c); `0xE30FEA _remove_one_level` (desk/deskfun.c); `0xE32478 _scroll_conf_funkeys` (desk/deskinf.c).

**16 on the owner's ruling** (object-scoped unique at the evidence depth): `0xE05916
_fdc_start_dma_write` (bios/floppy.c), `0xE07144 _ata_request_sense` (bios/ide.c), `0xE0F0B4
_create_chain` (bdos/fsbuf.c), `0xE13064 _find_mpb` (bdos/umem.c), `0xE16D8C _build_vwk_chain`
(vdi/vdi_control.c), `0xE1B600 _hwblit_raster` (vdi/vdi_raster.c), `0xE1BDA6 _setup_width_height`
and `0xE1C41A _make_header` (vdi/vdi_text.c), `0xE20D6C _path_changed` and `0xE20DD0 _select_drive`
(aes/gemfslib.c; the head now carries `inout u32 treeaddr @ sp + 4, inout u16 drive @ sp + 8,
inout u16 redraw @ sp + 10`), `0xE218F4 _gsx_xline` (aes/gemgraf.c), `0xE228CE _gr_setup`
(aes/gemgrlib.c), `0xE248F4 _menu_fixup` (aes/gemmnlib.c), `0xE30B44 _fl_free` (desk/deskfpd.c),
`0xE30F8A _build_selected_path` (desk/deskfun.c), `0xE34FF2 _get_key` (desk/desksupp.c).

## Witnesses, before → after

| witness | before (`faadfc2f`, sha `847167cf…`) | after (`f3cf4740` on `12a2908a`) |
|---|---|---|
| `sub_` heads in `project.json` | 165 (`+ run_` 2) | **120** (`+ run_` 2) |
| body slot locals | 1 909 = 1 577 named + 332 `arg_XX` | **1 909 = 1 624 named + 285 `arg_XX`** |
| `arg_XX` split | — | 154 in 120 unnamed heads, 69 in assembly, 48 in continuation bodies, 14 beyond/other |
| head `out`/`inout` parameters | 155 in 94 heads | 155 in 94 heads; 18 heads carry 20 `in` parameters (22 byte views) |
| generator output | 994 functions, 1 757 rows | **1 039 functions, 1 815 rows** |
| `STATIC_C_FUNCTIONS` / `FunctionRenames` | 104 / 105 | **149 / 150** |
| artifact `project.json` | 4 040 055 B, sha256 `847167cf…` | **4 039 864 B**, sha256 `2aa832f5…` |
| artifact `project.json.gz` | 846 653 B, sha256 `4ee94d80…` | **846 739 B**, sha256 `8e988d60…` |
| `compile --verify project.json` | `equal: true` | `equal: true` |
| `scripts/build-emutos-reversec.sh` twice | byte-identical | **byte-identical** |
| `check-reversec` | 185 ok | 185 ok |
| `check-emutos-reversible` | 18 ok | **18 ok** (sizes/shas moved) |
| `check-emutos-step` | 18 ok | **18 ok** (70.6 s of 120 s; a load-9.6 host reads 134 s — re-run) |
| `check-machine-vocabulary` | 21 ok | **22 ok** (the #690 row now names the 16) |
| `check-lowering-table` | 17 ok | 17 ok |
| `check-citations` | 22 ok | 22 ok |
| `check-st-calls` | 48 ok | 48 ok |
| `check-emutos-continuations.py` | PASS | PASS |
| `census-emutos-unknown.py` | PASS | PASS (data untouched) |
| `check-layers.sh` | PASS | PASS |
| four Rick Dangerous `./verify` | `equal:true` | `equal:true` |
| `scripts/validate.sh` | — | **not run** — tooling-only ticket, `src/TheST.Machine` diff empty |

## The ruling

The question went to the owner twice (the first form timed out; silence was not accepted). The
owner accepted the 16 object-scoped candidates on translation-unit scope: a candidate unique
inside its object's `.c` source at the evidence depth (entry slots, calls through macros and
same-file static inlines, data symbols, strings) is enough evidence, even when another
translation unit has a same-signature function. All 16 rows are in `STATIC_C_FUNCTIONS` with
their evidence in the trailing comment.

## The residue after both sittings (re-measured on the branch)

120 `sub_` heads: **27 assembly `.S` entries**; **63 with no source candidate** under the strict
matcher; **28 ambiguous or twinned** (19 ambiguous plus 9 heads belonging to four candidates
that match two heads each — `0xE06A4E`/`0xE06C7E` both `ide_device_type`, `0xE26A26`/`0xE26AB8`
both `rs_sglobe`, `0xE28664`/`0xE2887C` both a gemwmlib function, `0xE2CFD0`/`0xE2D010` both
`gem_if0` — and `0xE040D0`, whose `byteswap` match is a body-shape false lead, a range check not
the swap loop); **2 with no evidence**. Body `arg_XX` 285 (154 / 69 / 48 / 14), `d_` views 432
(73 467 B), raw `(sp + 0x…)` accesses 551 — unchanged.

## False leads and traps the second sitting confirmed

- A statement parser that splits at column-0 lines loses every body past its first `L_…:`
  label (`monstersetdt` only resolves with the full body).
- Constants are a score, not a filter: `%10`/`/10` compile to `mulu #0xCCCD`; a constant match
  pointed at `extract_date` for a body that is `monstersetdt` (inlined `extract_date`).
- A candidate with no required names matches any head with the same slots; `byteswap` at
  0xE040D0 stays a false lead (the body is a range check).
- Constant-propagation clones (`_fdc_start_dma_read` count=1, `_get_fdc_reg` reg=FDC_CS) have no
  parameter slot in the project.
- The 16 ruling rows needed the owner's word; `fdc_start_dma_write` was recognised on body
  reading and held back for the ruling until it came.
- `check-emutos-step`'s budget row reds on a busy host (load 9.6 reads 134 s; the same tree
  passes 18 ok in 70.6 s at load 7.4) — re-run alone before reading it as a regression.

## Bar, as it now stands

Branch `690-emutos-names-residue` (`f3cf4740`) on `12a2908a`; `dotnet build TheST.sln -c Debug`
and `-c Release` both `Build succeeded`, harness built Debug with `--no-incremental`;
`check-reversec` 185 ok, `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok,
`check-machine-vocabulary` 22 ok, `check-lowering-table` 17 ok, `check-citations` 22 ok,
`check-st-calls` 48 ok, `check-emutos-continuations.py` PASS, `census-emutos-unknown.py` PASS,
`check-layers.sh` PASS, four Rick Dangerous `./verify` `equal:true`, two
`scripts/build-emutos-reversec.sh` runs byte-identical, `analysis-cli compile --verify` `equal:
true`, generator run twice identical; `scripts/validate.sh` not run end to end (tooling-only
ticket; `src/TheST.Machine` diff empty).

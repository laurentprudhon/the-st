# #623 — EmuTOS sub_ names: executed and closed

> **Closing state.** Written 2026-12-27 on host `7aecd6e9d21c`; numbers re-taken on the branch's
> merge of `origin/main` (`d83ae00b`) at **`da638532`**, with the record's docs commit on top.
> Ticket **#623** is done: the after-record is
> **`docs/handoffs/the-st-623-after-emutos-sub-names.md`** (the full witness table and the traps
> that were real). This file is the closing state for the next reader, not a program.

## 1. what the tree hands you

- **The matcher landed 79 of the 244 `sub_` heads.** `scripts/derive-emutos-source.py`'s
  `STATIC_C_FUNCTIONS` now lists **104** rows (25 from #618 + 79 from #623), each comment naming
  its evidence; `FunctionRenames` has **105** entries (with `_aestrap`). The 79 are: **62**
  static C functions matched uniquely across the whole 1.4 tree at their evidence depth (stack
  slots, calls through same-file inlined statics and function-like macros, low-RAM data symbols,
  string literals; the `.sym` `.o` marker scopes the translation unit — source order was
  measured not to hold), **3** resolved through the callees of a function already matched to
  them (`_conout`, `_fs_pspec`, `_cnx_put`), and **14** emitted copies of `include/string.h:38`
  `static __inline__ strcpy` (the byte-copy loop, two pointer slots; `_strcpy`, `_strcpy_2`, …).
- **The table and artifact moved together.** `EmutosSourceNames.cs`: **994** functions, **1 757**
  parameter rows (was 915 / 1 579); generator idempotent (run twice, identical bytes).
  `project.json` **3 954 509 B** sha256
  `4d977b4b7d51bd09bae857f92e15940eb72695a0e0dc7936d38cab7943aff796`;
  `project.json.gz` **830 084 B** sha256
  `fc05467da2a78fb0707f0d68a9f940cf56dbc384a796c77bebd9d79c0d04e6b7`; `compile --verify`
  `equal: true`; `scripts/build-emutos-reversec.sh` twice byte-identical. Census unchanged:
  54 521 instructions (tier 1 25 594 / tier 2 28 442 / tier 3 485), 54 171 statements, 1 283
  functions, 1 428 heads, 84 226 data bytes (82 962 unknown), 19 enums / 311 enumerators.
- **The residue is 165 `sub_` heads** (`_sub_` + 2 `run_` generated names left: 167, down from
  246): 26 assembly entries (`.S` local labels), 13 with no slot/call/data/string evidence, 31
  with no matching source function, 79 ambiguous (2+ candidates at the same depth), and 16
  unique in their translation unit but not tree-wide (`fdc_start_dma_write`,
  `ata_request_sense`, `create_chain`, `find_mpb`, `build_vwk_chain`, `hwblit_raster`,
  `setup_width_height`, `make_header`, `path_changed`, `select_drive`, `gsx_xline`, `gr_setup`,
  `menu_fixup`, `fl_free`, `build_selected_path`, `get_key` — left `sub_` by the ticket's
  tree-wide uniqueness rule; accepting translation-unit scope would be a ruling).
- **Stack slots:** body locals 1 909 = **1 524 named + 385 `arg_XX`** (was 1 361 + 548); head
  params **154** in 93 heads (102 named / 52 positional); 551 raw `(sp + 0x…)` accesses left.
  The 385 split 196 `sub_` / 62 assembly / 53 continuation / 28 flag-named / 17 sub-word / 13
  beyond-parameter / 16 other (runtime/header/mismatch/residual in named bodies).
- **Witnesses on the merged tree:** `check-reversec` 147 ok, `check-emutos-reversible` 18,
  `check-emutos-step` 18, `check-machine-vocabulary` **15** (the new #623 row asserts `_flopio`
  0x00E05C44 with `userbuf`, `_strcpy` 0x00E27368 with `dest`, `_conout` 0x00E0EACE with `h`,
  `_OK_id` 0x00E04200, and `flopio`/`iorec`/`strcpy` in the source), `check-lowering-table` 17,
  `check-citations` 15, `check-st-calls` 48, `check-emutos-continuations.py` PASS,
  `check-layers.sh` PASS, four Rick Dangerous `./verify` `equal:true`. `scripts/validate.sh`
  was not run end to end (tooling-only ticket; `src/TheST.Machine` diff empty).

## 2. what is left (none of it this ticket's)

- **#624** — Reverse C: byte views inside a word/pointer parameter (17 slots) and the
  `sr.<bit>` flag spelling for the 28 flag-named parameters. Brief on `main`
  (`docs/handoffs/the-st-624-byte-views-and-flag-names.md`), its pins moved to the #623
  artifact and 15 `ok`.
- **#625** — EmuTOS low-memory sysvars from `tosvars.ld` as constants spelled only where the
  compiler reproduces the exact words. Brief on `main`
  (`docs/handoffs/the-st-625-lowmem-sysvars.md`), pins moved likewise.
- **The 16 object-scoped-only candidates** above, if the owner accepts translation-unit
  uniqueness; otherwise they stay `sub_` with the record's reason.
- **#595**, **#612**, **#620**, **#616** — neighbouring notation tickets, unchanged.

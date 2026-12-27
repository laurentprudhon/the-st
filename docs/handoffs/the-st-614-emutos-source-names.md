# #614 — EmuTOS second pass: source-faithful names, structures, enums and a newcomer's guide (closed)

> **Closed 2026-12-27 on host `7aecd6e9d21c`**: the second pass landed in `the-st`; the record is
> `docs/handoffs/the-st-614-after-emutos-source-names.md`. Base `bfacbdc0` (main after #604).
> Worktree `/opt/data/the-st-wt/602-emutos-quality`, branch `614-emutos-source-names`.
> Landed as **`b2f54e78`** (PR #615).

## What the ticket asked

A second pass over the shipped v2 EmuTOS reversible C (`roms/emutos-1.4/etos256uk-reversec/`),
staying faithful to EmuTOS's own source: introduce more struct and enum types, better names for
functions, parameters and locals, and additional comments to make the code easier to read, and
update the book accordingly — re-read as someone discovering the Atari ST for the first time.

## The rule

**A name in the reversible C is a name EmuTOS's source already uses, and the image confirms it.**
Two ways a source name reaches the code, both from the tracked `roms/emutos-1.4/src` tree:

- **Stack slots**: `scripts/derive-emutos-source.py` reads each C function's signature and lays
  its parameters out in EmuTOS's `-mshort` convention (entry offsets from `sp + 4`, 2 bytes for
  `int`/`WORD`/`UWORD`/promoted `char`, 4 for `LONG`/`ULONG`/pointers). The emitter renames a slot
  only when offset and width both match, the name is safe (not a global, register, flag or C
  keyword, not repeated in the function); otherwise it stays `arg_XX`. A sub-word view of a larger
  argument is never named with the whole argument's name — it stays `arg_XX`.
- **Data and constants**: typed objects the ROM carries go into `EmutosRomData` with the source's
  names and layouts (`bios_ent`, `bios_vecs[12]`, `xbios_ent`, `xbios_vecs[142]`, `struct KeyTbl
  _keytbl_uk` and its six tables); constants are enums in `EmutosSourceNames.VocabularyText`
  generated from `include/cookie.h`, `tosvars.ld` and the trap entries, and a literal is replaced
  in a statement only when its width matches and the compiler's own lowering reproduces the
  instruction. A function entry is renamed from the source only where the evidence is explicit
  (`sub_00E1ECF8` = `_aestrap`).

The generated `EmutosSourceNames.cs` is committed; `scripts/validate.sh` reruns the generator and
diffs it, and `check-machine-vocabulary` grades the table against the source files themselves.

## Result

1 200 of 1 910 stack slots now carry EmuTOS's parameter names (`num`/`vector` in `_mfpint`,
`amount` in `_xmalloc`, `cx`/`pcrys_blk` in `_super`); 710 keep `arg_XX`. 19 enums / 311
enumerators (14 machine + 5 EmuTOS: `CookieTag`, `MachineId`, `VideoId`, `MemoryValidityMagic`,
`Trap2Opcode`); 19 cookie-tag, 7 magic, 6 TRAP #2 and 3 MVID names in statements; `bios_vecs`,
`xbios_vecs` and `KeyTbl` placed and typed; 414 `sub_`/`run_` names. Artifact 3 954 576 B
(`175b1498…`), gzip 828 859 B (`3d65bd0c…`), `compile --verify` `equal: true`. The guide now opens
with `00-first-steps.md` and every changed excerpt/count is brought forward; citations clean
(14 files). Gates: `check-reversec` 147, `check-machine-vocabulary` 12, `check-emutos-reversible`
18, `check-emutos-step` 18, `check-lowering-table` 17, `check-citations` 15, `check-st-calls` 48,
four Rick Dangerous `./verify` equal, `check-layers.sh` PASS, `src/TheST.Machine` diff empty.

## Not settled

- The 710 `arg_XX` slots (assembly functions, sub-word views) and the 414 generated names.
- KeyTbl field accesses via `_get_keytbl`'s returned pointer stay raw offsets; `_MCH`/`_VDO`
  comparisons outside `_fill_cookie_jar` stay numeric; low-memory variables have annotation names
  only; the unknown 82 962 bytes and 5 298 labels are unchanged.

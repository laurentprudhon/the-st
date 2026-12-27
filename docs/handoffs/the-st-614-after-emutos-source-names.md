# #614 — after: EmuTOS second pass — source names, KeyTbl, domain enums, newcomer's guide

**Verdict: met.** The second pass over the shipped v2 EmuTOS reversible C is landed: stack slots
take EmuTOS's own parameter names where the source signature is unambiguous (1 200 of 1 910 slots;
710 keep `arg_XX`), the ROM's source-named data is declared and typed (`bios_ent`/`bios_vecs[12]`,
`xbios_ent`/`xbios_vecs[142]`, `struct KeyTbl _keytbl_uk` + six tables), five EmuTOS domain enums
join the machine block (`CookieTag`, `MachineId`, `VideoId`, `MemoryValidityMagic`,
`Trap2Opcode`; 19 enum types / 311 enumerators), the unambiguous literals are spelled through
them (19 cookie-tag, 7 magic, 6 TRAP #2 opcode, 3 MVID references), `sub_00E1ECF8` is `_aestrap`,
and the guide opens with `00-first-steps.md` for a reader who has never met an Atari ST, with
every changed excerpt and count brought forward. `compile --verify` is `equal: true` on the 3 954 576 B
project (`175b1498…`, gzip 828 859 B `3d65bd0c…`); all gates green: `check-reversec` **147 ok**,
`check-machine-vocabulary` **12 ok** (the table graded against four source signatures read from
`mfp.c`, `umem.c`, `gemsuper.c`, `cookie.h`, `ikbd.h`), `check-emutos-reversible` 18,
`check-emutos-step` 18, `check-lowering-table` 17, `check-citations` 15 (14 guide files, 218
address tokens, 0 unresolved), `check-st-calls` 48, four Rick Dangerous `./verify` equal,
`check-layers.sh` PASS, `src/TheST.Machine` diff empty.

Host `7aecd6e9d21c`, 2026-12-27. Base `bfacbdc0` (main after #604/#558/#606); branch
`614-emutos-source-names`, worktree `/opt/data/the-st-wt/602-emutos-quality`.
**Landed as `b2f54e78`** (PR #615); branch commit `769f5313`.

## What landed

**1. The generated table (`scripts/derive-emutos-source.py` → `EmutosSourceNames.cs`).** The script
reads the tracked `roms/emutos-1.4/src` tree + `etos256uk.sym`/`.src` and writes the C# table the
emitter consults:

- `Parameters`: 854 C functions, 1 377 rows (function address, entry-relative offset, width,
  name) from the source signatures (16-bit `int`/`WORD`/`UWORD`, 32-bit `LONG`/`ULONG`/pointers,
  `char`/`UBYTE` occupying a promoted 2-byte slot); parameters named `n/z/v/c/x` or a register are
  skipped.
- `VocabularyText`: `CookieTag` (the 19 `COOKIE_*` tags with their ASCII fourcc in the comment),
  `MachineId` (`MCH_*`), `VideoId` (`VDO_*`), `MemoryValidityMagic` (the four magic numbers of
  `tosvars.ld`) and `Trap2Opcode` (`TRAP2_VDI_OPCODE` 0x73, `TRAP2_AES_OPCODE` 0xC8,
  `TRAP2_AES_TRAP_OPCODE` 0xC9).
- `FunctionRenames`: `0x00E1ECF8` → `_aestrap` (`aes/gemdosif.S:222`; the vector installed by
  `_set_aestrap`).
- `Literals` / `AddressLiterals` and `ApplyConstants(LowerEnv)`: cookie tags and magic numbers on
  long literals; the three TRAP #2 opcode tests at their exact instruction addresses; and
  `VDO_STE`/`MCH_MSTE`/`MCH_STE` at the three `_fill_cookie_jar` stores (`0x00E09E4C`,
  `0x00E09E94`, `0x00E09EA0`).

**2. The v2 emitter (`Decompiler.V2.cs`).** A stack slot takes a source name when
`EmutosSourceNames.TryParameter` matches its entry-relative offset and width (entry offset = `a6`
offset − 4 for framed functions; `char` width 1 matches a 2-byte slot), the name is not in
`usedNames`/`useableNames`, not a machine register or flag, and not already used in the function;
otherwise it keeps `arg_XX`. The declarations append `VocabularyText` after the ROM data block,
the env registers every struct in `EmutosRomData.Structs` and calls `ApplyConstants`. A candidate
statement's literals matching a rule (width from the `b`/`w`/`l` suffix) are rewritten to the
identifier, re-parsed with `Parser.ParseSingleStatement` and accepted only when `LowerMatchesV2`
reproduces the instruction. Function naming consults `TryFunctionName` before falling back to
`sub_`/`run_`.

**3. Data (`EmutosRomData.cs`).** New placed objects: `u16 bios_ent`, `u32 bios_vecs[12]`,
`u16 xbios_ent`, `u32 xbios_vecs[142]`, `struct KeyTbl _keytbl_uk` (30 bytes, seven pointers +
`u16 features`), `_keytbl_uk_norm`/`_shft`/`_caps` (`u8[128]`), `_keytbl_uk_altnorm`/`_altshft`/
`_altcaps` (`u8[1]`); `StructText` gains `struct KeyTbl`, `Structs` lists `FontHead` (90) and
`KeyTbl` (30). `_biostrap`/`_xbiostrap` now read `lea(bios_vecs, a0)` / `lea(xbios_vecs, a0)`;
`_get_keytbl` returns `0x00E03F2E`, now declared as `_keytbl_uk`.

**4. The artifact.** `project.json` 3 954 576 B sha256
`175b1498e5d7650c8d73480c9c5bc035d45c897a630856edab07d5d26ef77ee7`; `project.json.gz` 828 859 B
sha256 `3d65bd0ced3b08cd2ff6566b52a48659adc076b7d0da75e3c916e6e7adc3cf7e`; census unchanged
(54 521 instructions, 54 171 statements, 1 283 functions, tiers 25 594 / 28 442 / 485, data
84 226 B, 559 raw sp accesses); 19 enums / 311 enumerators; 189 `HW_*` and 41 `VEC_*` refs;
1 200 source-named slots, 710 `arg_XX`; 414 `sub_`/`run_` names.

**5. The gates.** `tools/validation-harness/CheckMachineVocabulary.cs`: counts 14 machine + 5
EmuTOS enums, 311 enumerators; asserts the new placed types, the named slots (`_mfpint`'s `num`/
`vector`, `_xmalloc`'s `amount`, `_super`'s `cx`/`pcrys_blk`), `_aestrap`, 19+ cookie refs and the
magic/TRAP #2/MVID names; reads four source files to confirm the table agrees with
`mfp.c`/`umem.c`/`gemsuper.c`/`cookie.h`/`ikbd.h`. `scripts/validate.sh` reruns the generator and
diffs the generated file (step added). `CheckEmutosReversible.cs` pins moved to the new sizes and
shas; `CheckReverseC.cs` untouched (147 ok).

**6. Docs and the guide.** `roms/emutos-1.4/etos256uk-reversec/README.md` (artifact table, EmuTOS
vocabulary paragraph, typed-data paragraph, stack-slot paragraph, generator note);
`design/analysis-toolchain.md` (worked split 3, new #614 paragraph, census row, gate rows);
guide: new `00-first-steps.md` (the ST in five minutes, TOS/EmuTOS in five minutes, how to read a
statement line, glossary table, reading path) and README "Start here"; chapters 2/7/8/9/10/11/12
updated for `xbios_ent`/`xbios_vecs`, `bios_ent`/`bios_vecs`, `_mfpint`'s `num`/`vector`,
`_xmalloc`'s `amount`, the TRAP #2 enum names, the `KeyTbl` row and enum paragraph in the memory
map, and the settled/unsettled counts (1 200/710, 414 `sub_` names). Guide citations clean: 14
files, 218 address tokens, 25 mentions, 0 unresolved. Skill `the-st-analysis-toolchain` updated
with the #614 rule.

## Still open / next

- The 710 remaining `arg_XX` slots (assembly entries; sub-word views of a promoted char or a
  pointer) and the 414 generated `sub_`/`run_` names; `_get_keytbl`'s address literal and the
  `_MCH`/`_VDO` comparisons outside `_fill_cookie_jar` still numeric.
- KeyTbl field accesses through `_get_keytbl`'s pointer are not rewritten to `->norm`/`->shft`
  (the pointer flows through `a0`); a struct-field lowering pass would be a separate ticket.
- Low-memory variables still appear as raw addresses in statements (named only in annotations).
- The unknown 82 962 bytes and 5 298 generated labels remain as in #602/#604.

## Files

- `scripts/derive-emutos-source.py` (new); `src/TheST.Emulator/Analysis/ReverseC/EmutosSourceNames.cs`
  (new, generated); `EmutosRomData.cs`, `Decompiler.V2.cs`; `TheST.Emulator.csproj` comment.
- `roms/emutos-1.4/etos256uk-reversec/{project.json, project.json.gz, README.md, guide/00-first-steps.md,
  guide/{02,07,08,09,10,11,12}-*.md, guide/README.md}`.
- `tools/validation-harness/{CheckEmutosReversible.cs, CheckMachineVocabulary.cs}`;
  `scripts/validate.sh`; `design/analysis-toolchain.md`.

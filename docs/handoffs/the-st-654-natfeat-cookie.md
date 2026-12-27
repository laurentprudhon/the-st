# #654 — closing state: the NatFeat cookie is a typed record, the census moved, the pins with it

> **Executed and closed 2026-12-27** on `the-st` `origin/main` `4d4804de` (the merge of PR **#655**,
> `Merge #654: EmuTOS reversible C — _natfeat_cookie is a T-spelled data record decoded as a
> two-statement function`; commits `f037af54` and `ad5561c0`). This file was the brief for #654 and
> is now the closing state. The record is `the-st-654-after-natfeat-cookie.md`. **#654 is done.**
>
> **In one paragraph.** `etos256uk.sym` spells `_natfeat_cookie` `T` at `0x00E0A552`, so the
> symbol-seeded decompile emitted a two-statement function from the 12 bytes `bios/natfeat.S:73-76`
> defines. `EmutosRomData` now carries `struct NatFeatCookie` (`bios/natfeat.h:16`: `u32 magic`,
> `u32 nfID`, `u32 nfCall`; 12 bytes, the fourth ROM struct beside `FontHead`/`KeyTbl`/`Command`)
> and one object `_natfeat_cookie @ 0x00E0A552` replacing the two `u32` pieces (#622's
> `natfeat_cookie_nfID`/`natfeat_cookie_nfCall`); the address in `Objects` makes `IsDataSymbol`
> true, so the `T` row stops seeding code. The decompiler's census moved: 54 521 → 54 519
> instructions (tier 1 25 594 → 25 592, tier 2 28 442, tier 3 485), 54 171 → 54 169 statements,
> 1 283 → 1 282 functions, code 177 918 → 177 914, data 84 226 → 84 230, unknown 82 962 → 82 966.
> The placed data is 485 pieces over 84 230 bytes = 53 named (10 763 B) + 432 `d_` views
> (73 467 B), 0 overlap, 0 gap. The 17 statements that read the cookie's words spell the raw
> address (`*(u32*)0x00E0A55A`), their `uses(...)` clauses drop the two pointer names, and
> `pea(_natfeat_cookie)` names the struct declaration. Artifact 3 973 004 B (sha256 `623711c6…`),
> gzip 836 701 B (sha256 `48c9918d…`); `compile --verify` `equal: true`; `cfg` on the ROM unmoved;
> legacy `--notation old` census unmoved.

## Next ticket

**#620 — a struct field plus a constant in an address term.** Its brief is
`the-st-620-field-plus-constant.md` (written by this sitting). The premise is re-proved on
`4d4804de`: with one line of a scratch copy of the `the-st-software` body project changed to
`d4 = *(u8*)(entity_array[1].y + 1);`, `analysis-cli compile --verify` answers
`statements.c:3296: unsupported term in an address expression`; the unmodified copy is
`equal: true`. The flat literal `*(u8*)0x0003C341` (the low byte of `Entity.y`) stands at six
statements in `player_update_handler`.

The parallel alternatives are unchanged: the guide track in `the-st-software` — **#566**
(interactive maps, follows #574), then #567, #568, #570, #562, #576, #577 — and **#475** (this
repo's `book/`: 5 stale bus sentences, docs-only). The Reverse-C notation tickets
**#595/#612/#616/#597** are filed without briefs.

## 1. what the tree hands you (re-taken on `4d4804de`)

| bullet | the tree today |
|---|---|
| the NatFeat cookie | `struct NatFeatCookie _natfeat_cookie @ 0x00E0A552;` in the declarations (`u32 magic; u32 nfID; u32 nfCall`, 12 bytes, `bios/natfeat.h:16`); `u8 _natfeat_cookie()` gone; `EmutosRomData.Objects` carries the object, `Structs` has `(NatFeatCookie, 12)`, `NatFeatCookieStructText` is appended with the other ROM structs |
| the cookie's readers | 17 statements spell the raw address (`*(u32*)0x00E0A556` ×6 in `_natfeat_init`, `*(u32*)0x00E0A55A` ×11 across the `_nf*` helpers and `_disk_*`); `_fill_cookie_jar` has `pea(_natfeat_cookie)` and `uses(…, _natfeat_cookie, …)`; no `uses(...)` clause names `natfeat_cookie_nfID`/`nfCall` |
| decompiler census | 54 519 instructions (tier 1 25 592, tier 2 28 442, tier 3 485), 54 169 statements, 1 282 functions, code 177 914, data 84 230, unknown 82 966; symbols 1 019 / 1 199 |
| `cfg` on the ROM | 177 948 / 1 262 / 82 934, 439 ranges, 1 287 functions, reasons 252 / 149 / 38 (unmoved: the `cfg` verb seeds every `T` row) |
| legacy `--notation old` census | 54 528 / 54 178 / 1 287, 84 198 data, unknown 82 934 — unmoved (`romData` is V2-only) |
| piece census | 485 pieces, 84 230 B, 0 overlap, 0 gap; 53 named (10 763 B) + 432 `d_` views (73 467 B) |
| view classes (predicates in the script) | other 297 / 69 450 B; printable 82 / 3 908 B; zero 53 / 109 B; pointer table 0 |
| labels | 5 298 definitions, 5 310 names, 0 at a `.sym` address — stay generated |
| the 32-byte instrument delta | `cfg` 82 934 vs decompile 82 966: the five `T`-spelled data records the decompiler skips (three font headers, `_version`, `_natfeat_cookie`) |
| artifact | `project.json` 3 973 004 B sha256 `623711c656066ff42a0a8c471295b44b53fc8d32e5425ec3eb926b49ab158d09`; `.gz` 836 701 B sha256 `48c9918ddbede64fd59c7f80569f88c1c246d09dd27b819f8bf1f36514124a20`; rebuild twice byte-identical; `compile --verify` `equal: true` |
| witnesses on `ad5561c0` (identical tree to the merge) | `check-reversec` 155, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-lowering-table` 17, `check-citations` 15, `check-st-calls` 48; guide citations row 14 files / 228 address tokens / 58 mentions / 0 unresolved; `check-emutos-continuations.py` PASS; `census-emutos-unknown.py` PASS; `check-layers.sh` PASS; Debug and Release build 0 errors; `src/TheST.Machine` untouched; `scripts/validate.sh` not run end to end (tooling-only) |
| the guide and the design | ch1's census line, ch11's last paragraph and figure 11.1's caption, ch12's typed-data and unknown-bytes bullets, schemas 21 and 22 (artifact sizes, statement/function counts); design's `#654` paragraph, the examples' tree line, worked split 3, the check table's three rows, the derived paragraph and artifact sizes |

**What #654 settles for the next sittings.**

- **A new ROM struct type must be added to two dictionaries**: `EmutosRomData.Structs`,
  `scripts/census-emutos-unknown.py`'s `STRUCT_SIZES` and `tools/validation-harness/CheckMachineVocabulary.cs`'s
  `dataSizes` — each silently skips a struct it does not know (without it the census read 484
  pieces / 84 218 B, the harness row 484 / 52 / 10 751 B).
- **A `T` row at a data address is a seed**: the fix is the `EmutosRomData.Objects` entry, never
  a statement edit or a `.sym` filter; the legacy `--notation old` census stays frozen.
- **The emitter has no field access into a typed ROM object**: an access inside a declared struct
  spells the raw absolute address (`*(u32*)0x00E0A55A`), not a member.
- **Schema 22 and ch1 carried stale pre-#622 counts** and were corrected here — a figure's
  numbers are worth grepping when the artifact moves.

## 2. residue (not #654's)

- **#620** — a struct field plus a constant in an address term (`*(u8*)(entity_array[1].y + 1)`
  refused); the brief is `the-st-620-field-plus-constant.md`.
- **#595** — the v2 emitter does not emit register-alias locals (`@ dN`) for single-width
  registers; **#612** — three spellings naming a data symbol in a value/address position (pointer
  store value, `cmpa` bound, `lea` destination); **#616** — a second label in one function cannot
  carry a store row; **#597** — a hex literal ending in a lowercase `b` is read as a typed byte
  literal (Rick `rickprg` no longer round-trips).
- **#475** — this repo's `book/`: 5 stale bus sentences (docs-only).
- The guide track in `the-st-software`: **#566**, #567, #568, #570, #562, #576, #577.
- The residue #622 item 5 named and no source names: the generated `.rsc` blocks (`desk_rsc.o`,
  `gem_rsc.o`), the unreached code (`nova.o`, `vdi_gdp.o`, the printer/serial/SCC/MIDI paths), the
  196 unmatched printable runs, and the 1 751 in-image longwords in unknown ranges (a measurement
  for the owner's Q3 decision; no seed pass has been taken from them).

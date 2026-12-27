# #654 — after: the NatFeat cookie record replaces the two pointers and the bogus function

**Verdict: met.** The 12-byte record `bios/natfeat.S:73-76` defines is a typed declaration
(`struct NatFeatCookie _natfeat_cookie @ 0x00E0A552;`), the `T` row no longer seeds code, the
decompiler's census moved as the change required, every pin moved with the artifact and the
witness rows are green. The ticket is closed. Base `74d027e8` (the #622 closing brief and this
ticket's brief); branch `654-natfeat-cookie`, worktree
`/opt/data/the-st-wt/654-natfeat-cookie`; PR **#655** merged as **`4d4804de`**.

## Commits (two before this record's docs commit)

- **`f037af54` — reversec: the NatFeat cookie record replaces the two pointers and the bogus
  function (#654).** `EmutosRomData.cs` gains `NatFeatCookieName`, `NatFeatCookieStructText`
  (`u32 magic; u32 nfID; u32 nfCall;`), the `Structs` entry `("NatFeatCookie", 12)` and one
  object `(0x00E0A552, 12, "_natfeat_cookie", "struct NatFeatCookie", …)` replacing the two
  `u32` objects `natfeat_cookie_nfID`/`natfeat_cookie_nfCall`; `Decompiler.V2.cs` appends the
  struct text for the ROM; the artifact is regenerated (`project.json` 3 973 004 B sha256
  `623711c656066ff42a0a8c471295b44b53fc8d32e5425ec3eb926b49ab158d09`, `.gz` 836 701 B sha256
  `48c9918ddbede64fd59c7f80569f88c1c246d09dd27b819f8bf1f36514124a20`); pins moved together:
  `CheckEmutosReversible` (sizes and shas, embedded statements 54 171 → 54 169),
  `CheckMachineVocabulary` (the #622 item 5 row: 485 / 53 / 10 763 / 432 / 73 467, the struct
  and declaration present, the function and the two pointer names absent, `pea(_natfeat_cookie)`
  present; its own `dataSizes` copy gains `NatFeatCookie: 12`), `README.md` (table, the
  named-data bullet, the census paragraph), the csproj comment.
- **`ad5561c0` — census-emutos-unknown.py, the guide and the design rewritten from the census
  (#654).** `scripts/census-emutos-unknown.py`: `STRUCT_SIZES` gains `NatFeatCookie: 12`, pins
  moved, `verify_named_data` checks one struct record (magic at `0x00E0A552`, the two pointers
  equal the `0x7300 rts` / `0x7301 rts` bytes, `bios/natfeat.h`'s `NatFeatCookie` and the
  declaration; `PINNED["named"]["natfeatWords"] 2 → natfeatCookies 1`). Guide ch1's census line,
  ch11's last paragraph and figure 11.1's caption, ch12's typed-data and unknown-bytes bullets,
  schemas 21 and 22. Design: the `#654` paragraph, the examples' tree line, worked split 3, the
  check table's `check-emutos-reversible`/`check-machine-vocabulary`/`check-emutos-step` rows,
  the derived paragraph and artifact sizes.

## Witnesses, before → after

| witness | before (`74d027e8`) | after (`4d4804de`) |
|---|---|---|
| statements / declarations | `u8 _natfeat_cookie() @ 0x00E0A552 { d0 = d2l; d0 = *(u8*)(--a1); }`; `u32 natfeat_cookie_nfID @ 0x00E0A556;`, `u32 natfeat_cookie_nfCall @ 0x00E0A55A;` | **`struct NatFeatCookie _natfeat_cookie @ 0x00E0A552;`**, the function and both pointer names gone; 17 statements spell the raw address (`*(u32*)0x00E0A556` ×6, `0x00E0A55A` ×11) |
| decompiler census | 54 521 / 54 171 / 1 283; tier 1 25 594, tier 2 28 442, tier 3 485; 177 918 / 84 226 / 82 962 | **54 519 / 54 169 / 1 282**; tier 1 25 592, tier 2 28 442, tier 3 485; **177 914 / 84 230 / 82 966**; symbolsResolved 1 019 / 1 199 unchanged |
| `cfg` on the ROM | 177 948 / 1 262 / 82 934, 439 ranges, 1 287 functions, reasons 252 / 149 / 38 | unchanged (the `cfg` verb seeds every `T` row) |
| placed data pieces | 486 = 54 named (10 759 B) + 432 `d_` views (73 467 B), 0 overlap, 0 gap | **485 = 53 named (10 763 B) + 432 `d_` views (73 467 B)**, 0 overlap, 0 gap |
| view classes (predicate in the script) | other 297 / 69 450 B; printable 82 / 3 908 B; zero 53 / 109 B; pointer table 0 | unchanged |
| labels | 5 298 / 5 310 / 0 at a `.sym` address | unchanged |
| artifact | 3 973 319 B `10fdda77…`; 836 683 B `7b7d3ec1…` | 3 973 004 B `623711c6…`; 836 701 B `48c9918d…`; rebuild twice byte-identical |
| `compile --verify` | `equal: true` | `equal: true`, rebuilt `3bfdc561…` |
| `check-reversec` / `check-emutos-reversible` / `check-emutos-step` | 155 / 18 / 18 | 155 / 18 / 18 |
| `check-machine-vocabulary` / `check-lowering-table` / `check-citations` / `check-st-calls` | 21 / 17 / 15 / 48 | 21 / 17 / 15 / 48 |
| guide citations row | 14 files, 226 tokens, 58 mentions, 0 unresolved | 14 files, **228 tokens**, 58 mentions, 0 unresolved |
| `check-emutos-continuations.py` / `census-emutos-unknown.py` / `check-layers.sh` | PASS / PASS / PASS | PASS / PASS / PASS |
| Debug + Release build | 0 errors | 0 errors |
| `git diff --stat origin/main -- src/TheST.Machine` | empty | empty |

**The sharpest proof is the census script's second reading, not the census delta.** A declaration
is a view that copies the manifest's bytes, so a wrong name compiles green and
`compile --verify` stays `equal: true`: `verify_named_data` re-reads the struct from the image
(magic `0x20021021` at `+0`, the two pointers at `+4`/`+8` equal the `73 00 4e 75` / `73 01 4e 75`
stub bytes), re-reads `bios/natfeat.h`'s `NatFeatCookie` (`long magic; long (* nfID)(const
char *); long (* nfCall)(long ID, ...);`) and asserts the declaration
`struct NatFeatCookie _natfeat_cookie @ 0x00E0A552;`; `CheckMachineVocabulary` asserts the bogus
function absent, the two pointer names absent, the struct text and declaration present and
`pea(_natfeat_cookie)` in the statements. A renamed or mis-sized record reds either.

The bar on the graded tree (`ad5561c0`; the merge `4d4804de` has an identical tree,
`git diff --stat ad5561c0 4d4804de` empty). `scripts/validate.sh` was **not** run end to end:
tooling-only ticket, `src/TheST.Machine` untouched (the owner's ruling).

## What the sitting found beside the ticket

- **The piece-size dictionary has a second copy in the harness, and the brief named only one.**
  The brief's trap 3 named the census script's `STRUCT_SIZES`; `CheckMachineVocabulary.cs`
  builds its own `dataSizes` from the declaration text and silently dropped the struct too
  (measured first: `pieces 484, named 52 / 10 751 B`). Fixed in `f037af54`, in the same row the
  ticket moves. A new struct type must be added to both dictionaries.
- **The emitter has no field access into a typed ROM object.** The 17 statements that read the
  cookie's two words now spell the raw absolute address (`a0 = *(u32*)0x00E0A55A;`), and their
  `uses(...)` clauses drop the two pointer names (`_natfeats_inquire()` is `uses(_get_xhdi_nfid)`
  now); `pea(_natfeat_cookie)` in `_fill_cookie_jar` names the struct declaration. That is the
  brief's "record which form the emitter chose": raw address, no cast to a field. Not filed as a
  ticket — the brief accepted either form and the statements compile equal.
- **Two stale figures fixed beside the ticket**: schema 22 (`22-source-pipeline.svg`) still
  carried the pre-#622 artifact sizes (`3 967 055 B · gzip 835 158 B`) and the pre-#622 statement
  count; guide ch1's census line still read 1 283 / 54 171. Both corrected in `ad5561c0`.
- **The unknown-byte difference between the instruments is now 32 bytes, not 28**: the decompile
  census skips five `T`-spelled data records (the three font headers, `_version`, and now the
  NatFeat cookie), each of which `cfg` seeds as a two-byte or four-byte code run. Ch12 states
  the new figure and names the five.

## Traps that turned out real

1. **A new struct type must be added to two dictionaries**: `scripts/census-emutos-unknown.py`
   `STRUCT_SIZES` and `tools/validation-harness/CheckMachineVocabulary.cs` `dataSizes`; without
   it each silently skips the declaration (485 → 484 pieces, 84 230 → 84 218 B from the census;
   the harness row reads `484 / 52 / 10 751`).
2. **The `T` row's old function was 4 bytes of code inside the 12-byte record** — the struct
   absorbs them, so the piece count falls by 2 (two `u32` pieces → one struct) while the extent
   rises by 4 (code 177 918 → 177 914, data 84 226 → 84 230); the named byte total moves +4
   (10 759 − 8 + 12 = 10 763), not −8 or +12.
3. **The brief's `uses(...)` prediction is the statement's spelling, not the declaration's**
   (trap 5): the clause follows the identifiers the statement text carries; once the read spells
   a raw address, the name drops out of `uses(...)` — only `pea(_natfeat_cookie)` still names
   the record.
4. **The brief's expected `unknownBytes` move is +4** (82 962 → 82 966) while `cfg`'s 82 934 is
   unmoved: the `cfg` verb seeds all `T` rows, the v2 decompiler skips `IsDataSymbol`.

## The bar, as it now stands

Stamped `4d4804de` (merge of `ad5561c0`): `cfg` 177 948 / 1 262 / 82 934, 439 ranges, 1 287
functions, reasons 252 / 149 / 38; census 54 519 / 54 169 / 1 282 (tier 1 25 592, tier 2 28 442,
tier 3 485), 177 914 / 84 230 / 82 966, symbols 1 019 / 1 199; pieces 485 / 84 230 = 53 named
(10 763 B) + 432 `d_` views (73 467 B); classes other 297 / 69 450, printable 82 / 3 908, zero
53 / 109, ptr 0; labels 5 298 / 5 310 / 0; artifact `project.json` 3 973 004 B `623711c6…`,
`.gz` 836 701 B `48c9918d…`; `compile --verify` equal: true; `check-reversec` 155,
`check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21,
`check-lowering-table` 17, `check-citations` 15, `check-st-calls` 48; guide row 14 files / 228
tokens / 58 mentions / 0 unresolved; `check-emutos-continuations.py` PASS (143 heads, 2 shared
tails); `census-emutos-unknown.py` PASS; `check-layers.sh` PASS; Debug and Release 0 errors;
`src/TheST.Machine` untouched; `scripts/validate.sh` not run (tooling-only). Counts are as of
`ad5561c0`; this record's own docs commit is the next commit on `main`.

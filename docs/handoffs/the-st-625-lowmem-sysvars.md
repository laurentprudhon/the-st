# #625 — EmuTOS low-memory sysvars: named from `tosvars.ld` (closing state)

> **Executed and closed 2026-12-27 on host `7aecd6e9d21c`.** Branch `625-lowmem-sysvars`,
> worktree `/opt/data/the-st-wt/625-lowmem-sysvars`, base `d83ae00b`; commits `00bb282c` (the
> generator, the table, the emitter, the regenerated artifact), `c9222968` (the check rows),
> `7a8de249` (the design, guide and skill), `867dc94a` (merge of `#623`), `23875aa4` (merge of
> `#624`), then this docs commit. Numbers re-taken on `23875aa4`; `b499ae62` above it moves only
> the `#624` closing brief (`git diff --stat 23875aa4 b499ae62` = 1 docs file). Artifact
> `project.json` **3 959 375 B** sha256
> `3b6e7943d2390757e6fee1def8fafe47270cee868cb2a26158570a90fc17bf7b`; `project.json.gz`
> **832 464 B** sha256
> `a8c3b35ea7c9c2f27b04953b3e2be99816075dc9609d44cb5a644911bfa14353`; `compile --verify`
> `equal: true`; census 54 521 instructions / 54 171 statements / 1 283 functions, 20 enums /
> 393 enumerators. Record: `docs/handoffs/the-st-625-after-lowmem-sysvars.md`. Ticket closed;
> merged on `main` as **`de42e444a66bac04da2ce5eabca1d6ac8e444d24`** (PR #637).

## Next ticket

**No successor brief is owed from this sitting**: the frontier is already briefed on `main` —
the book's chapter briefs (`the-st-564-stitched-maps.md`, `the-st-572-…` … `the-st-575-…`, the
last blocked on #565/#571's precondition) — and the open Reverse-C tickets without briefs
(#634 `PointerScale`'s raster, #620, #616, #612, #597, #595) are filed but not written as
programs. **#636** (`EmuTOS Line-A block: name the 715 lineavars.S statements from the block
base`) is the direct follow-on of this mechanism and carries its own brief-equivalent: the base
rule (`_v_planes` at `0x20C6`), the second table (`parse_lineavars`), and the same witness.

## 1. what the tree hands you

| mechanism | where it lives now (on `23875aa4`) | witness |
|---|---|---|
| the sysvar table from `tosvars.ld` | `scripts/derive-emutos-source.py` `parse_tosvars()` → `EmutosSourceNames.Sysvars` (82 rows: address, name) and `enum TosSysvar` in `VocabularyText`; the symbol without `_`, upper-cased; `0x400` (`sysvars_start`, `_etv_timer`) ambiguous and **left out** so it keeps its raw number | `check-machine-vocabulary` reads `tosvars.ld` back: 83 addresses → 82 names, 0 collisions, `TrySysvar(0x400)` false |
| the address spelling | `Decompiler.TryRewriteSysvarAddresses` (called from `TryRewriteLiterals`, EmuTOS `romData` only): a cast `*(u32*)0x042A` → `*(u32*)RESVECTOR`, `abs_l(0x…)`, `pea(0x…)`, `lea(0x…, aN)`, `jsr`/`jmp`; a value equal to a sysvar address (movem mask `0x040C`, constant `0x0466`) stays a number; kept only through `Parser.ParseSingleStatement` + `LowerMatchesV2` with `ApplyConstants` | `check-reversec` section 13, 5 rows; the width refusal: bare `*(u32*)DSKBUFP` lowers `2838 04C6`, `abs_l(DSKBUFP)` lowers the original `2839 000004C6` |
| the declarations | `TosSysvar` appended after `Trap2Opcode`; the names are constants, never placed objects (the compiler refuses a declaration outside TEXT+DATA) | `check-machine-vocabulary`: 6 EmuTOS enums / 393 enumerators; statements show `d0 = *(u32*)RESVECTOR;`, `sr = *(u32*)RESVALID != RESVALID_MAGIC;`, `d4 = *(u32*)abs_l(DSKBUFP);`, `pea(PROC_LIVES);` |
| the counts | 267 statements changed (the 5 touching `0x0400` stay raw), 69 of the 82 names, 268 references (207 `abs_l`, 59 casts, 2 `pea`); census unmoved | `compile --verify` `equal: true`, `build-emutos-reversec.sh` twice `REBUILD-IDENTICAL` |
| the docs | design §"The TOS low-memory sysvars take their names (#625)"; guide ch11 low memory + ch12 "the low memory variables"; the 13 quoted statements re-taken; schemas 21/22 counts | `check-citations` 15 ok, 0 unresolved |

## 2. residue that is not this ticket's

- **The Line-A block — #636.** 715 statements carry a `lineavars` annotation (714 `lineavars`
  only + 1 also `tosvars.ld`), 126 labels of `bios/lineavars.S`; their addresses are offsets from
  the block base `_v_planes` `0x20C6` (`+0`), not values. A second table with its own rule; the
  ticket's body and the base evidence are in #636.
- **The other low addresses that stay numbers** are not sysvars of either table (e.g. the `$100`
  MFP vector slots are `VEC_*` via the machine vocabulary, `0x8486`/`0x8494` are not named by
  `tosvars.ld`).
- `#623`'s residue (165 `sub_` heads) and `#624`'s (50 positional head parameters) are untouched
  here.

## 3. reading list (for the #636 sitting)

- Issue **#636**; `docs/handoffs/the-st-625-after-lowmem-sysvars.md` (this mechanism's record).
- `roms/emutos-1.4/src/bios/lineavars.S` (labels, `.ds` sizes, the offset comments),
  `roms/emutos-1.4/src/tosvars.ld` (already parsed by `parse_tosvars`).
- `scripts/derive-emutos-source.py` (`parse_tosvars`, `Sysvars`, `TrySysvar`, `VocabularyText`);
  `Decompiler.V2.cs` (`TryRewriteSysvarAddresses`, `TryRewriteLiterals`).
- `tools/validation-harness/CheckMachineVocabulary.cs`, `CheckReverseC.cs` section 13,
  `CheckEmutosReversible.cs` (the pins).
- Traps that were real here: `docs/handoffs/the-st-625-after-lowmem-sysvars.md` §traps —
  regenerate on the merged generator after any sibling landing; the ambiguity rule; the
  annotation-comment false match; the address-position patterns.

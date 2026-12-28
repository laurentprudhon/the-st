# #669 — the contraction (the old spellings refused, `--notation old` retired) — the after-record

**Record written 2026-12-28 by the session that executed #669 at the owner's word ("handle #669
here").** Base `70da69a7` (Merge: the-st-handoffs — fold two profile lessons written during the
sweep). No brief was filed for #669 — the owner picked the decision ticket directly from the
closing state of #597.

**Verdict: met.** The legacy emitter is deleted, `--notation old` is refused by both CLI verbs,
and the old statement spellings fail to compile with named errors at their line. Both shipped
projects and the shipped EmuTOS artifact did not move a byte.

## The contraction's rule, and the scope correction

#669's body listed the §5.5.13 "old spellings" as including the register aliases, cast derefs,
`struct`, `const`/`#define`, `u8 name[n] @ addr = { … };` and `extern`. Measurement of the tree
showed that list conflated the legacy **emitter** with the **v2 syntax**:

- the v2 emitter and the `rename`/`retype` passes themselves use register aliases and cast derefs
  (`d0 = d1l;`, `sr = d1w == d0w;`, `d0 += d0b;`), `struct`, `const`/`#define`, and spelled
  initialisers (the #597 witness `u8 typed_bytes[2] = { 0x6b, 0x4b };` is now a pinned row);
- the equivalence table's intrinsic fallback column is part of the accepted surface and is graded
  by `check-lowering-table` (1 839 rows: every canonical spelling and its fallback lower);
- the legacy emitter had been the *only* producer of a specific set of statement spellings and of
  the `(void)` head; `extern` was an overlay form the v2 migration replaces.

So the contraction landed as **one rule**: the compiler accepts the equivalence table's canonical
v2 spelling and its intrinsic fallback; the legacy emitter's alternatives are refused with
`old spelling … (#669)` at the statement's line. Concretely refused:

| refused | named error points at |
|---|---|
| `void f(void) @ addr` | `()` after the function name (parse error) |
| `extern … @ addr;` | a piece that owns its extent (parse error) |
| `d0w = a;`, `d0l = 1;` (width-suffixed data alias as `=` destination) | bare destination `d0 = …` |
| `d0b += d1b;` (alias destination of a width-carrying `+= -= &= |= ^=`) | bare destination when the value carries the width |
| `*(u16*)a0 = d0w;`, `*(u16*)a0 = 5;` (raw cast lvalue with alias source / untyped literal) | bare register source / typed literal (`5b`, `5w`, `0x…l`) |
| `a0 = a1;`, `a0 += a1;`, `a1 -= a0;` | `movea_l(a1, a0)`, `adda_l(a1, a0)`, `suba_l(a0, a1)` |
| `a0 = d0w;`, `a0 += d0w;` (word-form alias/cast operator on an address register) | `movea_w(…)` / `adda_w(…)` |
| `d0w += a0;` (address register source on a data target) | `add_w`/`add_l` intrinsic |
| `link(a6, -4);`, `unlk(a6);` | `enter_frame`, `leave_frame` |
| `cmpi_b/w/l(c, ea)` | `sr = a <op> b;` |
| `tst_b/w/l(ea)` | `sr = test(ea);` |
| `cmp_b/w/l` against a register or memory | `sr = a == b;` (`cmp_*` stays only for the table's #imm and address-register rows) |
| `cmpa_l(…)`, `cmpa_w(…)` except `cmpa_w(aN, aM)` | `sr = a <op> b;` |
| `bra_s/w`, `b<cc>_s/w` (`bsr_*` stays) | `goto`/`goto.s`, `if (sr.cc) goto`/`goto.s` |
| `db<cc>(…)` | `dbranch(d0w, sr.cc, target)` |
| `s<cc>(…)` | `target = sr.cc;` |

Kept as v2 syntax: register aliases and cast derefs the table uses, `struct`, `const`/`#define`,
spelled initialisers, the table's intrinsic fallbacks (`move_w`, `add_b`, `ori_w`, `movea_w`,
`adda_w`, `bsr_*`, `cmp_*` for its two rows, `cmpa_w(aN, aM)`), sugar calls, and `dN = sr.cc`
(Scc dispatch runs before the raw-alias refusal).

## What changed

- `src/TheST.Emulator/Analysis/ReverseC/Decompiler.V2.cs`: `enum Notation` deleted.
- `src/TheST.Emulator/Analysis/ReverseC/Decompiler.cs`: `BuildProjectOld` deleted (418 lines);
  `Decompile`, `DecompileRom`, `BuildProject` and `RenderStatement` no longer take a notation;
  `romData` in `DecompileRom` is unconditional (`EmutosRomData.Matches`).
- `src/TheST.Emulator/Analysis/Cli.cs`, `Kit.cs`: `ParseNotation` and `--notation` deleted from
  `decompile` and `init`; the usage strings drop it.
- `src/TheST.Emulator/Analysis/ReverseC/Parser.cs`: `(void)` and `extern` are named parse errors.
- `src/TheST.Emulator/Analysis/ReverseC/Lowerer.cs`: the refusals above, `IsRawDataAlias`, and the
  `FailTargetWidth` suggestion no longer suggests an old alias target.
- `tools/validation-harness/CheckEmutosReversible.cs`: plain/symbol/init rows run the default v2
  emitter; the census pins are v2's (54 519 instructions; tier 1 25 794 / tier 2 28 240 / tier 3
  485; 54 169 statements; 1 282 functions; unknown 82 966) and `_main`/`_biostrap` carry their v2
  `uses(...)` heads.
- `tools/validation-harness/CheckReverseC.cs`: every fixture that used old shorthand was rewritten
  to the canonical v2 spelling; section 15 (`ContractionSection`) holds the refusal table above and
  the `extern` refusal; `CliSection` adds the `--notation old` refusals for `decompile` and `init`.
- `design/analysis-toolchain.md` (§5.2, §5.5, §5.5.1, §5.5.10, §5.5.13, §5.5.14, §7.1, §9, §10),
  `roms/emutos-1.4/etos256uk-reversec/README.md`, `scripts/build-emutos-reversec.sh` and the
  living skills (`the-st-analysis-toolchain`, `the-st-disk-analysis`, `the-st-game-revival`) now
  describe the v2-only tree and the contraction.
- `design/reverse-c-notation.md` is unchanged: every row and fallback still lowers.

## The witnesses on the branch

| witness | base `70da69a7` | branch |
|---|---|---|
| Debug `TheST.sln` build | 0 errors | **0 errors** |
| `check-reversec` | 181 `ok` | **185 `ok`** (+section 15, +2 CLI rows, +`extern`) |
| `check-lowering-table` | 17 `ok` | **17 `ok`** (1 839 rows) |
| `check-citations` | 22 `ok` | **22 `ok`** |
| `check-st-calls` | 48 `ok` | **48 `ok`** |
| `check-machine-vocabulary` | 21 `ok` | **21 `ok`** |
| `check-emutos-reversible` | 18 `ok` (legacy plain/symbol/init rows) | **18 `ok`** (36.4 s; v2 plain/symbol/init, census 54 519 / 54 169 / 1 282, artifact sha256 `847167cf…` / gzip `4ee94d80…` unchanged, regeneration byte-identical) |
| `check-emutos-step` | 18 `ok` | **18 `ok`** |
| `scripts/census-emutos-unknown.py` | PASS | **PASS** |
| `scripts/check-emutos-continuations.py` | PASS | **PASS** |
| `scripts/check-layers.sh` | PASS | **PASS** |
| `scripts/build-emutos-reversec.sh` | hashes above | **same two sha256**, `git diff` over `project.json`/`.gz` empty |
| EmuTOS shipped `compile --verify` | `equal: true` | **`equal: true`** |
| Rick Dangerous `body` / `unpacked` / `rickdat` / `rickprg` `compile --verify` | `equal: true` | **all four `equal: true`** |
| `src/TheST.Machine` | — | **untouched** (`git diff --stat 70da69a7 HEAD -- src/TheST.Machine` empty) |

`scripts/validate.sh` was not run end to end (analysis-only change; the targeted reverse-C,
lowering-table, EmuTOS, vocabulary, citation, layers and artifact rebuild rows above stood).

## Findings and traps

1. **The ticket's old-spelling list was broader than the legacy emitter.** The aliases, casts,
   `struct`, `const`/`#define` and spelled initialisers are v2 syntax and are emitted/rewritten by
   the v2 tools; refusing them would break the shipped projects, the #597 witness and the table's
   fallback column. The contraction refuses what the legacy emitter uniquely produced, keeps the v2
   surface, and the design records the correction (§5.5.13).
2. **The table's fallback column is accepted surface.** `check-lowering-table` grades the fallback
   of every tier-1 row; the old emitter often used those intrinsics too (`movea_w(8, a0)`,
   `ori_w(1, ccr)`, `adda_w`, `bsr_s`), so those calls stay accepted. The table is the authority.
3. **Scc runs before the raw-alias refusal.** `d0b = sr.eq` is the canonical Scc spelling; the
   source-alias refusal in `LowerAssign` must stay after the `LowerSccAssign` dispatch.
4. **Declared targets keep alias sources.** The v2 emitter and `retype` produce
   `reg_d1 = d0w;` and `player.x = d1;` (target declares the width, source is a raw alias). The
   source-alias refusal is therefore scoped to a raw cast lvalue (`RDeref`) assignment/op-assign,
   not a declared variable, field or array element.
5. **Do not bulk-replace `(void)` across the harness source.** A global `(void)` → `()` rewrite hit
   the `TrapTable` expectations `long Cconos(void)`, `long Cprnos(void)`, `long Cauxos(void)`
   (C signatures, not notation heads). They were restored; only `void f(void) @` heads changed.
6. **The CLI's two verbs word the option refusal differently.** `decompile` says
   `unknown option '--notation'`; `init` says `unknown init option '--notation'`. Both exit 1.
7. **`check-emutos-reversible`'s plain/symbol/init rows moved to v2.** Their old-notation census
   pins (54 528 / 54 178 / 1 287, tier 1 25 690, unknown 82 934) and `void _main(void)` head
   assertions became the v2 pins; the shipped artifact row was already v2 and is byte-identical.

## What is left

Nothing filed by this session; #669 closes on this record. The #597 ruling and its witness row are
preserved, and the three shipped projects stay on the v2 emitter with all `compile --verify`
`equal: true`.

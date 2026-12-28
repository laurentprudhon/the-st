# #595 — after: the v2 emitter's register-alias locals (`reg_dN @ dN`) landed

> **Executed and closed 2026-12-28** on `origin/main` **`e2772fab`** (the merge of PR **#673**,
> code tree `470c8eca`; parent `c0ad86f7`), host `7aecd6e9d21c`. Ticket **#595**, one sitting,
> tooling-only. Branch `595-register-alias-locals`, worktree
> `/opt/data/the-st-wt/595-register-alias-locals`. This record and the closing brief land in a
> docs merge above `e2772fab`.

**Verdict: met.** The v2 emitter now names single-width data registers: a function in which a
data register is used at exactly one width gains one `u8|u16|u32 reg_dN @ dN;` declaration at
the first mention's statement position and every mention in the function spells the name. On
EmuTOS that is **1 873 declarations in 943 functions** (937 `u16`, 850 `u32`, 86 `u8`; 9 294
mentions named). A register at two widths, a register with an unknown-width mention, and a
register with any mention whose named lowering the compiler refuses stay raw — 3 EmuTOS
single-width pairs are refused (the dynamic bit register of `btst`/`bset`). Instructions
54 519, statements 54 169, functions 1 282 and the 21 enums / 505 enumerators are unmoved;
the tier split moves 25 592/28 442 -> **25 794/28 240** (tier 3 485). The artifact moves to
`project.json` 4 040 055 B sha256
`847167cf73849226bcec42c00e17d3b862cec6847c079626c4a75765d20dfd39`, `.gz` 846 653 B sha256
`4ee94d80d4996605493a120681d4291aa7353f7760a3763eee11198ed61075b1`; two rebuilds are
identical and `compile --verify` is `equal: true`.

## Commits

- **`f41df3cc` — reverse-c: #595 — the v2 emitter names single-width data registers (reg_dN @ dN)**
  (PR #673, merged at `e2772fab`).
  - `Decompiler.V2.cs`: `V2Builder.RegisterNames` and `RegisterName`/`RegisterNameOrBare`;
    `Register`/`Arg`/`PushOperand`, `RegisterArg`, the shift-count/dbranch/dbcc alias sites, and
    `AddrExpr`/`MemoryExpr` through the builder (index mentions); per-run simulation: raw
    statements first, mention-width census (the brief's predicate: suffix, else the listing
    size — `moveq` long, `dbcc`/`swap` word; `push`/`pop` count, a `movem` mask names no
    register), candidate map, each named statement re-lowered (`LowerMatchesV2` /
    `LowerSpanMatchesV2` for sugars), refused mentions isolate and drop the whole register.
  - `Decompiler.cs`: `AddrExpr`/`MemoryExpr` take an optional `V2Builder` so an index mention
    (`lea 0(a1,d0.w),a1`) is renamed when the lowering is the same words; old notation passes
    null.
  - `Lowerer.cs`: `TryEvalValue` checks `env.Bindings` before `env.Symbols` — a register/stack
    binding is not a symbol and the compiler's resolver throws on unknown names (needed for
    sugar arguments naming a register local, e.g. `gemdos_fread_addal(reg_d0, ...)`).
- **`df699f59` — reverse-c: #595 — regenerate the EmuTOS artifact, move its pins, and add the
  register-alias witness rows**: `project.json`/`.gz` regenerated (sizes and shas above),
  `CheckEmutosReversible`'s pins moved, `CheckReverseC` section 14 (7 rows) and the sugar
  argument row, `CheckMachineVocabulary`'s Line-A statements updated to the named spellings.
- **`dafab926` — reverse-c: #595 — docs: the register-alias local rule, the moving pins and the
  guide's re-taken excerpts**: design §5.5.7 (rule and `reg_dN` choice), §9 row, §10 census and
  artifact sentences; README, csproj comment, `schema/22-source-pipeline.svg`; the guide's
  quoted statements re-taken (and the 01 stale `run_00E0004E` excerpt fixed).
- **`5b8d180a` — Merge origin/main into 595-register-alias-locals** (`c0ad86f7`: #597 R1 and
  #576 `excerpt --book` / book-form citation grading).
- **`470c8eca` — reverse-c: #595 — re-take the EmuTOS guide fences in the book form (#576) and
  the merged row counts**: the guide's 15 fences re-taken through `excerpt --book` (12
  head-opened blocks, 3 fragments), `check-machine-vocabulary`'s guide row threshold and fence
  pins, design §9 count 181.
- **`e2772fab` — Merge #595: Reverse C v2 emitter: emit register-alias locals (@ dN) for
  single-width registers** (PR #673).
- **docs (this commit)**: this record; the closing brief `the-st-595-register-alias-locals.md`;
  the skill bullet in `.hermes/skills/the-st-analysis-toolchain/SKILL.md` and the installed
  profile copy.

## Witnesses

| witness | before (branch cut `d7ff4b4a`) | after (`470c8eca` = `e2772fab`) |
|---|---|---|
| register measurement (predicate: comment stripped; own suffix, else listing size) | heads 1 427; pairs 3 374; mentions 27 726; single-width 1 876 (937 word / 853 long / 86 byte) with 9 297 mentions in 944 heads | **1 873 declarations in 943 functions** (937 `u16`, 850 `u32`, 86 `u8`; 9 294 named mentions); 3 refused pairs (`_scsidriv_root_init` d0, `_ROM_UD_PATRN` d3, `_op_draw` d1 — dynamic bit register of `btst`/`bset`) stay raw |
| `check-reversec` | 165 `ok` | **181 `ok`** (+8 section 14/sugar rows; #597 also added 8 by the time of the merge) |
| `check-lowering-table` / `check-citations` | 17 / 15 `ok` | 17 / **22** `ok` (#576's 7 rows) |
| `check-emutos-reversible` / `check-emutos-step` / `check-machine-vocabulary` / `check-st-calls` | 18 / 18 / 21 / 48 `ok` | 18 / 18 / 21 / 48 `ok` |
| `scripts/census-emutos-unknown.py` / `check-emutos-continuations.py` / `check-layers.sh` | PASS / PASS / PASS | PASS / PASS / PASS |
| census | 54 519 instructions (25 592 / 28 442 / 485), 54 169 statements, 1 282 functions, 21 enums / 505 enumerators | same instructions/statements/functions/enums; tier split **25 794 / 28 240 / 485** |
| EmuTOS artifact | `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…` | **4 040 055 B `847167cf73849226bcec42c00e17d3b862cec6847c079626c4a75765d20dfd39`** / **846 653 B `4ee94d80d4996605493a120681d4291aa7353f7760a3763eee11198ed61075b1`**; rebuild twice identical; `compile --verify` `equal: true` |
| EmuTOS worked example (`meminit_cont @ 0x00E00226`) | `a0 += d1l;` and raw `d0` | `u32 reg_d1 @ d1;` then `a0 += reg_d1;`; d0 stays raw (`moveq` + word) |
| guide citations (EmuTOS guide) | 14 files, 228 address tokens, 60 mentions, 0 unresolved (with listings) | 14 files, **90 address tokens**, 60 mentions, **15 code blocks, 3 fragments, 0 unresolved** (book form) |
| the sweep (`check-reversec` §5) | 45 815 swept, 45 815 identical | 45 815 swept, 45 815 identical |
| `src/TheST.Machine` | — | untouched (`git diff --stat origin/main -- src/TheST.Machine` empty) |
| builds | — | Debug and Release, solution and harness project: 0 errors |

**The sharpest proof** is the section 14 fixture pair plus the EmuTOS example: `move.w d0,d1`
and `add.w d1,d0` become `reg_d1 = reg_d0;` / `reg_d0 += reg_d1;` under both declarations, a
word + `moveq` register stays raw (`reg_d1 = d0w; d0 = 1;`), the `moveq`-only register is
`u32 reg_d2 @ d2;`, and the EmuTOS `meminit_cont` excerpt shows the real site (`a0 += reg_d1;`)
with its mixed `d0` raw. **A witness row can go red:** stashing the three ReverseC source files
and rebuilding made 8 rows fail (165 `ok`, `check-reversec FAIL (8 failing)` — the 7 section 14
rows and the sugar argument row); restoring them returned 173 `ok` before the merge and 181
`ok` after it. No bless is owed: tooling-only, no machine boot, artifact regenerated
byte-identically twice. `scripts/validate.sh` was not run end to end (owner's ruling for
tooling-only changes); the affected checks, the EmuTOS scripts, `scripts/check-layers.sh` and
both builds were run.

## Beside the ticket

- **Fixed in `f41df3cc`**: `Lowerer.TryEvalValue` asked `env.Symbols` for a bound
  register/stack variable; the compiler's resolver throws on an unknown name, so a sugar
  argument naming a register local failed with `unknown label or symbol 'reg_d0'`. Bindings are
  now checked first (an absolute binding still answers its address under `allowSymbols`; a
  register/stack binding returns false).
- **Fixed in `f41df3cc`**: `AddrExpr`/`MemoryExpr` take the v2 builder so index mentions are
  renamed when their lowering is the same words; old notation is unchanged.
- **Fixed in `470c8eca` (#576 fallout)**: #576 landed while this branch was in flight and made
  `check-citations` grade every chapter fence in the book form (no listing). The EmuTOS guide's
  15 fences were re-taken with `excerpt --book` (12 head-opened blocks; the 01 two-function
  fence split; the 00 sample line keeps its listing in prose; the 02/04 partial blocks drop
  their head lines to be line-for-line slices). Address tokens fall 228 -> 90 because the
  listings carried tokens; `check-machine-vocabulary`'s guide row now asserts
  `AddressTokens >= 90` and pins `CodeBlocks >= 12` / `CodeFragments >= 3`.
- **Not touched**: `the-st-software` (`b9c0509`), `design/reverse-c-notation.md`
  (generated table unchanged; `check-lowering-table` 17), `scripts/validate.sh`.
- **Residue left as the rule's decision**: a register whose only mention is the dynamic bit
  register of `btst`/`bset` stays raw (the compiler refuses a variable there: `btst needs a
  constant here`); 3 EmuTOS pairs. The other 1 873 single-width pairs are named.

## Traps that turned out to be real

1. **The compiler's `env.Symbols` throws; the decompiler's returns null.** Verification inside
   the emitter passed `gemdos_fread_addal(reg_d0, ...)` because `TryEvalValue` got null, then
   `compile --verify` failed with `unknown label or symbol 'reg_d0'`. Check `env.Bindings`
   before `env.Symbols`; a binding is not a symbol.
2. **A register-alias local in a sugar argument needs the Lowerer fix, not a text rewrite
   alone.** The sugar statement's lowering runs through `ResolveSugarArgument`; rewriting the
   raw alias to the name and only re-parsing is not enough — the lowering must see the binding.
3. **Named lowering is refused for the dynamic bit register of `btst`/`bset`.** The verification
   caught it: `btst(d0l, d1l)` with both named fails `btst needs a constant here`; the rule
   leaves the whole register raw (`btst(d0l, reg_d1);`). The three EmuTOS pairs are
   `_scsidriv_root_init` d0, `_ROM_UD_PATRN` d3 and `_op_draw` d1.
4. **`#576`'s book-form fence check applies to the EmuTOS guide too.** A head-opened fence must
   equal one function's `excerpt --book`; a partial excerpt that keeps the head is not a slice
   (drop the head to make it a fragment); a fragment carrying a listing is unresolved; the
   address-token count falls when listings are removed (228 -> 90), so the machine-vocabulary
   row's old `>= 200` threshold fails — re-cut it with the fence counts pinned.
5. **A stale guide fence can be from an earlier ticket.** The 01-the-machine fence still said
   `run_00E0004E` (renamed `_main_cont` by #622) and missed the `_main` annotation; re-taking
   the excerpt fixed it in the same pass (the book-form conversion made that visible).

## Bar as it now stands

`check-reversec` **181** `ok`, 0 FAIL; `check-lowering-table` 17; `check-citations` 22;
`check-emutos-reversible` 18; `check-emutos-step` 18; `check-machine-vocabulary` 21;
`check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS;
`scripts/check-emutos-continuations.py` PASS; `scripts/check-layers.sh` PASS; Debug and Release
solution and harness 0 errors; `src/TheST.Machine` untouched; EmuTOS artifact `project.json`
4 040 055 B `847167cf…` / `.gz` 846 653 B `4ee94d80…`, two rebuilds identical, `compile
--verify` `equal: true`; `scripts/validate.sh` not run end to end (tooling-only).

## Files

- `src/TheST.Emulator/Analysis/ReverseC/Decompiler.V2.cs`, `Decompiler.cs`, `Lowerer.cs`
- `tools/validation-harness/CheckReverseC.cs` (section 14 + sugar row),
  `CheckEmutosReversible.cs`, `CheckMachineVocabulary.cs`
- `roms/emutos-1.4/etos256uk-reversec/project.json`, `project.json.gz`, `README.md`,
  `guide/*.md`, `guide/schemas/22-source-pipeline.svg`
- `design/analysis-toolchain.md` (§5.5.7, §9, §10)
- `src/TheST.Emulator/TheST.Emulator.csproj`
- `.hermes/skills/the-st-analysis-toolchain/SKILL.md` (and the installed profile copy)
- this record and `docs/handoffs/the-st-595-register-alias-locals.md` (closing state)

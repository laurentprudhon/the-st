# #595 — closing state: the v2 emitter names single-width data registers (`reg_dN @ dN`)

> **Executed and closed 2026-12-28** on `origin/main` **`e2772fab`** (the merge of PR **#673**,
> code tree `470c8eca`; parent `c0ad86f7`), host `7aecd6e9d21c`. Every count below was re-taken
> on `e2772fab`/`470c8eca` (same tree). This file was the brief and is now the closing state;
> the record is `the-st-595-after-register-alias-locals.md`, and both land in a docs merge above
> `e2772fab`. **#595 is done.**

**In one paragraph.** The v2 emitter declares a register-alias local in a function where a
data register is used at exactly one width: one `u8|u16|u32 reg_dN @ dN;` at the first mention's
statement position, and every mention in the function spells the name. The width predicate is the
brief's: a mention's own suffix (`dNb`/`dNw`/`dNl`), else the listing instruction's size (`moveq`
long, `dbcc`/`swap` word); `push`/`pop` count at their alias width, a `movem` register list is a
literal mask and names no register; a bare mention in an instruction with no size is unknown.
Every named statement is re-lowered through `Lowerer` and must reproduce the words (sugars over
their span); a refused mention drops the whole register (no partial rename). On EmuTOS: **1 873
declarations in 943 functions** (937 `u16`, 850 `u32`, 86 `u8`; 9 294 mentions named); **3
single-width pairs stay raw** — the dynamic bit register of `btst`/`bset` (`_scsidriv_root_init`
d0, `_ROM_UD_PATRN` d3, `_op_draw` d1) — because the compiler refuses a variable there (`btst
needs a constant here`). Instructions 54 519, statements 54 169, functions 1 282 and the 21
enums / 505 enumerators are unmoved; the tier split moved 25 592/28 442 -> **25 794/28 240**
(tier 3 485). The artifact moved to `project.json` 4 040 055 B sha256
`847167cf73849226bcec42c00e17d3b862cec6847c079626c4a75765d20dfd39`, `.gz` 846 653 B sha256
`4ee94d80d4996605493a120681d4291aa7353f7760a3763eee11198ed61075b1`; two rebuilds are identical
and `compile --verify` is `equal: true`. The guide fences were re-taken in the book form after
`#576` landed mid-branch, and `#597`'s 8 rows merged too.

## Next ticket

**#567 — map overlays: enemies and items, then collision masks with per-type checkboxes.** It is
**A2** of `docs/handoffs/the-st-567-577-closing-the-map.md` (on `main` since `d7ff4b4a`); #576 (A1)
is closed (book excerpts in v2, `--book`/`--lines`, `check-citations` grades the fences), and the
next sitting in that batch is #567, then **#577** (the closing sweep, A3, until #567 lands and the
map #549 closes). The #595 mechanism leaves the map batch one fact smaller: any `excerpt --book`
the book re-takes on the-st-software projects uses the unchanged v2 statements — the-st-software's
four projects were not regenerated (hand-named after decompile); only the EmuTOS guide fences and
artifact moved here. The `the-st-software` clone (`b9c0509`) is untouched.

Docs-only parallel alternative: **#475** (this repo's `book/`: 5 stale bus sentences, docs-only,
no gate). **#669** is a decision ticket for the owner's schedule (the §5.5.13 contraction), not a
sitting until he rules; **#441** is an unscheduled candidate. The owner picks.

## 1. what the tree hands you (re-taken on `e2772fab` / `470c8eca`)

| bullet | the tree today |
|---|---|
| the emitter rule | `Decompiler.V2.cs` `V2Builder.RegisterNames` + `RegisterName`/`RegisterNameOrBare`; `Reg`/`Arg`/`PushOperand`, `RegisterArg`, the shift-count/dbranch/dbcc alias sites route through it; `AddrExpr`/`MemoryExpr` take an optional `V2Builder` so index mentions rename when their lowering is the same words. `BuildProjectV2` renders the raw statements first, measures mention widths per register (suffix else listing size), then simulates the named map: every named statement is re-lowered (`LowerMatchesV2`; sugars rewrite the aliases and lower over their span, `LowerSpanMatchesV2`); a refused mention isolates and drops the whole register; the final choices are emitted with the merged `localDecls` (`reg_dN @ dN` at `firstPos`, `DeclareLocal` before the statement) |
| the name and the decisions | `u8|u16|u32 reg_dN @ dN;` (unsigned; a register has no offset, beside the stack slots' `local_<offset>`); checked against `usedNames`, `useableNames`, labels, machine register names, source/stack/parameter names and constants (`SafeRegisterName`). `push`/`pop` mentions count at their alias width (a push/pop-only register is `u32` and named, `push(reg_d2); pop(reg_d2);`); a `movem` register list is a literal mask and names no register; a register at two widths, an unknown-width mention, or a refused named lowering stays raw. The choice is recorded in design §5.5.7 and the guide's notation chapter |
| `Lowerer.TryEvalValue` | checks `env.Bindings` before `env.Symbols` — a register/stack binding is not a symbol and the compiler's resolver throws on an unknown name (needed for sugar arguments naming a register local, e.g. `gemdos_fread_addal(reg_d0, ...)`); an absolute binding still answers its address under `allowSymbols` |
| the EmuTOS register census | 1 873 declarations in 943 functions: 937 `u16`, 850 `u32`, 86 `u8`; 9 294 mentions named. 3 single-width pairs stay raw (dynamic bit register of `btst`/`bset`: `_scsidriv_root_init` d0, `_ROM_UD_PATRN` d3, `_op_draw` d1). `meminit_cont @ 0x00E00226` reads `u32 reg_d1 @ d1;` then `a0 += reg_d1;`, its `moveq`+word d0 raw (`d0 = 0;`) |
| the EmuTOS census and artifact | 54 519 instructions (tier 1 **25 794**, tier 2 **28 240**, tier 3 485), 54 169 statements, 1 282 functions, 21 enums / 505 enumerators; data 84 230, code 177 914, unknown 82 966; `project.json` **4 040 055 B** sha256 `847167cf73849226bcec42c00e17d3b862cec6847c079626c4a75765d20dfd39`, `.gz` **846 653 B** sha256 `4ee94d80d4996605493a120681d4291aa7353f7760a3763eee11198ed61075b1`; `scripts/build-emutos-reversec.sh` twice identical; `compile --verify` `equal: true` |
| the guide (book form) | the EmuTOS guide's 15 fences are `excerpt --book` output (12 head-opened blocks + 3 fragments: the 00 sample line with its listing in prose, and the 02/04 partial blocks without their heads so they are slices); `check-citations` on the guide: 14 files, 90 address tokens, 60 mentions, 15 code blocks, 3 code fragments, 0 unresolved (the address-token count fell 228 -> 90 when the listings came out). `CheckMachineVocabulary`'s guide row asserts `AddressTokens >= 90`, `CodeBlocks >= 12`, `CodeFragments >= 3` |
| the bar | `check-reversec` **181** `ok` (165 at the cut + #597's 8 + #595's 8), `check-lowering-table` 17, `check-citations` 22, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; Debug and Release solution+harness 0 errors; `src/TheST.Machine` untouched (`git diff --stat origin/main -- src/TheST.Machine` empty); `scripts/validate.sh` not run end to end (tooling-only) |

**The proof a row can go red:** stashing the three ReverseC source files and rebuilding made 8
rows fail (`check-reversec` 165 `ok`, 8 failing — the 7 section 14 rows and the sugar argument
row); restoring them returned 173 `ok` before the merge and 181 `ok` after it. The sweep's 45 815
identical re-renders are unchanged.

## 2. residue (not #595's)

- **#567** — `the-st-567-577-closing-the-map.md` A2: map overlays (enemies and items, then
  collision masks with per-type checkboxes); takeable, unassigned.
- **#577** — A3 of the same brief: the closing sweep (skills, process, next-book checklist, map
  #549); blocked until #567 lands (and #576 is closed).
- **#475** — `book/` 5 stale bus sentences, docs-only, no gate; parallel alternative.
- **#669** — whether to schedule the §5.5.13 contraction (old spellings refused, `--notation old`
  retired); the owner's decision, not a sitting until he rules.
- **#441** — candidate: the reversible assembly project; not scheduled.
- **Not regenerated**: `the-st-software` (`b9c0509`) — its four Rick Dangerous projects are
  hand-named after decompile and were not touched by #595; the EmuTOS guide fences were re-taken
  in the-st here (book form) and `the-st-software`'s 14 book fences were #576's own landing.

## 3. reading list

- Issue **#595**, PR **#673** (merge `e2772fab`, code tree `470c8eca`); the record
  `the-st-595-after-register-alias-locals.md`; the map batch brief
  `the-st-567-577-closing-the-map.md` (#567, #577); ticket **#669**.
- `design/analysis-toolchain.md` §5.5.7 (register-alias locals), §9's check rows, §10's census
  and artifact paragraphs.
- `src/TheST.Emulator/Analysis/ReverseC/Decompiler.V2.cs` (`V2Builder.RegisterNames`,
  `RegisterName`/`RegisterNameOrBare`, `ChooseAt`, `Simulate`, `BuildDeclarations`,
  `LowerSpanMatchesV2`, `V2ListingWidth`, `RewriteRegisterAliases`); `Decompiler.cs`
  (`AddrExpr`/`MemoryExpr` optional `V2Builder`); `Lowerer.cs` `TryEvalValue`.
- `tools/validation-harness/CheckReverseC.cs` section 14 (7 rows) and the sugar argument row;
  `CheckEmutosReversible.cs` pins; `CheckMachineVocabulary.cs` Line-A statements and guide row;
  `scripts/build-emutos-reversec.sh`; `roms/emutos-1.4/etos256uk-reversec/README.md`; the EmuTOS
  guide chapters.
- `.hermes/skills/the-st-analysis-toolchain/SKILL.md` (and the installed profile copy): the
  register-alias local bullet and the `TryEvalValue` / book-form traps.

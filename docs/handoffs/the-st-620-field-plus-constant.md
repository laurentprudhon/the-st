# #620 — a struct field plus a constant in an address term (the low byte of a word field)

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`; every number below was
> re-taken on `origin/main` `4d4804de` (the merge of #654's PR #655; this file lands above it with
> #654's record and closing brief). Ticket **#620** is open, filed from the N4 naming pass (`#560`);
> its body carries the measurement. The `the-st-software` tree referenced below is at `e691da0` (its
> own `origin/main`). #654 and the EmuTOS sixth pass are already in.

## Next ticket

**#620 — the address-term grammar has no "field plus a constant" form.** `*(u8*)0x0003C341` (the low
byte of `Entity.y`) stands at six statements in `player_update_handler` because the v2 notation
accepts a struct field as an address (`*(u8*)entity_array[1].y_fraction`) and a symbol plus a
constant (`*(u16*)(score_digits + 2)`) but refuses the two together:
`d4 = *(u8*)(entity_array[1].y + 1);` → `statements.c:3296: unsupported term in an address
expression`. Re-proved on `4d4804de` (see §0).

## 0. the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-620; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 620-field-plus-constant /opt/data/the-st-wt/620-field-plus-constant origin/main
cd /opt/data/the-st-wt/620-field-plus-constant
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/fetch-m68000-microcode.sh | tail -1     # pin 26f21525 … -> research/vendor/m68000 (none of the readings below reads it)
dotnet build TheST.sln -c Debug -v q -nologo | tail -3          # Build succeeded.
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo | tail -2  # 0 Error(s)
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI="$PWD/tools/analysis-cli/bin/Debug/net11.0/analysis-cli"
for c in check-reversec check-lowering-table check-citations; do
    printf '%-22s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ' || true)"
done                                                       # 155 / 17 / 15 ok
# the premise, on a scratch copy of the the-st-software body project:
rm -rf "$TMPDIR/body" && cp -a /opt/data/the-st-software/revivals/rick-dangerous/project/body "$TMPDIR/body"
cd "$TMPDIR/body" && ANALYSIS_CLI="$CLI" ./verify | grep -o '"equal":[a-z]*'   # "equal":true
# change line 3296 `d4 = *(u8*)0x0003C341;` to `d4 = *(u8*)(entity_array[1].y + 1);`
# and re-run: ./verify exits 1 with
#   statements.c:3296: unsupported term in an address expression
```

The scratch copy is never committed; the `the-st-software` clone is only read (`cp -a`).

## 1. what the tree hands you (readings on `4d4804de` / `the-st-software` `e691da0`)

| bullet | the tree today |
|---|---|
| the six sites | `/opt/data/the-st-software/revivals/rick-dangerous/project/body/src/statements.c` lines 3296, 3299, 3336, 3339, 3346, 3349 — `d4 = *(u8*)0x0003C341;` ×3 (0x0003DDDA, 0x0003DE7A, 0x0003DEAC) and `*(u8*)0x0003C341 = d4;` ×3 (0x0003DDE8, 0x0003DE88, 0x0003DEBA): the ladder snap `(y & 0xF8) | 3` / `| 5` in `player_update_handler` |
| the address | `0x0003C341` = the low byte of `entity_array[1].y` (`entity_array` at `0x0003C2EE`, 76-byte stride, `Entity.y` at `+0x06` → the word at `0x0003C340`) |
| the words | read `18 39 00 03 C3 41` (`move.b $0003C341,d4`, abs.l), write `13 C4 00 03 C3 41` (`move.b d4,$0003C341`) — from the body project's own `manifest.original.image` (base `0x0000CB04` = 51 972, index `address − loadBase`) |
| the refusal | `d4 = *(u8*)(entity_array[1].y + 1);` → `{"ok":false,"verb":"compile","verify":true,"error":"statements.c:3296: unsupported term in an address expression"}` on `4d4804de`; the unmodified copy is `equal: true` |
| the grammar | `Lowerer.cs` `ResolveAddress(RExpr expr, LowerEnv env, int wordOffset)` (line ~2008): an `RMember`/`RArrow` at the top of the expression goes to `ResolveFieldOperand`, an `RIndex` to `ResolveIndexedOperand`; a `+`/`-` sum is flattened by `FlattenSum` and its terms accept only an `RIdent` binding (address-register base, data-register index, absolute constant), an `an` name, an index token, a `pc` term, or a value via `TryEvalValue` — anything else hits `Fail(env, "unsupported term in an address expression")` at ~2221. A member inside the sum is neither a binding nor a value, so it fails there |
| what already compiles equal | `lea(entity_array[1].type, a0)` and `*(u8*)entity_array[1].y_fraction` (`ResolveFieldOperand` at the top), `*(u16*)(score_digits + 2)` (`TryEvalValue` on an absolute symbol + constant), `*(u8*)((u8*)entity_array + 0x53)` (the flat fallback — 0x3C2EE + 0x4C + 6 + 1 = 0x3C341) |
| the fixture home | `tools/validation-harness/CheckReverseC.cs` section 12 (the v2 declaration/function syntax): the struct-array address fixtures around line 2140 and the struct retype/field fixtures around 2495-2560; `check-reversec` is 155 `ok` today |
| the bar | `check-reversec` 155, `check-lowering-table` 17, `check-citations` 15; `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48, `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; `src/TheST.Machine` untouched (tooling-only, `scripts/validate.sh` not run end to end) |

## 2. the asks

1. **The address-term grammar (`Lowerer.ResolveAddress` / `FlattenSum` terms).** Accept a member
   (or an element's member, or an element) plus a small constant displacement as an address term:
   resolve the member/element term to its own base and offset (the same `ResolveFieldOperand` /
   `ResolveIndexedOperand` the top-level path uses — reuse them, do not write a second resolver),
   then add the constant. The result lowers to the addressing mode the flat form uses: abs.l for an
   absolute base (`0x0003C341` → `18 39 00 03 C3 41`), the register-relative mode (d16(An)) when
   the base is a register — take the words from the compiler's own encoding (the lowering is
   verified through `LowerMatchesV2`, never by an emitter-only switch).
2. **State and pin the refusals**: a displacement that does not fit the mode (d16), a member on a
   non-address expression, a field of a struct with no size — each keeps a named refusal, and a
   negative displacement is either accepted with the same proof or refused by name. Record which
   width the parser assigns the constant (it is a byte offset).
3. **Witness rows in `check-reversec` section 12**: a literal fixture over a placed struct with a
   word field and a byte view at `+1` — a read (`18 39 00 03 C3 41` style, absolute) and a write,
   `compile --verify` equal; and the register-relative form if the grammar accepts one. Prove the
   row can go red: revert the grammar change in the worktree and watch the row fail, then restore.
   Keep an emitter row only if the emitter changes (the ticket says it need not: the pass wrote the
   flat literal by hand).
4. **The six sites in `the-st-software`** (`revivals/rick-dangerous/project/body/src/statements.c`,
   lines 3296…3349) rewritten from `*(u8*)0x0003C341` to `*(u8*)(entity_array[1].y + 1)` with
   `./verify` `equal: true` — a **second repo** landing: `cd /opt/data/the-st-software`, `git fetch`,
   rebase onto its `origin/main`, apply, re-verify, quote the post-rebase sha. Land it as its own
   PR there (follows the-st-software's convention: a branch off `origin/main`, `./verify` per
   project); if the `the-st` PR must land first, keep the sites row in this repo's record until the
   `the-st-software` commit exists, then name its sha.
5. `check-reversec`, `check-lowering-table`, `check-citations`, `check-emutos-reversible`,
   `check-emutos-step`, `check-machine-vocabulary`, `check-st-calls`,
   `scripts/check-emutos-continuations.py`, `scripts/census-emutos-unknown.py`,
   `scripts/check-layers.sh` green; Debug and Release build 0 errors; `src/TheST.Machine` untouched;
   the EmuTOS artifact unmoved (`git diff --exit-code roms/emutos-1.4/etos256uk-reversec`) — this is
   a compiler change, not an emitter change, so the shipped projects must re-verify unchanged.

## 3. the bar (on `4d4804de`, before the change)

| witness | expected |
|---|---|
| `check-reversec` / `check-lowering-table` / `check-citations` | 155 / 17 / 15 `ok` (155 → 155 + the new rows) |
| `check-emutos-reversible` / `check-emutos-step` / `check-machine-vocabulary` / `check-st-calls` | 18 / 18 / 21 / 48 `ok` |
| EmuTOS artifact | `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`; `compile --verify` `equal: true`; `git diff --exit-code roms/emutos-1.4/etos256uk-reversec` empty |
| `scripts/census-emutos-unknown.py` / `check-emutos-continuations.py` / `check-layers.sh` | PASS / PASS / PASS |
| the body project (`the-st-software`) | `./verify` `equal: true` before and after the six-site rewrite |

## 4. traps

1. **The two top-level resolvers are the ones to reuse**: `ResolveFieldOperand` and
   `ResolveIndexedOperand` already know a struct's field offset (and the `sizeof`-vs-placement
   stride rule of #557/#606 — an element fold is by `sizeof`); a new offset computation in
   `FlattenSum`'s loop would get the stride wrong. Resolve the term to an address, then add.
2. **`FlattenSum` distributes over the whole sum** — verify a three-term form
   (`base + member + constant`, `pc + …`) keeps its existing refusals ("one base register", "one
   index register", "pc may appear once"); the loop's ordering rules are what keeps
   `a0 + d4 + 4` unambiguous.
3. **A displacement is not a new operand**: the original instruction's words are the proof — the
   flat form and the field form must lower to the *same bytes* (`18 39 00 03 C3 41` for the read,
   `13 C4 00 03 C3 41` for the write), not to a `lea` + separate move.
4. **The body project's `Entity` has a 76-byte stride** (`0x4C`): `entity_array[1].y + 1` is
   0x3C2EE + 0x4C + 6 + 1 = 0x3C341 — recompute when the struct moves; a brief that quotes the
   address without the arithmetic reads like a magic constant.
5. **`the-st-software` is a second clone** with its own `origin/main`: fetch and rebase there
   before committing (a sibling landing can move the C text under you — re-run `./verify` on the
   rebased tree and quote the post-rebase sha).
6. **The emitter is out of scope**: `decompile` output must not change (the artifact diff is
   empty). If a grammar change makes the emitter emit field-plus-constant forms, that is a
   different ticket.

## 5. reading list

- Ticket **#620** (its body is the measurement); `docs/handoffs/the-st-560-after-naming-pass-n4.md`
  (the pass that found it); `the-st-654-after-natfeat-cookie.md` (the record above this brief).
- `src/TheST.Emulator/Analysis/ReverseC/Lowerer.cs`: `ResolveAddress` (~2008), `FlattenSum`,
  `ResolveFieldOperand`, `ResolveIndexedOperand`, `TryEvalValue`; `Parser.cs` (the expression
  grammar if a spelling is added).
- `tools/validation-harness/CheckReverseC.cs` section 12 (the struct-array address fixtures).
- `the-st-software/revivals/rick-dangerous/project/body/src/statements.c` lines 3296–3349 and its
  `decl/declarations.c` `struct Entity`; the body project's `project.json` (`manifest.original.image`).
- The N4 pass's residue list (#620, #597, #612, #616) and `the-st-analysis-toolchain` (the
  reversible-C lowering contract and the harness fixture rules).

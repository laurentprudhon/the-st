# #612 — a data symbol as an operand value: pointer store, cmpa bound, lea destination

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`; every number below was
> re-taken on `origin/main` `2c329aba` (the merge of #620's PR #656; this file lands above it with
> #620's record, closing brief and this brief). Ticket **#612** is open, filed from the N2 naming pass
> (`#558`), part of `#549`; its body carries the filing-day measurement. The `the-st-software` tree
> referenced below is at `1371f3ce` (its own `origin/main`, the #620 body rewrite). #620 is done.

## Next ticket

**#612 — three spellings that name a declared object in a value or address position.** The v2
notation spells a placed object's address in a memory operand, but not as an immediate value or a
`lea` destination; one of the three forms compiles to the *wrong instruction* and only the round trip
reports it:

- `map_tiles_ptr = tiles_level_a;` → `statements.c:1528: array 'tiles_level_a' needs an index` (and
  `(u32)tiles_level_a` refuses the same); the four literal stores stand at lines 1528, 1529, 1532,
  1533;
- `sr = a1 >= entity_array[9].type;` → **compiles, lowers wrong**: `round trip differs: image at
  0003B242 (line 1290): expected B3FC 0003 C59A, actual B2F9 0003 C59A` (memory compare instead of
  `cmpa.l #imm`); `sr = a1 >= entity_array[9];` → `element type 'struct Entity' is 76 bytes — not a
  byte, word or long`;
- `lea(screen_row + 0x500, screen_row);` → `statements.c:1821: lea needs an address register (a0..a6
  or sp)`.

Re-proved on `2c329aba` (see §0). The ticket leaves the spelling of each form to the sitting; choose
one, state the rule, and prove it with the exact words.

## 0. the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-612; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 612-data-symbol-operand /opt/data/the-st-wt/612-data-symbol-operand origin/main
cd /opt/data/the-st-wt/612-data-symbol-operand
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/fetch-m68000-microcode.sh | tail -1     # pin 26f21525 … -> research/vendor/m68000 (none of the readings below reads it)
dotnet build TheST.sln -c Debug -v q -nologo | tail -3          # Build succeeded.
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo | tail -2  # 0 Error(s)
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI="$PWD/tools/analysis-cli/bin/Debug/net11.0/analysis-cli"
for c in check-reversec check-lowering-table check-citations; do
    printf '%-22s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ' || true)"
done                                                       # 156 / 17 / 15 ok
# the premises, on a scratch copy of the the-st-software body project (1371f3ce):
rm -rf "$TMPDIR/body" && cp -a /opt/data/the-st-software/revivals/rick-dangerous/project/body "$TMPDIR/body"
cd "$TMPDIR/body" && ANALYSIS_CLI="$CLI" ./verify | grep -o '"equal":[a-z]*' | head -1   # "equal":true
# edit one statement at a time and re-run ANALYSIS_CLI="$CLI" ./verify:
#   line 1528  map_tiles_ptr = 0x0000EC0Al;   -> map_tiles_ptr = tiles_level_a;
#              statements.c:1528: array 'tiles_level_a' needs an index
#   line 1528  ...                            -> map_tiles_ptr = (u32)tiles_level_a;
#              statements.c:1528: array 'tiles_level_a' needs an index
#   line 1290  sr = a1 >= 0x0003C59Al;        -> sr = a1 >= entity_array[9].type;
#              round trip differs: image at 0003B242 (line 1290): expected B3FC 0003 C59A, actual B2F9 0003 C59A
#   line 1290  ...                            -> sr = a1 >= entity_array[9];
#              statements.c:1290: element type 'struct Entity' is 76 bytes — not a byte, word or long
#   line 1821  lea(a1 + 0x0500, a1);          -> lea(screen_row + 0x500, screen_row);
#              statements.c:1821: lea needs an address register (a0..a6 or sp)
```

The scratch copy is never committed; the `the-st-software` clone is only read (`cp -a`).

## 1. what the tree hands you (readings on `2c329aba` / `the-st-software` `1371f3ce`)

| bullet | the tree today |
|---|---|
| the body project | `revivals/rick-dangerous/project/body`: manifest `kind: rom`, `loadBase` 0x0000CB04 (51 972), `original.image` 226 120 B — no relocation slots, so an address immediate is stored absolute; `./verify` `equal: true` |
| the four pointer stores | `level_setup` (`@ 0x0003B5AE`) statements.c 1528, 1529, 1532, 1533: `map_tiles_ptr = 0x0000EC0Al;` (0x3B5B6), `tile_mask_ptr = 0x0003BB0Al;` (0x3B5C0), `map_tiles_ptr = 0x00010C0Al;` (0x3B5CE), `tile_mask_ptr = 0x0003BC0Al;` (0x3B5D8); the words are `23FC` + imm.l + abs.l (`23 FC 00 00 EC 0A 00 03 B1 BC` …). The targets are declared: `map_tiles_ptr @ 0x0003B1BC`, `tile_mask_ptr @ 0x0003B1C0` (declarations.c 423–424); the symbols are `struct Tile tiles_level_a[256] @ 0x0000EC0A`, `tiles_level_b[256] @ 0x00010C0A`, `u8 tile_collision_masks[256] @ 0x0003BB0A`, `tile_collision_masks_b[256] @ 0x0003BC0A` (226–227, 432–433) |
| the four cmpa bounds | `sr = a1 >= 0x0003C59Al;` (0x3B242, `spawn_object` line 1290), `sr = a1 >= 0x0003C67El;` (0x3B25C, line 1299), `sr = a3 == 0x0003C67El;` (0x3B2FA, line 1345), `sr = a1 == 0x0003C59Al;` (0x3F500, `entity_overlap_test` `@ 0x0003F49C` line 5026); the words are `B3FC 0003 C59A` (`cmpa.l #$0003C59A,a1`) / `B3FC 0003 C67E` / `B7FC 0003 C67E` (`cmpa.l #$0003C67E,a3`). `entity_array` is `struct Entity[until 0xFFFFw] @ 0x0003C2EE`, 76-byte stride, so `entity_array[9]` = 0x3C59A and `[12]` = 0x3C67E |
| the lea destination | `lea(a1 + 0x0500, a1);` at 0x3B9B0 (line 1821, `draw_tilemap` `@ 0x0003B978`: `u8* screen_row @ a1` is the bound pointer); the word is `43E9 0500` (`lea 1280(a1),a1`). The same instruction at 0x3D304 (line 2922, `level_briefing` `@ 0x0003D1E0`) has no binding on a1, so it stays raw |
| the refusals on `2c329aba` | `map_tiles_ptr = tiles_level_a;` and `(u32)tiles_level_a` → `array 'tiles_level_a' needs an index` (the body's filing-day message was `'tiles_level_a' is not a register, a constant or a non-constant expression` — stale); `sr = a1 >= entity_array[9];` → `element type 'struct Entity' is 76 bytes — not a byte, word or long`; `lea(screen_row + 0x500, screen_row);` → `lea needs an address register (a0..a6 or sp)`; `sr = a1 >= entity_array[9].type;` compiles to `B2F9` and the round trip reports the mismatch |
| what already compiles equal | `a3 = screen_row;` (pointer copy, `movea.l a1,a3`), `lea(entity_array[9], a1);` (a placed struct array element as a lea source), `lea(tilemap_buffer[256], a0);` (placed array element), `sr = a1 >= 0x0003C59Al;` (typed long literal) |
| the grammar | `Lowerer.ResolveAddress`'s sum loop (line 2122) accepts a member/element plus a constant since #620 (`ResolveFieldOperand`/`ResolveIndexedOperand` + `AddOffset`); a value position goes through `ResolveOperand`, whose `RIdent` path refuses an array binding (`array '…' needs an index`) before `TryEvalValue(expr, env, false, …)` (symbols off); the compare path (`LowerCompare`, line 2899) and `lea` (line 4104) are the two call sites to read (`AddressRegisterArgument` at 3902 refuses a non-register destination; `ConstArgument` at 3892 refuses a non-constant) |
| the fixture home | `tools/validation-harness/CheckReverseC.cs` section 12 (the v2 declaration/function syntax, the struct-array fixtures and the refusal list); `check-reversec` is 156 `ok` today |
| the rest of the bar | `check-lowering-table` 17, `check-citations` 15, `check-emutos-reversible` 18, `check-emutos-step` 18, `check-machine-vocabulary` 21, `check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS, `scripts/check-emutos-continuations.py` PASS, `scripts/check-layers.sh` PASS; EmuTOS artifact `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`; `src/TheST.Machine` untouched (tooling-only, `scripts/validate.sh` not run end to end) |

## 2. the asks

1. **A declared object's address as an immediate value** (form 1). Pick the spelling and lower it to
   the original instruction: `map_tiles_ptr = tiles_level_a;` → `move.l #$0000EC0A,$0003B1BC`
   (`23FC` + imm.l + abs.l). An array/struct/scalar binding's address is its `Place.Address` (or
   `Binding`'s absolute address); the manifest's relocation slots decide whether an immediate
   longword is stored relocated (for the body, `kind: rom` has no slots — stored absolute). Refuse by
   name a value that is not an address (a register binding, a stack slot).
2. **A symbol in a `cmpa` bound** (form 2). `sr = a1 >= entity_array[9].type;` must either lower to
   `cmpa.l #$0003C59A,a1` (`B3FC 0003 C59A`) or be refused by name — it must not silently lower to a
   memory compare (`B2F9`). State the rule: a symbol whose address is a constant is an immediate when
   it names an address (as `0x0003C59Al` already does), or a member/element spelling is refused as a
   value. Pin the chosen reading with its words.
3. **A bound pointer as a `lea` destination** (form 3). `lea(screen_row + 0x500, screen_row);`: either
   accept a binding at an address register as naming that register (the same register the address
   uses), or refuse by name and keep `lea(addr, aN)`'s rule. Reuse the address term of #620
   (`ResolveAddress` already folds `a1 + 0x500`; the only gap is the destination argument).
4. **Witness rows in `check-reversec` section 12**: one row per form, with the hand-encoded words
   (`23FC …`, `B3FC 0003 C59A`, `43E9 0500`), `compile --verify` equal; the wrong-lowering row must
   assert the exact words so `B2F9` fails it. Prove each row can go red (revert the grammar change,
   watch the row fail, restore). No emitter change is asked for; the decompiler's own spelling stays.
5. **The body sites** in `the-st-software` (`revivals/rick-dangerous/project/body/src/statements.c`,
   lines 1283–1299, 1345, 1528–1533, 1821, 5026 where the rule accepts the spelling (line 2922's `lea` has no bound destination) rewritten
   with `./verify` `equal: true` — a **second repo** landing: `cd /opt/data/the-st-software`,
   `git fetch`, rebase onto its `origin/main`, apply, re-verify, quote the post-rebase sha; land it
   as its own PR there (a branch off `origin/main`, `./verify` per project). If no spelling lands for
   a form, say so and leave that site with its literal.
6. `check-reversec`, `check-lowering-table`, `check-citations`, `check-emutos-reversible`,
   `check-emutos-step`, `check-machine-vocabulary`, `check-st-calls`,
   `scripts/check-emutos-continuations.py`, `scripts/census-emutos-unknown.py`,
   `scripts/check-layers.sh` green; Debug and Release build 0 errors; `src/TheST.Machine` untouched;
   the EmuTOS artifact unmoved (`git diff --exit-code roms/emutos-1.4/etos256uk-reversec`).

## 3. the bar (on `2c329aba`, before the change)

| witness | expected |
|---|---|
| `check-reversec` / `check-lowering-table` / `check-citations` | 156 / 17 / 15 `ok` (156 → 156 + the new rows) |
| `check-emutos-reversible` / `check-emutos-step` / `check-machine-vocabulary` / `check-st-calls` | 18 / 18 / 21 / 48 `ok` |
| EmuTOS artifact | `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`; `compile --verify` `equal: true`; `git diff --exit-code roms/emutos-1.4/etos256uk-reversec` empty |
| `scripts/census-emutos-unknown.py` / `check-emutos-continuations.py` / `check-layers.sh` | PASS / PASS / PASS |
| the body project (`the-st-software`, `1371f3ce`) | `./verify` `equal: true` before and after the site rewrites; unpacked, rickdat, rickprg unchanged |

## 4. traps

1. **The compare form compiles and lowers wrong** — `sr = a1 >= entity_array[9].type;` emitted `B2F9
   0003 C59A` (`cmpa.l $0003C59A,a1`, a memory read) where the image has `B3FC 0003 C59A` (`cmpa.l
   #$0003C59A,a1`). Only the round trip catches it; a row that asserts "compiles" grades nothing. Pin
   the words.
2. **`ResolveOperand` refuses an array binding before it ever tries a value** — its `RIdent` path checks
   `binding.IsArray` → `array '…' needs an index`; do not flip `TryEvalValue`'s `allowSymbols` for
   every value to shortcut it (a bare array name is not an operand, its address is). Resolve the
   address from the binding's own placement (`RPlacementKind.Absolute`), and keep the refusal for a
   register or stack binding.
3. **The immediate is not always relocated**: relocatable vs absolute is decided by the manifest's
   relocation-slot set (`LowerEnv.RelocationSlots`), never by a value range. The body is a ROM-kind
   manifest (`loadBase` 0x0000CB04) with no slots, so its immediates store absolute; a PRG project's
   slot list decides.
4. **#620's grammar already covers the address side**: `ResolveAddress` accepts a member/element plus
   a constant; for form 3 the gap is the destination argument (`AddressRegisterArgument` accepts only
   `aN`/`sp`), not the address. Do not re-add a resolver.
5. **The ticket's filing-day refusals are stale**: `'tiles_level_a' is not a register, a constant or a
   non-constant expression` is now `array 'tiles_level_a' needs an index`. Quote today's run.
6. **`the-st-software` is a second clone** with its own `origin/main` and hourly SNAPSHOT commits:
   fetch and rebase there before committing, re-run `./verify` on the rebased tree, quote the
   post-rebase sha.
7. **The emitter is out of scope**: decompile output must not change (the artifact diff is empty); a
   spelling that makes the emitter emit new forms is a different ticket. Watch the EmuTOS artifact for
   the compare path — if a candidate now lowers differently, `check-emutos-reversible` says so.

## 5. reading list

- Ticket **#612** (its body is the filing-day measurement); `docs/handoffs/the-st-620-field-plus-constant.md`
  (the closing state of the address-term ticket, and what its resolvers give you);
  `docs/handoffs/the-st-558-after-naming-pass-n2.md` (finding 5 — where the three forms were found).
- `src/TheST.Emulator/Analysis/ReverseC/Lowerer.cs`: `ResolveAddress` (the sum loop at 2122),
  `ResolveOperand` (2345), `TryEvalValue` (1091), the compare path (`LowerCompare`, 2899),
  `ConstArgument` (3892), `AddressRegisterArgument` (3902), `lea` (4104).
- `tools/validation-harness/CheckReverseC.cs` section 12 (the v2 fixtures and the refusal list).
- `the-st-software/revivals/rick-dangerous/project/body`: `decl/declarations.c` (195–230, 423–433, 439);
  `src/statements.c` lines 1283–1299, 1345, 1528–1533, 1798–1821, 2922, 5026; `project.json`
  (`manifest.kind`, `manifest.loadBase`, `manifest.original.image`).
- `the-st-analysis-toolchain`: the reversible-C lowering contract and the harness fixture rules.

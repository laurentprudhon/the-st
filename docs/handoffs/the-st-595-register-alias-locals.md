# #595 — the v2 emitter's register-alias locals (`@ dN`) for single-width data registers

> **Brief for the next sitting.** Written 2026-12-27 on host `7aecd6e9d21c`; every number below was
> re-taken on `origin/main` **`9ea4052b`** (this file lands directly above it).
> Ticket **#595** is open, filed 2026-12-26 as the residue of #553 (emitter ask A1.3, "register
> aliases where used"); the-st-software (`b9c0509`) is not touched by this ticket (its four
> projects were named by hand after decompile and are not regenerated). #612, #616 and #620 are
> landed (`24036935`, `a6e0751f`, `2c329aba`); **#597**'s brief is
> `the-st-597-typed-literal-suffix.md` (this sitting).

## Next ticket

**#595 — the emitter's last local form.** The v2 emitter declares stack slots, sp slots and source
names as locals, but never a register: a data register is always the raw alias (`d0`, `d0w`,
`d0b`, `d0l`). The compiler, the parser, the lowerer and the rename pass already accept a
register-alias local (`s16 frame @ d4;`, design §5.5.3, §5.5.7). The sitting adds the emitter's
rule: **a function in which a data register is used at exactly one width gains a `T name @ dN;`
declaration before its first statement and its uses spell the name** — a register used at two
widths stays raw.

Small alternative: the book chain in `the-st-software` (**#566**, follows the landed chapters) or
**#475** (this repo's `book/`: 5 stale bus sentences, docs-only, no gate). The owner picks; §0's
precondition decides whether the sitting may start.

## 0. the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-595; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 595-register-alias-locals /opt/data/the-st-wt/595-register-alias-locals origin/main
cd /opt/data/the-st-wt/595-register-alias-locals
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/fetch-m68000-microcode.sh | tail -1     # pin 26f21525 … -> research/vendor/m68000 (none of the readings below reads it)
dotnet build TheST.sln -c Debug -v q -nologo | tail -3          # Build succeeded.
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo | tail -2  # 0 Error(s)
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
CLI=$PWD/tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for c in check-reversec check-lowering-table check-citations check-emutos-reversible \
         check-emutos-step check-machine-vocabulary check-st-calls; do
    printf '%-26s %s ok\n' "$c" "$($H $c | grep -cE '^ *ok ' || true)"
done
# check-reversec 165 ok / check-lowering-table 17 ok / check-citations 15 ok / check-emutos-reversible 18 ok
# check-emutos-step 18 ok / check-machine-vocabulary 21 ok / check-st-calls 48 ok
python3 scripts/census-emutos-unknown.py | tail -1      # residue census PASS
python3 scripts/check-emutos-continuations.py | tail -1 # continuations PASS
scripts/check-layers.sh | tail -1                       # layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host
sha256sum roms/emutos-1.4/etos256uk-reversec/project.json roms/emutos-1.4/etos256uk-reversec/project.json.gz | cut -c1-20
# 623711c656066ff42a0a / 48c9918ddbede64fd59c   (3 973 004 B / 836 701 B)

# the register measurement of §1 (comment stripped; a mention's width is its own suffix or the
# listing instruction's size: moveq long, dbcc/swap word):
python3 - <<'PY'
import collections, json, re
st = json.load(open("roms/emutos-1.4/etos256uk-reversec/project.json"))["statements"]
head = re.compile(r"^[^\n]*@ 0x[0-9A-F]{8} \{\s*$")
funcs, cur = [], None
for line in st.splitlines():
    if head.match(line):
        cur = []; funcs.append(cur); continue
    if cur is not None:
        if line == "}": cur = None
        else: cur.append(line)
def width(ins):
    m = re.match(r"([a-z_0-9]+)(?:\.([bwl]))?", ins)
    if not m: return None
    mn, sz = m.groups()
    if sz: return {"b": 1, "w": 2, "l": 4}[sz]
    return 4 if mn == "moveq" else 2 if mn.startswith("db") or mn == "swap" else None
reg = re.compile(r"\bd([0-7])([bwl])?\b")
pairs = collections.defaultdict(collections.Counter)
for n, body in enumerate(funcs):
    for line in body:
        if "  // 0x" not in line: continue
        code, listing = line.split("  // 0x", 1)
        ins = (listing.split("  ", 1)[1] if "  " in listing else listing).split("  ;")[0].strip()
        w = width(ins)
        for m in reg.finditer(code):
            pairs[(n, m.group(1))][{"b": 1, "w": 2, "l": 4}.get(m.group(2), w)] += 1
single = [c for c in pairs.values() if len(c) == 1]
print("heads", len(funcs), "pairs", len(pairs), "mentions", sum(sum(c.values()) for c in pairs.values()))
print("single-width", len(single), collections.Counter(next(iter(c)) for c in single),
      "mentions", sum(sum(c.values()) for c in single))
PY
# heads 1427 pairs 3374 mentions 27726
# single-width 1876 Counter({2: 937, 4: 853, 1: 86}) mentions 9297
```

If `dotnet build` prints `error CS` for `tools/validation-harness` the checks run an older binary —
read the build's own output, not the solution's summary.

## 1. what the tree hands you (readings on `9ea4052b`)

| bullet | the tree today |
|---|---|
| how a register is spelled today | `V2Builder.Reg/Arg/PushOperand` (`Decompiler.V2.cs:127`, `:132`, `:156`) and seven `Alias(...)` sites in the same file (`:130`, `:137`, `:163`, `:434`, `:530`, `:576`, `:714`) emit `dN` (bare, width carried by the other side) or the size alias `Decompiler.Alias(register, sizeCode)` (`Decompiler.cs:1532`) — `dNw`/`dNb`/`dNl`. `V2Builder` carries `Names`, `Memory`, `Stack`, `SpSlots` (`Decompiler.V2.cs:72`) and **no register map** |
| how locals are emitted | `localDecls` is a list of `(Position, RDataDecl)` (`Decompiler.V2.cs:1733`); `EmitLocalsDue(position)` (`:1884`) writes `"  " + RenderLocalDecl + "\n"`, bumps `statementLine` and calls `Lowerer.DeclareLocal(declaration, env)` before the statement at that position. Stack slots are named `local_NN` (a6 offsets) / `arg_NN` (arguments, sp slots), source names where `EmutosSourceNames` matches (`u8 local_06 @ a6 - 6;`, `u16 arg_04 @ sp + 4;`, `struct Entity* entity @ a0;`) |
| the compiler already accepts the form | `Parser.cs:915` builds `RPlacement(RPlacementKind.DataRegister, Register: r, RegisterAliasSize: s)`; `Lowerer.cs:222` refuses an alias size that differs from the declared type's width (`the placement alias is N byte(s), '…' is M byte(s) (T)`); design §5.5.3 (register variables are scoped to the function; declaring the same register again replaces the alias; raw aliases stay legal beside a declared one), §5.5.7 (the local declaration in the statement stream), §5.5.1 (the width rule) |
| the rename pass already knows them | `RenamePass` reads and rewrites a `@ d4` placement; `check-reversec` 12b renames `frame` → `scan_line` at `d4` and asserts `s16 scan_line @ d4;` (`CheckReverseC.cs:2485–2491`) |
| the fixture already declares aliases by hand | `CheckReverseC.cs:1975`: `s16 frame @ d4; u16 word_var @ d5; u8 done_flag @ d6b; u16 big @ d7;` in the v2 fixture (compiled + round-tripped equal) |
| the measurement | 1 427 head blocks; 27 726 data-register mentions; **3 374** (function, register) pairs; **1 876 single-width pairs** (word 937 / long 853 / byte 86) carrying **9 297 mentions in 944 head blocks**. Predicate: strip the listing comment; a mention is `dN`, `dNb`, `dNw` or `dNl`; its width is its own suffix when written, else the instruction's size from the listing (`moveq` long; `dbcc`/`swap` word). Counting the save/restore mentions (`movem …,-(sp)` / `movem (sp)+,…`, a push/pop of the register) out moves the numbers: 1 887 pairs / 8 327 mentions / 937 blocks, and **76 pairs have save/restore mentions only** |
| one worked example | `u16 meminit_cont() @ 0x00E00226`: `a0 += d1l;` (0x00E00226), `d0 = 0;` (moveq, 0x00E00228), `lea(a0 + 0x01F8, a1);`, `sr = d0w != *(u16*)(a0++);`, `d0w += 0xFA54;`, … — `d1` is used long only (one mention) → a `u32 name @ d1;` would be declared and the statement would read `a0 += name;`; `d0` is long (`moveq`) **and** word → mixed, stays raw |
| the census (moves by nothing here) | 54 519 instructions (25 592 / 28 442 / 485), 54 169 statements, 1 282 functions, 21 enums / 505 enumerators; a local declaration is not a statement (§5.5.7: no bytes, no layout row, no `DataRegion`) — the census stays as it is |
| the artifact | `project.json` 3 973 004 B sha256 `623711c656066ff42a0a8c471295b44b53fc8d32e5425ec3eb926b49ab158d09`; `.gz` 836 701 B `48c9918ddbede64fd59c7f80569f88c1c246d09dd27b819f8bf1f36514124a20`; `compile --verify` `equal: true` |
| the rest of the bar (on `9ea4052b`: #612 and #616 landed, `check-reversec` 156 → 165) | `scripts/census-emutos-unknown.py` PASS (it reads the declarations, the census and the labels — all unmoved), `check-emutos-continuations.py` PASS, `check-layers.sh` PASS; `src/TheST.Machine` untouched (tooling-only, `scripts/validate.sh` not run end to end) |

## 2. the asks

1. **The rule, in one sentence, then in code.** In `BuildProjectV2`, once a run's statements are
   known (before the emission loop at `Decompiler.V2.cs:1901`), collect per data register `d0…d7`
   the widths of its mentions (the §1 predicate). A register with exactly one width `w` gets a
   declaration `u8|u16|u32 name @ dN;` at the position of its first mention (unsigned; signedness
   is a naming pass's reading, not the emitter's); every mention of that register in the function
   is then spelled by `name`. A register at two widths, a register it cannot prove (a mention whose
   width is unknown), and a register whose only mentions are save/restore — decide and state the
   save/restore rule (76 pairs are that case) — stay raw. State whether `dNl`-only long registers
   are declared (the measurement counts them: 853 long pairs).
2. **Where the name goes.** Through `localDecls` / `EmitLocalsDue` (`DeclareLocal` so the lowerer
   sees the binding), one declaration per (function, register), its `Position` the first
   mention's statement index. Pick the name shape the emitter can guarantee: it must pass the
   emitter's own identifier rules, not collide with the function's names (`sourceSlotNames`,
   `stackNames`, labels, `uses`), and read as a register alias (`local_d4`? `reg_d4`? — the stack
   slots use `local_<offset hex>`, a register slot has no offset). Record the choice in the
   design (§5.5.7, one line) and in the guide's notation chapter.
3. **A mention is renamed only when the named lowering is the same instruction.** A register
   variable's width is its declared type (§5.5.3), so `moveq` (writes all 32 bits) never
   lower through a `u16` name, and an index register (`*(u32*)(a6 + d0w - 0x20)` — `d8(An,Xn)`)
   keeps its `.w`/`.l`. Verify each candidate statement the way the other rewrites do: lower the
   named statement through `Lowerer`/`LowerMatchesV2` and require the original words; if any
   mention of the register fails it, leave the whole register raw (no declaration, no partial
   rename).
4. **Witness rows in `check-reversec`** (section 12 or a new section beside it): a literal PRG
   fixture whose v2 decompile now carries `u16 … @ d4;` before its first statement and whose
   statements spell the name; a function with a mixed-width register gains no declaration; a
   function with a `moveq` on a word-only register stays raw (or the rule's chosen answer); the
   `d1` of the EmuTOS worked example; and the sweep (`the sweep visits every one of the 65 536
   first words` and its 45 815 identical re-renders) unchanged. Prove one row can go red (revert
   the emitter change, watch it fail, restore).
5. **Regenerate EmuTOS and move every pin together.** `scripts/build-emutos-reversec.sh` twice →
   both shas equal (`REBUILD-IDENTICAL`), `compile --verify` `equal: true`; `CheckEmutosReversible.cs`
   (project.json bytes/sha, gz bytes/sha, statements count), `roms/emutos-1.4/etos256uk-reversec/README.md`,
   the csproj comment, `design/analysis-toolchain.md` (§9's row, §10's census sentence), the
   guide's quoted statements re-taken with `analysis-cli excerpt` (a quoted statement that now
   reads its alias name is stale prose, and `check-citations` does not see it);
   `scripts/census-emutos-unknown.py` stays PASS with the same numbers (a failure means the
   statement count moved — a bug: a declaration is not a statement).
6. `check-reversec` (165 → its new count), `check-lowering-table` 17, `check-citations` 15,
   `check-emutos-reversible` 18 (re-run after the regeneration), `check-emutos-step` 18,
   `check-machine-vocabulary` 21 (its guide-citation row stays `0 unresolved`),
   `check-st-calls` 48, `scripts/check-emutos-continuations.py` PASS,
   `scripts/check-layers.sh` PASS; Debug and Release build 0 errors; `src/TheST.Machine` untouched
   (`git diff --stat origin/main -- src/TheST.Machine` empty); `scripts/validate.sh` not run end
   to end — tooling-only ticket, say so in the record; the-st-software untouched.

## 3. the bar (on `9ea4052b`, before the change)

| witness | expected |
|---|---|
| `check-reversec` / `check-lowering-table` / `check-citations` | 165 / 17 / 15 `ok` (check-reversec grows by the new rows) |
| `check-emutos-reversible` / `check-emutos-step` / `check-machine-vocabulary` / `check-st-calls` | 18 / 18 / 21 / 48 `ok` |
| `scripts/census-emutos-unknown.py` / `scripts/check-emutos-continuations.py` / `scripts/check-layers.sh` | PASS / PASS / PASS |
| census | 54 519 instructions (25 592 / 28 442 / 485), 54 169 statements, 1 282 functions, 21 enums / 505 enumerators — unmoved |
| artifact | `project.json` 3 973 004 B `623711c6…`, `.gz` 836 701 B `48c9918d…`; **moves** with the emitter; rebuild twice identical; `compile --verify` `equal: true` |
| register measurement | heads 1 427; pairs 3 374; mentions 27 726; single-width 1 876 (937 word / 853 long / 86 byte) with 9 297 mentions in 944 heads |
| `git diff --stat origin/main -- src/TheST.Machine` | empty |

The bar for the landing is this table *after* the artifact moved, each moved number quoted from
its own run.

## 4. traps

1. **`moveq` writes all 32 bits.** A register touched by a `moveq` and by a word/byte access is
   mixed-width, not word-width; a `u16` name may not stand for a `moveq`. The listing's size is
   the authority, not the bare `dN` token.
2. **Bare `dN` is not long.** It means the width is carried by the other side; read the
   instruction's size. `d0 = drive;` with `u16 drive` is a word move.
3. **Index mentions count.** `*(u32*)(a6 + d0w - 0x20)` and `*(u8*)(a0 + d1w)` use the alias with
   its own suffix (`d8(An,Xn)`); rename them through the alias name only if the index size stays
   (a named `u16` alias in an index is `d1.w` — verify the words).
4. **Save/restore mentions are not uses.** `push(d2l)` / `movem_l_to(0x7FFF, …)` / the movem
   spill save a register; 76 pairs exist only through them. Decide whether they count and say so
   in the design line.
5. **The count follows the predicate.** With save/restore mentions excluded the numbers are
   1 887 / 8 327 / 937; quote the predicate beside any count.
6. **Seven `Alias(` sites + three builder methods.** A missed site leaves one register spelled two
   ways in one function — and that is *legal* (§5.5.3: the raw alias coexists with the declared
   name), so `compile --verify` stays green; the witness is a grep of the emitted function text
   for the raw alias, or a check row that asserts the function's single spelling.
7. **Scope is the function.** One declaration per (function, register) before the first mention;
   a second declaration would replace the alias for the following lines only.
8. **The declaration is a binding, not a statement**: it adds no census entry and no layout row;
   `EmutosProject`'s address ↔ line index is over statements only, so line pins move while
   address pins do not.
9. **A quoted guide statement is prose the citations check does not grade** — re-take every
   function the guide quotes with `excerpt` after the regeneration.
10. **Regenerate with the merged generator** and hash both files before and after a second run
    (a first run has already rewritten the files; `git diff --exit-code` then lies).
11. **Don't touch `src/TheST.Machine`** (tooling-only ticket); no `validate.sh` end to end; the
    the-st-software projects are not regenerated.

## 5. reading list

- Issue **#595**; the records `docs/handoffs/the-st-553-after-reverse-c-emitter-rename-excerpt.md`
  (#553 the emitter, its locals) and `the-st-552-reverse-c-compiler-v2.md` (the compiler's forms).
- `design/analysis-toolchain.md` §5.5.1 (types, typed literals, the width rule), §5.5.3 (placement:
  register variables, scope), §5.5.7 (function-local declarations in the statement stream), §9's
  check rows, §10's EmuTOS census.
- `src/TheST.Emulator/Analysis/ReverseC/Decompiler.V2.cs` (`V2Builder` at 72, `Reg` 127, `Arg` 132,
  `PushOperand` 156, `BuildProjectV2` 897, `localDecls` 1733, `EmitLocalsDue` 1884);
  `Decompiler.cs` `Alias` 1532; `Lowerer.cs` `RegisterAliasSize` 222; `Parser.cs` 915.
- `tools/validation-harness/CheckReverseC.cs` §12's v2 fixture (1975: `s16 frame @ d4;`), the
  sweep section (401), the register-alias rows (2072–2089), 12b's rename of `frame` (2485–2491).
- `scripts/build-emutos-reversec.sh`; `tools/validation-harness/CheckEmutosReversible.cs` (the
  pins); `roms/emutos-1.4/etos256uk-reversec/README.md`; the EmuTOS guide (chapters quoting
  statements).
- Neighbouring open tickets: **#597** (`the-st-597-typed-literal-suffix.md`), **#475**;
  **#612** (`24036935`), **#616** (`a6e0751f`) and **#620** (`2c329aba`) are landed.

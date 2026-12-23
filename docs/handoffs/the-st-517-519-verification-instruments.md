# #517–#519 — the verification instruments: a guide's citations checked from the tree, and a run that says when it reached the game

**Brief written 2026-12-22 on `origin/main` `ec4ea3c4`** (readings taken on that tree in a throwaway
worktree; the §0 block was run end to end before this file landed). Two tickets filed 2026-12-22 from
the #505 sittings (the guide for a human reader; the missing-tooling register `design/game-revival.md`
§5 and `.hermes/skills/the-st-game-revival/references/tooling-gaps.md`): **#517** (the guide's citation
checker `check-citations` and the reverse-C `excerpt` helper) and **#519** (the run's conditions:
expect / stop-when, peek-diff, a reached-play report). Both are **general instruments** — any guide
directory, any project, any store; any run schedule, any title (the owner's ruling: the register is
title-agnostic). **The owner asked for one handoff file for #517 and #519 on 2026-12-22** — this is
that file and the whole program for both; no other brief exists for them on `main`. Sibling brief
written the same day: `the-st-516-518-output-instruments.md`. #519 rides on **#490**'s instrument
(brief `the-st-490-input-inject.md`, on `main`, unlanded).

## Ticket table (state on `ec4ea3c4`)

| ticket | the door | state on `ec4ea3c4` |
|---|---|---|
| **#517** | the text checked: `analysis-cli check-citations <guide-dir>` and `excerpt <project> <function>` | **missing**: `Cli.Run` (`Cli.cs:49-65`) has no such verb; the checker is a scratch script outside the tree (`/opt/data/the-st-analysis/rick-dangerous/work/guide-citations.py`); the vocabularies exist — `ProjectDocument.Open(path)` (`Analysis/ReverseC/Project.cs:310`) → `Declarations`/`Statements` text + `Manifest` (`:17`, `ImageStart` `:49`), `SessionDocument.Names` / `SessionStore` (`Analysis/Session/SessionStore.cs:10,62,89`), the `keys` ledger JSON shape (`KeysCli.cs`) |
| **#519** | the run's success: expect / stop-when, peek-diff, reached-play on the injection schedule | **missing**: the injection instrument is **#490** (open; brief `the-st-490-input-inject.md`); `keys` takes `--frames --type --type-frame --layouts --layout --image` only (`KeysCli.cs:27-41`); `probe` has no injection (`ProbeCommand.cs:18-24`) and its `--peek FRAME:ADDR:LEN` writes `peek.txt` lines `peek@<frame> <addr:x6>: <HEX>` (`ProbeCommand.cs:278-282`) — no expect, no diff, no reached summary anywhere |

Order of work: **A1 #517 → A2 #519.** A1 is two verbs, one check and nothing blocks it; A2's clauses
live in #490's instrument — if #490 is not on `main` when the session starts, #490's brief is the
first slice of the sitting (its `keys` verb gains `--floppy`, `--scancode MAKE:DOWN:UP`,
`--stick PORT:LEVELS:DOWN:UP` and the `injected[]` rows) and the clauses below are the second.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-517; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 517-519-verification-instruments /opt/data/the-st-wt/517-519-verification-instruments origin/main
cd /opt/data/the-st-wt/517-519-verification-instruments
ln -sfn /opt/data/the-st/research/vendor research/vendor
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
for c in check-input-map check-reversec check-probe check-st-calls check-assets; do
  printf '%-18s %s ok\n' "$c" "$($H $c | grep -cE '^\s+ok\s')"
done
bash scripts/check-layers.sh | tail -1
```

Expected readings (re-taken on `ec4ea3c4`, 2026-12-22; the three builds print `0 Warning(s),
0 Error(s)`; `check-input-map` takes a few minutes — it is the slow one of the set):

```
check-input-map    26 ok      (verdict line: check-input-map PASS)
check-reversec     102 ok
check-probe        42 ok
check-st-calls     48 ok
check-assets       54 ok
layers PASS — Host → Emulator → Machine, no edge up, no web stack below the Host   (16 ok)
```

The checks print counts on their `  ok  ` rows only. `check-input-map` prints `  ok  ` (two spaces)
and `validate.sh:560-564` counts `'^  ok  '`. The owner's guide, projects and ledgers live outside the
st (`/opt/data/the-st-analysis/rick-dangerous/`); fixtures in the tree are literals only.

## 1. What the tree hands you, per ticket (on `ec4ea3c4`)

### #517 — the citation checker and the excerpt helper

| the ticket's claim | the tree today |
|---|---|
| no such verb | `Cli.Run` (`Cli.cs:49-65`: survey files extract prg disasm cfg decompile compile assets keys run session init library probe trace-diff rebuild) — no citation/guide verb, no excerpt verb |
| the project's vocabulary | `ProjectDocument.Open(path)` (`Analysis/ReverseC/Project.cs:310`) returns `ProjectDocument(Manifest, string Declarations, string Statements, Census?)` (`:281`); `Manifest` carries `LoadBase`/`Tsize`/`Dsize` and `ImageStart` (`:49`); statements name functions `name(...) @ 0xADDR {` at the head of each block; declarations carry `name[SIZE] @ 0xADDR` / `struct … name @ 0xADDR` forms (`decl/declarations.c`) |
| the store's vocabulary | `SessionDocument.Names` (`SessionStore.cs:10` — `SessionName(Address, Name, Kind, Evidence)`), `NameCount` (`:35`), `SessionStore.Load(storeDirectory, id, sha256, format, out present)` (`:89`), `PathOf` (`:85`), the schema string `the-st/analysis/1` (`:30`) |
| the ledger's measured PCs | the `keys` envelope (what `#490`'s brief reproduces, `KeysCli.cs:141-230`): `ledger.bytes[{receivedAt, value, readAt, readingPc}]`, `ledger.reads[{at, pc, value}]`, `ledger.vectors[{at, address, value, pc, bytes}]`, `map.handlers[{pc, bytes, firstAt, lastAt, values}]` |
| the scratch checker's rules (the witness's proven shape) | three classes kept apart: an **address token** `0x` + 5 or more hex digits (a shorter one is a 16-bit constant, not an address); a **`name` 0xADDR pair** whose address must agree with the vocabulary; a **symbol mention** (a backticked lowercase identifier containing `_`) that must exist in a vocabulary. Four counts printed (address tokens, name+address pairs, symbol mentions, unresolved) and a non-zero exit on any unresolved |
| an excerpt is text | `Statements` is C text; one function is the block from its `name(...) @ 0xADDR {` line to its closing brace at column 0 — copy it verbatim, never re-render from the model |

### #519 — conditions on the injection run

| the ticket's claim | the tree today |
|---|---|
| the instrument is #490's | `the-st-490-input-inject.md` on `main` (filed 2026-12-22): `keys <rom> --floppy <image> --frames N --scancode MAKE:DOWN:UP --stick PORT:LEVELS:DOWN:UP --out <file>`, envelope + `injected[]`; today `KeysVerb` (`Analysis/Inputs/KeysCli.cs:17`) takes six options only (`:27-41`) and mounts a ROM only |
| what a peek looks like today | `probe --peek FRAME:ADDR:LEN` (repeatable; `ProbeCommand.cs:105-122` → `ReplayPeekRequest(frame, address, length)`), written as text lines `peek@<frame> <addr:x6>: <HEX>` into `peek.txt` (`:278-282`) — one stream per run, values at the listed frames only |
| nothing stops or reports | no `--expect`/`--stop-when`/`--peek-diff` anywhere; no `reached` object in the `keys` or `probe` envelope; a run always goes to `--frames` |
| a frame is `Ticks.Frame` | frame `f` opens at `f × Ticks.Frame` (641 024 ticks; 50 frames a second) — the clock the schedule and the conditions both use |

## 2. The asks, in the order to take them

**A1 — #517, `check-citations` and `excerpt`.**

1. **Verbs** in `Cli.Run` (`Cli.cs:49-65`):
   `check-citations <guide-dir> [--project <dir>]… [--store <analysis.json>] [--ledger <keys.json>]… [--out <file>]`
   and `excerpt <project-dir> <function>`. `--out` stays the payload file for `check-citations`
   (`Cli.cs:28-43` pre-parse); every path an option, nothing hard-coded.
2. **Implementation** in `TheST.Emulator.Analysis` (a new `Analysis/Guide/`): read the guide's `*.md`
   (sorted); build the vocabularies from each `--project` (`ProjectDocument.Open`: function names +
   addresses parsed out of `Statements`, declarations out of `Declarations`, `LoadBase`/`ImageStart`
   as accepted bases), from the `--store` (`SessionDocument.Names`), and from each `--ledger` (the
   measured PCs: `readingPc`, `pc`, and the vector/handler PCs). Rules, three classes kept apart:
   - **address token** `0x` + 5+ hex digits: a token present in the C texts, or inside a declared
     array's range (the size the declaration gives), or a measured PC from a ledger, or a project
     base;
   - **`name` 0xADDR pair**: the name exists in one vocabulary and the address agrees;
   - **symbol mention** (backticked lowercase containing `_`): exists in some vocabulary.
   Print the four counts and the unresolved lines (file, token/name, reason); exit 1 when unresolved
   > 0, 0 otherwise; the JSON on stdout the usual one-object envelope.
3. **`excerpt <project> <function>`**: print that function's block from `Statements` verbatim (from
   the `name(...) @ 0xADDR {` line to its closing brace at column 0), fenced as the guide embeds it;
   an unknown or ambiguous name is refused by name.
4. **Witness** — a new check `check-citations` (its `Program.cs` case, its `validate.sh` row with the
   check's own `ok` prefix and the count from the run): the check writes a literal markdown file and
   a literal project text (a function at a known address, a declaration, an array) into its temp
   directory, and asserts: the clean file → the expected counts, exit 0; a file with one unknown
   symbol, one address that resolves nowhere and a `name` at a wrong address → the two/three
   unresolved lines and exit 1; `excerpt` returns the exact block lines. One mutated expectation
   observed red, restored.
5. **Docs** in the same commit: `design/analysis-toolchain.md` §7.1 (the verb rows) and §9 (the check
   row, count from the run); `the-st-analysis-toolchain` SKILL (the reversible-C section: the guide
   verbs); `.hermes/skills/the-st-game-revival/references/tooling-gaps.md` row `#517` open → landed,
   and `design/game-revival.md` §5's row.
6. **External acceptance (not committed)**: run it on the owner's guide (17 markdown files) and the S8
   ledgers and quote the four counts in the after-record.

**A2 — #519, run conditions, peek-diff and the reached-play report.**

1. **The instrument first**: if #490 is not on `main`, land it per `the-st-490-input-inject.md` (its
   `keys` verb: `--floppy`, `--scancode MAKE:DOWN:UP`, `--stick PORT:LEVELS:DOWN:UP`, `injected[]`);
   the clauses below extend that verb and its schedule, on the same `Ticks.Frame` clock. If #490 is
   already on `main`, take the clauses only.
2. **Options** (names the slice fixes, recorded): `--expect ADDR:MASK:VALUE` (repeatable — the run
   stops at the first frame the condition holds; never reached → `reached:false`, exit 1),
   `--stop-when ADDR:MASK:VALUE` (a condition that ends the run without failing), a PC-range form
   (`--stop-when-pc LO:HI`), `--peek-diff` (only the changes of the `--peek` words). Evaluate a
   condition at each frame boundary after that frame's injections.
3. **Output**: the envelope gains a `reached` object `{reached, frame, condition}` (the frame the
   first condition held — or the "in play" word the caller named), the stop's peek values and the
   ledger tail; the existing keys/probe fields keep their shape; exit 1 when a condition was never
   reached.
4. **`--peek-diff`**: one line per change of a watched word — `frame, address, old → new`; the first
   value of each word always printed.
5. **Witness** — literal fixture: a small guest program that flips a word at a known frame (its own
   counter); with no injection, `--expect` stops at that frame (assert against the fixture's own
   count, not a guessed number); a condition that never holds → `reached:false` and exit 1;
   `--peek-diff` prints exactly one line per change. Rows in the instrument's check
   (`check-input-inject` or the new check) + its `validate.sh` row; one mutation red, restored.
6. **Docs**: `design/analysis-toolchain.md` §7.1/§9; `the-st-analysis-toolchain` →
   `references/assets-and-inputs.md` (the input section); `tooling-gaps.md` row `#519` → landed.
7. **External acceptance (not committed)**: a screen measurement rerun through the conditions — the
   after-record quotes `reached` and the peek diff; the image stays outside.

## 3. The bar to reproduce

- **Analysis only**: `git diff --stat origin/main HEAD -- src/TheST.Machine` empty; no new package;
  `net11.0`; the CLI references `TheST.Emulator` only; `scripts/check-layers.sh` PASS (16 ok);
  `TheST.sln` Debug and Release `0 Warning(s), 0 Error(s)`; the harness project's own build `0 Error(s)`.
- Each slice: the new check green with its own printed count, the §0 readings unchanged except the
  row the slice touches (quote both from the run), the new rows proved red under one mutated
  expectation.
- `scripts/validate.sh` **PASS** with a stamp on the clean committed tree, its own
  `TMPDIR=/opt/data/cache/scratch-517`, no sibling harness; the machine readings and folds unmoved,
  **no bless owed** (analysis only).
- The external acceptance runs recorded in the after-record (not committed). Closing #490 inside the
  #519 slice closes it with its own record and count.

## 4. Traps

1. **A condition on the guest is read at the frame boundary.** The flag a guest sets during frame `f`
   may be visible at frame `f` or `f+1` depending on where the boundary falls: assert against the
   fixture's own counter (a cell written at a known instant), never against a frame number guessed
   from a schedule.
2. **`probe --peek` is text in `peek.txt`, one line per peek, and the `keys` envelope is JSON** —
   two output shapes; do not print diff lines into the JSON envelope and do not parse `peek.txt` as
   an envelope. Keep the diff a text file (`--out`-style payload) beside the JSON on stdout.
3. **A declared blob can span a whole image and then every address resolves.** Take array ranges
   only from declarations that give their size per array (the `name[SIZE] @ 0xADDR` form), not from
   a monolithic `d_…` blob that covers the unpacked image — a vocabulary that resolves everything
   grades nothing.
4. **Five hex digits or more is the address rule, and a shorter token is a 16-bit constant.** A
   rule that reads any `0x…` as an address flags every constant in the guide; a rule that reads only
   6-digit tokens misses a body address. State the threshold and assert both sides of it.
5. **A symbol mention and a pair are counted apart.** A name that appears both as a pair and as a
   mention is one pair plus one mention; a name that resolves to two addresses is unresolved. Do not
   filter mentions by a global "already seen" set across files.
6. **`excerpt` copies the statements text**, never re-renders from the model: the guide quotes the
   C the compiler round-trips, and a re-rendered line can differ in spacing or in a sugar's shape.
7. **`--out` is the payload file** for `check-citations` (the generic pre-parse, `Cli.cs:28-43`);
   keep the stdout envelope small and byte-stable, no host paths.
8. **Harness counts use the check's own prefix** — `  ok  ` (two spaces) for `check-assets`/
   `check-input-map`/`check-reversec`; `validate.sh` must grep that check's own prefix and take the
   count from the check's final run.
9. **#490 stays its own ticket.** If the sitting lands it to make #519 possible, close #490 with its
   own witnesses and its own brief's bar, and keep #519's clauses as the separate commit/witness
   pair; do not merge the two ticket numbers into one comment.
10. **The ask is the general instrument.** No guide's file names, no title's addresses, no frame
    numbers in an option default or a verb's signature; the external acceptance run carries them in
    the after-record.

## 5. Reading list

- Tickets **#517**, **#519**, and **#490** (its body and brief).
- `design/analysis-toolchain.md` §7.1 (verbs), §9 (checks); `the-st-analysis-toolchain` →
  `references/assets-and-inputs.md` (input map, envelope), SKILL (reversible C project shape).
- `src/TheST.Emulator/Analysis/Cli.cs`, `Analysis/Inputs/{KeysCli.cs,InputMap.cs}`,
  `Analysis/ProbeCommand.cs`, `Analysis/ReverseC/Project.cs`, `Analysis/Session/SessionStore.cs`,
  `tools/validation-harness/{CheckInputMap.cs,CheckReverseC.cs,Program.cs}`, `scripts/validate.sh`.
- `docs/handoffs/the-st-490-input-inject.md` (the schedule `#519` extends), `the-st-488-after-s4-inputs.md`,
  `/opt/data/the-st-analysis/rick-dangerous/work/guide-citations.py` (the scratch checker S8 ran),
  `analysis/s8-guide-citations.txt`.
- `.hermes/skills/the-st-game-revival/references/{tooling-gaps.md,guide-writing.md,process.md §4.9}`;
  `design/game-revival.md` §4.8/§5.

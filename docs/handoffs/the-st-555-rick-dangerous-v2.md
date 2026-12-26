# #555 — the Rick Dangerous reversible-C projects migrated to v2

> **Brief written 2026-12-26 on the #554 docs commit `4896be84`** (host `7aecd6e9d21c`); the
> commit that adds this file follows it. Ticket **#555** (map #549), after **#554** (closed: the
> shipped EmuTOS artifact is v2). Design: `design/analysis-toolchain.md` §5.5 (5.5.1–5.5.14).

## Next ticket

**#555 — the four Rick Dangerous reversible-C projects migrated to the v2 notation, keeping the
names already in the store.** The small alternative: **#595** (register-alias locals in the v2
emitter — a compiler/emitter slice independent of the RD text) or **#556** (the RD shared
structures and tables declared with evidence, which wants the v2 text first). The owner picks;
the map's order is #555 → #556, with #595 a parallel comments-sized slice.

## 0. Setup — the one thing first

```sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-555; mkdir -p "$TMPDIR"
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 555-rick-dangerous-v2 \
    /opt/data/the-st-wt/555-rick-dangerous-v2 origin/main
cd /opt/data/the-st-wt/555-rick-dangerous-v2
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
dotnet build-server shutdown >/dev/null 2>&1
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build tools/validation-harness/validation-harness.csproj -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli
for p in body unpacked rickdat rickprg; do
  echo "== $p"; ANALYSIS_CLI=$CLI /opt/data/the-st-software/revivals/rick-dangerous/project/$p/verify | head -c 200; echo
done
#   body      equal true  (image 226 120 B)
#   unpacked  equal true  (header 28, text 227 246, relocations 4)
#   rickdat   equal true  (header 28, text 99 730, relocations 4)
#   rickprg   equal FALSE — inherited, #597: "text at 0001C071 (line 20): expected 636B, actual 6306"
#             (statement rick_params; a lowercase-b hex literal read as a v2 typed byte literal)
```

The `rickprg` red is **not** the tree you are on: it reproduces on `origin/main` with the same
compiler and is filed as **#597**. Read §4.1 before touching it.

## 1. What the tree hands you (taken on `4896be84`)

| mechanism | where | state today |
|---|---|---|
| the v2 emitter | `ReverseC/{Decompiler,Decompiler.V2}.cs`, `Cli.cs` | default for `decompile`/`init`; `--notation old` still there (this ticket is what retires it from the RD projects); the shipped EmuTOS artifact is **v2 since #554** (3 907 561 B, sha256 `b9d35e1b…`) |
| the v2 compiler | `ReverseC/{Parser,Model,Lowerer,Compiler}.cs` | accepts old and v2 spellings side by side; `compile --verify <dir>` reads `project.json` + `decl/declarations.c` + `src/statements.c` |
| the rename/retype pass | `RenamePass.cs`, `RenameCli.cs`, CLI `rename`/`retype` | deterministic, scope-aware, **refused unless `compile --verify` is equal**; renames functions, labels, data blobs, variables, parameters, struct fields, structs, enums, arrays, tables; records rows into the session store with `--store <dir> --evidence <text>` |
| the four projects | `/opt/data/the-st-software/revivals/rick-dangerous/project/{body,unpacked,rickdat,rickprg}` — **outside the repo** | init shape: `project.json` (only `schema` + `rom`/`prg` + `manifest`, no text), `decl/declarations.c`, `src/statements.c`, `verify`, `analysis/`, `assets/`, `skills/` |
| — `body` | `project.json` 452 543 B sha256 `eb7ad74b…` (manifest kind rom, base `0xcb04`, the whole 226 120 B image in `manifest.original.image`, `prg` name `body-015C5A.bin` sha `e4afba32…`) | `statements.c` 5 391 lines, 132 functions; `declarations.c` 17 452 lines; `analysis/seeds.sym` (31 `T` rows); `verify` **equal**, image 226 120 B |
| — `unpacked` | `project.json` 455 016 B sha256 `d762fe1b…` (prg, base `0x157d4`, text 227 246 B) | `statements.c` 25 lines, 1 function; `declarations.c` 18 943 lines; `verify` **equal** |
| — `rickdat` | `project.json` 199 977 B sha256 `8b885533…` (prg, base `0x157d4`, text 99 730 B) | `statements.c` 198 lines, 2 functions; `declarations.c` 8 278 lines; `verify` **equal** |
| — `rickprg` | `project.json` 841 B sha256 `0dc96b1f…` (prg `RICK.PRG`, base `0x1C000`, text 162 B, 4 reloc offsets) | `statements.c` 26 lines, 1 function; `declarations.c` 34 lines (`struct RickParams rick_params @ 0x0001C066 = {…}`); `verify` **red — #597** |
| the store | `/opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json` (the disk image's sha) | **181 names** with evidence, `--lint` clean; it is the authority the ticket keeps ("the store's 181 existing names survive unchanged") — nothing in this ticket renames semantically |
| the v2 re-decompile of `body` (measured beside the ticket) | `decompile <manifest.original.image> --base 0xcb04 --symbols body/analysis/seeds.sym` | 4 565 instructions / **4 563 statements** / **129 functions** (tier 1 1 615, tier 2 2 935, tier 3 15), 208 480 data B, 17 640 code B, 208 443 unknown, 31/31 symbols; `compile --verify` **equal**, 226 120 B |
| the gates | `check-reversec` 137 ok; `check-lowering-table` 17 ok; `check-citations` 15 ok; `check-emutos-reversible` 18 ok; `check-emutos-step` 18 ok; `check-layers.sh` PASS; `src/TheST.Machine` diff empty | green on `c20f6430`/`4896be84` |
| must not move | `src/TheST.Machine`; the shipped EmuTOS artifact and its checks (#554); the disk image `05a43357…` and the store's 181 names | — |

**There is no `convert` / `migrate` verb in `analysis-cli`** (verbs: survey, files, extract, prg,
depack, disasm, cfg, decompile, compile, assets, keys, run, session, init, library, probe,
sound-record, trace-diff, trace-spans, ram-diff, rebuild, check-citations, excerpt, rename, retype).

## 2. The asks, in order

### A1 — the mechanism is a ruling first (measure, then ask)

Two routes, both measured in part, and the choice changes the work by an order of magnitude:

- **Re-decompile in v2 + re-apply the store's names** through `rename`/`retype`: the body's v2
  decompile is 4 563 statements / 129 functions (the old project: 5 391 lines / 132 functions),
  round-trips equal, and the names the old project carries (which came from the store and from
  #477–#498's sittings) are re-applied from `/opt/data/the-st-analysis/store`. Cost: the store's
  181 names must map to v2 places (addresses survive; the syntax around them moves) and any name
  the old text carried that the store does not hold is lost.
- **Rewrite the existing old text to v2 in place** (typed declarations/views, v2 statements,
  typed heads, locals), keeping every name where it already is: no store re-application, but a
  conversion pass the tree does not have, on four projects with 2 393 `*(T*)` derefs and 4 774
  `0x00……` tokens (the ticket's own counts on `body`).

Put the question to the owner with both counts and the cost of the names; the ticket's witness is
the same either way (`./verify` equal on all four, counts before and after, 181 names untouched).
The owner's rulings so far: mechanical migration, **no semantic naming in this ticket** (that is
#556 and N1–N4).

### A2 — migrate the four projects, mechanical and witnessed per project

For each of `body`, `unpacked`, `rickdat`, `rickprg`: the project text in the v2 notation (the
body one is the large one: 1 287-function EmuTOS is the template of what a v2 project document
looks like — `roms/emutos-1.4/etos256uk-reversec/project.json`); `compile --verify <dir>` equal;
`decl/declarations.c` + `src/statements.c` + `project.json` consistent; and the statement and
declaration counts reported before and after (the body's before: 5 391 statement lines, 132
functions, 2 393 `*(T*)` derefs, 4 774 `0x00……` tokens).

`rickprg` is the small one: `verify` red today by **#597** alone (`0x6b`/`0x4b` read as v2 typed
byte literals) — write the migrated text so its bytes are declared unambiguously (uppercase hex or
v2 typed literals, per whatever #597 rules) and it goes green on the same witness; do not edit
`rickprg` blind before the ruling is in, or the round trip stays red for the next collision.

### A3 — witnesses, store, record

- `ANALYSIS_CLI=<analysis-cli> ./verify` → `equal: true` on **all four** projects (the ticket's
  witness; today 3 of 4).
- `session --store /opt/data/the-st-analysis/store --lint` clean, 181 names unchanged (compare the
  store file's sha256 before and after).
- The four project dirs are **outside git**: take `sha256sum` of each `project.json`,
  `decl/declarations.c`, `src/statements.c` and the line/function counts before and after, and
  quote them in the record.
- After the last edit: `check-reversec` 137 ok, `check-lowering-table` 17 ok, `check-citations`
  15 ok, `check-emutos-reversible` 18 ok, `check-emutos-step` 18 ok, `scripts/check-layers.sh`
  PASS, `git diff --stat <base> HEAD -- src/TheST.Machine` empty (analysis-only: `validate.sh`
  is not run — the machine was not touched).
- If the migration lands a CLI verb (a conversion pass), it comes with a `check-reversec` section
  and a `validate.sh` row of its own; if it lands only project text, the record says so.

## 3. The bar to reproduce

- On `4896be84`: `check-reversec` 137 ok, `check-lowering-table` 17 ok, `check-citations` 15 ok,
  `check-emutos-reversible` 18 ok (40.2 s), `check-emutos-step` 18 ok, RD `body`/`unpacked`/
  `rickdat` `verify` equal, `rickprg` red (#597); store 181 names.
- After #555: four projects equal under the v2 notation, the store's 181 names unchanged, every
  other gate unmoved, `src/TheST.Machine` diff empty.

## 4. Traps

1. **#597 is a notation collision, not a project typo**: `design/analysis-toolchain.md` §5.5.1's
   typed literal is `<number><b|w|l>` lowercase, so an old-notation literal ending in `b`
   (`0x6b`, `0x4b`) is read as a 1-byte literal of the prefix's value (`0x06`, `0x04`); `0x6B`
   uppercase parses as 0x6B. `rickprg/verify` is red for that alone. A migration that spells those
   bytes as v2 typed literals (or uppercase) sidesteps it; the ruling on the suffix is #597's.
2. **The project text is not in `project.json`**: the RD projects are the `init` shape —
   `project.json` carries only `schema`, `rom`/`prg` and `manifest`; the text is
   `decl/declarations.c` + `src/statements.c`. Grep those, not the JSON.
3. **`init` refuses a directory that already holds a `project.json`** — re-decompile into scratch,
   never over the live project dir.
4. **The `body` image is inside its own manifest** (`manifest.original.image`, 226 120 B hex): a
   v2 re-decompile needs no external file, only `--base 0xcb04` and `analysis/seeds.sym`.
5. **The projects and the store are outside the repository** (`/opt/data/the-st-software/...`,
   `/opt/data/the-st-analysis/store/...`): nothing in git records the before state — hash and
   count them first, and quote the numbers in the record.
6. **`rename`/`retype` refuse unless `compile --verify` is equal** and refuse spelled/fixup
   regions, unknown or ambiguous names — apply names only after the project compiles, and one
   verb call at a time with its `--evidence <text>`.
7. **Do not touch the shipped EmuTOS artifact** (v2 since #554, 18 ok) — its checks are the
   tree's untouched pair for this ticket.

## 5. Reading list

- Tickets **#555**, **#556**, **#595**, **#597**, **#554** (closed); map **#549**.
- `design/analysis-toolchain.md` §5.5 (5.5.1 typed literals, 5.5.2 enums, 5.5.7 register locals,
  5.5.10 blob split and residue), §7.1 (`rename`/`retype`/`decompile`), §9;
  `design/reverse-c-notation.md` (1 839 rows).
- `docs/handoffs/the-st-554-emutos-reversec-migration.md` (closing state),
  `docs/handoffs/the-st-554-after-emutos-reversec-migration.md`,
  `docs/handoffs/the-st-553-reverse-c-emitter-rename-excerpt.md` (the v2 vocabulary),
  `docs/handoffs/the-st-477-rick-dangerous.md` and the `the-st-477-after-…` sitting records.
- `/opt/data/the-st-software/revivals/rick-dangerous/README.md`; the four `project/` dirs.
- `roms/emutos-1.4/etos256uk-reversec/README.md` (what a migrated project looks like).
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md`,
  `.hermes/skills/the-st-game-revival/`, `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`.

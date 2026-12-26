# #553 — the reverse C emitter, rename/retype and excerpt on the v2 notation (closed)

> **Closed 2026-12-26 on host `7aecd6e9d21c`**, code commits **`8ca10a7e`** and **`75a5a9c5`** (the
> docs commit that closed it follows); ticket **#553** (map #549) is done. Numbers below were
> re-taken on `75a5a9c5` after the last code edit. **#552 is closed** (`40159221`); the design is
> `design/analysis-toolchain.md` §5.5 (5.5.1–5.5.14).

## Next ticket

**#554 — EmuTOS reversed C migrated to the v2 notation.** Brief:
`docs/handoffs/the-st-554-emutos-reversec-migration.md`. Then **#555** (the Rick Dangerous
projects) and **#556** (the shared structures and tables): both now build on a default v2 emitter,
`--notation old` as the pre-migration escape, the v2-aware `rename`/`retype` verbs and the
parser-based guide vocabulary.

## 1. What the tree hands you (on `8ca10a7e`)

| mechanism | where | state |
|---|---|---|
| the emitter | `ReverseC/Decompiler.cs`, `Decompiler.V2.cs` (`enum Notation { V2, Old }`) | **v2 is the default** for `Decompile`/`DecompileRom` and the `decompile`/`init` CLI verbs; `--notation old` keeps the legacy emitter for the shipped EmuTOS artifact until #554. Declarations partition TEXT+DATA once (typed placements, views, spelled initialisers only at the manifest's fixup slots); statements are the v2 spellings verified through the compiler's own lowering; heads carry `out`/`inout`, `uses`, `TBD`; stack-slot and parameter locals go before first use; labels are function-scoped (`name:`) or global (`label name @ 0xADDR;`). **Residue #595:** register-alias locals (`T name @ dN;`) are not emitted (stack/parameter locals are). |
| the compiler | `ReverseC/{Parser,Model,Lowerer,Compiler}.cs` | unchanged; accepts old and v2 side by side; the v2 emitter round-trips the fixture, the sweep (45 815 identical / 19 721 illegal refused) and the EmuTOS ROM (262 144 bytes equal) |
| the table | `design/reverse-c-notation.md`, `EquivalenceTable`, `check-lowering-table` | **1 839 rows (726 operator, 1 113 intrinsic)**, 77 families, 15 modes; regenerated with the v2 templates (`check-lowering-table --write`) — 17 `  ok  ` |
| the rename/retype pass | `ReverseC/RenamePass.cs`, `Analysis/RenameCli.cs`, CLI verbs `rename` / `retype` | deterministic verbs over a project directory or `project.json`: functions, labels (local/global), data blobs, variables (register/stack), parameters, struct fields, structs, enums, arrays, tables; scope-aware, word-bounded, comments/listings preserved; unknown/ambiguous names, reserved/taken names, spelled/fixup regions and extent mismatches refused by name; every edit proven by `compile --verify` `equal: true` before writing |
| the session store | `Session/SessionStore.cs`, `Kit.SessionVerb` | additive `location` (register/stack/field), `scope` (function or struct) and `offset` (hex) fields, kinds `parameter`, `field`, `array`, `table`, `enum`; place key `(address, location, scope)`; old `the-st/analysis/1` documents parse and lint clean; `session --store <dir> --lint` without an image lints the whole store (exit 1 while flagged); `rename`/`retype --store <dir> --evidence <text>` records a lint-clean row |
| citations / excerpt | `Guide/GuideCitations.cs`, `GuideCli.cs`, `CheckCitations.cs` | declarations read through `Parser.ParseProject` (typed scalars, structs, enums, arrays, `[until S]` views whose extent is the compiler's own byte scan); `excerpt` copies a v2 head (parameters, `uses`, locals, named labels) verbatim; `check-citations` **15 ok** on a v2-shaped fixture (12 address tokens, 5 pairs, 11 mentions, 0 unresolved) |
| the shipped EmuTOS artifact | `roms/emutos-1.4/etos256uk-reversec/` | **unchanged** — `project.json` sha256 `2917bb87…`, 4 382 721 B; `.gz` `4f363ae3…`, 868 038 B; `scripts/build-emutos-reversec.sh` and the Shipping row of `CheckEmutosReversible.cs` pass `--notation old`; regeneration byte-identical; `check-emutos-reversible` **18 ok** (39.9 s) |
| the real project | `/opt/data/the-st-software/revivals/rick-dangerous/project/body` | **unchanged**, old notation; `compile --verify` equal, 226 120 bytes. The v2 default decompiles the same body image to 4 563 statements / 129 functions and round-trips equal (208 480 data bytes); a scratch copy is the rename/retype witness |
| the gates | `check-reversec` **137 ok, 0 FAIL**; `check-lowering-table` **17 ok**; `check-citations` **15 ok**; `check-emutos-reversible` **18 ok**; `check-emutos-step` **18 ok**; RD body equal 226 120 B; `src/TheST.Machine` diff empty | green on `75a5a9c5` |

## 2. What is not this ticket's

- **#554** — regenerate the shipped EmuTOS project in v2 (new hashes/sizes/census/README, shipping
  row assertions, remove the `--notation old` routing from the build script).
- **#555** — migrate the Rick Dangerous projects; **#556** the shared structures and tables.
- **#595** — emit register-alias locals (`T name @ dN;`) for single-width registers in the v2
  emitter (the compiler, fixture and rename pass already cover the form).

## 3. Bar to reproduce (before acting on #554)

`check-reversec` 137 ok / 0 FAIL; sweep `swept 45815, identical 45815, illegal refused 19721,
reader-null 0, spelling-refused 0, different words 0`; `check-lowering-table` 17 ok (1 839 rows:
726 operator, 1 113 intrinsic); `check-citations` 15 ok; `check-emutos-reversible` 18 ok; `check-emutos-step` 18 ok; RD body
`compile --verify` equal (226 120 B); shipped artifact `2917bb87…` 4 382 721 B and gzip
`4f363ae3…` 868 038 B; `git diff --stat <base> -- src/TheST.Machine` empty.

## 4. Reading list

- Tickets **#553**, **#554**, **#595**; map **#549**.
- `design/analysis-toolchain.md` §4.3, §5.5 (5.5.1–5.5.14), §7.1 (rename/retype/`--notation`),
  §9; `design/reverse-c-notation.md` (1 839 rows).
- `src/TheST.Emulator/Analysis/ReverseC/{Decompiler,Decompiler.V2,RenamePass,EquivalenceTable,Model,Parser,Lowerer,Compiler,Project,RoundTrip,EmutosProject}.cs`;
  `src/TheST.Emulator/Analysis/{Cli,Kit,RenameCli}.cs`; `Analysis/Session/SessionStore.cs`;
  `Analysis/Guide/{GuideCitations,GuideCli}.cs`.
- `tools/validation-harness/{CheckReverseC,CheckLoweringTable,CheckCitations,CheckEmutosReversible}.cs`;
  `scripts/build-emutos-reversec.sh`; `docs/handoffs/the-st-553-after-reverse-c-emitter-rename-excerpt.md`.
- Skills: `.hermes/skills/the-st-analysis-toolchain/SKILL.md`,
  `.hermes/skills/the-st-disk-analysis/references/naming-with-evidence.md`,
  `.hermes/skills/the-st-game-revival/references/process.md`.

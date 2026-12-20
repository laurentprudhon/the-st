# #447 — S9: EmuTOS in reversible C — the after-record

**Record written 2026-12-20 on the owner's host (WSL) by the session that executed
`docs/handoffs/the-st-447-s9-the-metal.md`.** Base `ffaf43b3` (the #460 merge); code commits
`574381bf` (A1–A2), `77ac109b` (A3), `7411c3c6` (A4), then the merge of `origin/main`
(`ceea8248`, inbound #452). Readings below re-taken on the merged tree with the docs stashed
(`ceea8248`, clean sources); the branch's own commits touch no line of `src/TheST.Machine`
(`git diff --stat ffaf43b3..7411c3c6 -- src/TheST.Machine` empty; after the merge the only
Machine difference against `ffaf43b3` is #452's `SystemControlUnit.Phases.cs` and the diff against
`origin/main` is empty). Ticket #447 is closed by the merge of this branch.

All six deliverables landed. The 262 144-byte UK image decompiles plain and symbol-named,
compiles back byte-identically (`sha256 3bfdc561eb193a8f65aa772169aa2aca241015a2bad9388a2fea3326b1b0aeb0`),
and the seam resolves a PC into the project; the artifact ships under **GPL v2** on the owner's
word.

## The owner's ruling on the licence (§2.4)

The handoff's licence gate (EmuTOS is GPL-2; the derived reversible C inherits it; confirm terms
before shipping) was answered by the owner in this session: **"the reversible C version should
stay under GPL v2"**. The shipped artifact carries EmuTOS's own `LICENSE.txt` verbatim and its
README states the project stays under GPL v2; the `license` question previously open in §2.4 and
§2.6 is settled as GPL-2, not a hold.

The owner also corrected the naming in this session: **this is EmuTOS, not "the metal"** — the
new code, seam projection and witness are named for EmuTOS (`EmutosProject`/`EmutosStatement`,
`EmutosShipped`, the `debug-emutos` projection, the `check-emutos-step` row), not for the
slice's own metaphor; the filename and branch name of the ticket are the historical identifiers
and are left as such.

## Commits, by slice

- **`574381bf` — A1–A2: the ROM in reversible C.**
  - `ControlFlow`: a decoded `move.l #handler,vector` (destination in the $000–$3FF vector
    table, immediate handler inside the image) is a code seed and a function entry — the start-up
    stub's `0xE00074` and `0xE00088` handlers are recovered this way, neither has a symbol.
    `Cfg.UnknownRanges` lists every maximal unknown-byte run with its reason ("not a 68000
    instruction", "decodes but is not reached from the entry or a seed", "not an aligned
    instruction"); the `cfg` verb prints `unknownRanges`.
  - `Manifest.Kind` (`"prg"` default, `"rom"`): a ROM manifest carries the whole image as TEXT,
    no 28-byte header, no DATA, no symbols, no relocation stream; `ImageStart` is `LoadBase + 28`
    for a PRG and `LoadBase` for a ROM; `FromRom`, `Write`/`Read` (`original.image`) round-trip;
    PRG JSON gains an explicit `"kind":"prg"`.
  - `Decompiler.DecompileRom(image, loadBase, symbols, emitSugars)`: seeds from the symbol
    table's `T` rows inside the image (RAM sysvars below the base never seed or name anything);
    code seeds are the CFG's recovered function entries (the relocation trial gate is for
    pointers — the stub's `movec` is not a 68000 word); a symbol at a recovered entry names the
    function, a `D` symbol names the data piece at its address (the data complement splits
    there); a ROM places one function per recovered entry (splitting the contiguous run at every
    entry, so the debugger's view names the TOS function, e.g. `_biostrap` at `0xE00BB2`); the
    census gains statements, functions, data bytes, symbols resolved / in image, unknown bytes
    and the project's code bytes. Names that are not C identifiers (`startup.o`) are skipped;
    collisions get a numeric suffix.
  - `Compiler`/`RoundTrip`: a ROM builds the image (no header/symbols/relocation stream/PRG
    container) and the gate compares one `image` segment (262 144 bytes) against
    `original.image`; the CLI reports `rebuilt.romSha256`. PRG behaviour is unchanged.
  - `Cli`: `decompile <rom> --base <addr> --symbols <sym> [--src <src>]` (a non-`$601A` file
    needs `--base`; `--symbols` on a PRG is refused by name); `init <dir> --rom <file> --base
    <addr> [--symbols] [--src]`; `cfg` seeds a raw image from the symbol table's `T` addresses
    when `--symbols` is given.
  - `Decompiler.TryMatchOsCall`: an OS-call sugar variant whose span would cross the end of a
    run is refused instead of indexing past it (shorter per-function runs exposed the missing
    bound).
- **`77ac109b` — A3: EmuTOS shipped for stepping.**
  - `roms/emutos-1.4/etos256uk-reversec/`: `project.json` 4 382 576 B (sha256
    `e1edc860416352b83eb56cbe1a422cca387ff7e0769996c1e1d27adc582f34df`), `project.json.gz`
    867 992 B (sha256 `6ca88d1a6d6573cf410c59e501baaac4d8457b288670b850ee80d8fc2cbd607a`),
    `LICENSE.txt` 17 987 B (EmuTOS's GPL-2 text), `README.md` (the short doc: decomposition,
    verified facts, the unknown bytes, the licence), `verify` (one command:
    `analysis-cli compile --verify project.json`). `scripts/build-emutos-reversec.sh` regenerates
    `project.json`, the deterministic gzip (mtime 0) and `LICENSE.txt`; two runs are
    byte-identical and the regenerated project verifies equal.
  - `TheST.Emulator.csproj` embeds `project.json.gz` as
    `TheST.Emulator.emutos-1.4-reversec.json.gz` (guarded by `Exists`; a build without the
    artifact compiles and answers `loaded: false`).
  - `Analysis/ReverseC/EmutosProject.cs`: `EmutosStatement`/`EmutosProject` build the
    address ↔ line index from `Compiler.Compile(project)` and refuse a duplicate address or
    line (bijection over 54 187 statements); `Containing(address)` handles the view's prefetch
    PC sitting a word into an instruction; `EmutosShipped.ShippedProject` loads the embedded
    gzip lazily and records `LoadError`.
  - Seam: `debug-emutos [addr]` projection — function name, entry, line, address, bytes, statement
    text; `emutos: null` when the address is not a placed statement or no matching project;
    malformed argument is a named error; no host path. `ProjectionSource.Kinds` gains it.
  - `TheST.Host` loads `EmutosShipped.ShippedProject` and sets `projections.Emutos` only while
    the booted image's sha256 equals the project's `SourceSha256`, re-picked on `boot-image` like
    the keyboard table (another language or TOS 1.62 answers `emutos: null`).
  - `MachineHost.StepInstruction` now widens its slice horizon by one CPU clock per tick: the
    fixed `now + 4` horizon never reached a multi-clock instruction's next scheduled instant, so
    the step spun on a frozen machine (exposed by the trap-entry step witness).
- **`7411c3c6` — A4: the witnesses.**
  - `check-reversec` section 10 (84 → **94 `  ok  `**, +10): a literal 24-byte ROM — vector seed
    discovery, unknown ranges with reasons, whole-image manifest, 24-byte round trip, symbol
    naming of a function entry and a data piece (RAM sysvars seed and name nothing), two
    decompiles equal, manifest JSON round-trip, wrong statement at `0xE00008` (4E75/4E71), CLI
    `decompile --symbols` / `compile --verify` / `init --rom`.
  - **`check-emutos-reversible`** (18 `   ok `, row in `scripts/validate.sh`): the real image's
    symbol-seeded CFG (177 948 code / 1 262 data / 82 934 unknown bytes in 439 ranges, 1 287
    functions, handlers `0xE00074`/`0xE00088`, `movec` at `0xE00070`), plain and symbol-named
    round trips equal to the image sha, two decompiles identical, the census, naming, the init
    directory, the tampered statement at `0x00E0004E`, the shipped artifact's sizes/sha/GPL-2
    notice, regeneration byte-identical, and the embedded project loading with the ROM's hash.
  - **`check-emutos-step`** (18 `   ok `, row in `scripts/validate.sh`): the address ↔ line
    bijection, every statement line carrying its address comment, `debug-emutos` at `_main`
    `0x00E00030` and the live PC, `emutos: null` for RAM and for a seam with no project, a named
    error, no host path, the embedded shipped project answering through the seam, and a
    boot-sector `trap #13` stepped across to `_biostrap` `0x00E00BB2` at the vector's target.
- **`ceea8248` — Merge `origin/main` (#452, the timer-B frame job).** Clean merge; #452 moved
  the Machine (SCU DTACK), its folds and G8 budget and re-based boot-driven rows. Re-taken on the
  merged tree: everything below.
- **the docs commit** — `design/analysis-toolchain.md` §5.3 (the ROM manifest variant), §7.1
  (CLI rows), §8 (`debug-emutos`), §9 (the S9 witness rows), §10 (the S9 paragraph and the GPL-2
  ruling); this record; the closing state of `docs/handoffs/the-st-447-s9-the-metal.md`.

## The witnesses, before and after

| witness | base `ffaf43b3` | merged tree `ceea8248` (clean sources, docs stashed) |
|---|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `dotnet build tools/validation-harness -c Debug` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` | 16 `   ok ` |
| `check-disasm` | PASS — 50 `  ok  ` | PASS — 50 `  ok  ` |
| `check-volume` | PASS — 60 `  ok  ` | PASS — 60 `  ok  ` |
| `check-reversec` | PASS — 84 `  ok  ` | PASS — **94 `  ok  `** (+10, section 10) |
| `check-st-calls` | PASS — 45 `  ok  ` | PASS — 45 `  ok  ` |
| `check-emutos-reversible` | — | PASS — **18 `   ok `**, 36.0 s inside its stated 120 s budget (row in `validate.sh`) |
| `check-emutos-step` | — | PASS — **18 `   ok `**, 41.6 s inside its stated 120 s budget (row in `validate.sh`) |
| `check-seam-debug` / `check-seam` / `check-boot-image` / `check-input-post` | 39 / 23 / 21 / 38 `   ok ` | 39 / 23 / 21 / 38 `   ok ` (unchanged; the new projection is covered by `check-emutos-step`) |
| the subject: ROM sha256 (262 144 B) | `3bfdc561…0aeb0` | same; plain and symbol-named decompiles both rebuild it byte-identically (`compile --verify` `equal: true`, 0.75 s; decompile 6.5 s) |
| census (symbol-named) | — | 54 528 instructions (tier 1 25 696, tier 2 28 359, tier 3 473: 87 OS-call statements/428 instructions, 45 idioms) · 54 187 statements · 1 287 functions · 84 198 data bytes (177 946 code bytes) · 1 019 of 1 199 image symbols resolved · 82 934 unknown CFG bytes in 439 listed ranges |
| CFG on the ROM with symbol seeds | entry-only 1 / 5 / 5, 40 code, 262 104 unknown | 1 287 functions, 14 907 blocks, 20 732 edges, 0 jump tables; 177 948 code / 1 262 data / 82 934 unknown; handlers `0xE00074`/`0xE00088`; the stub's `movec` at `0xE00070` is "not a 68000 instruction" |
| `src/TheST.Machine` | `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` | branch's own commits touch no line (`git diff --stat ffaf43b3..7411c3c6 -- src/TheST.Machine` empty); merged tree vs `origin/main` empty, vs `ffaf43b3` only #452's `SystemControlUnit.Phases.cs` |

`scripts/validate.sh` and `scripts/cpu-shape-check.sh` were not run end to end for this ticket:
analysis-only, `src/TheST.Machine` unmoved by this branch, the bar says they are not owed; the
two new rows were added to `validate.sh` and run standalone on the merged tree (the counts and
times above). The merged tree's machine-side rows are #452's, not this branch's.

## The sharpest proof

The gate on the real thing is two-sided: the decompiled project compiles back to the exact
262 144 bytes, **and** a statement changed in that project is reported at `0x00E0004E` with
`expected 46FC 2700, actual 46FC 2701` (the `check-emutos-reversible` tamper row) — so the
"equal" is the gate actually reading the rebuilt words, not a path that could pass with the
statement absent. The literal-ROM rows of `check-reversec` (§10) prove the same on a 24-byte
image whose bytes the session controls, including that a decoded `move.l #handler,vector`
recovers a function whose address no symbol names — and that changing one statement there
reports `0xE00008` expected `4E75` / actual `4E71`.

## What the session found beside the ticket

- **Fixed in `77ac109b`:** `MachineHost.StepInstruction` could spin on a frozen instant when the
  CPU's next scheduled instant was further than four ticks away (`Engine.Run(now + 4)` returns
  without advancing when no event lies at or before `now + 4`); the horizon now widens per tick.
- **Fixed in `574381bf`:** `Decompiler.TryMatchOsCall` indexed past a run when a sugar variant's
  cleanup span crossed the run's end (exposed once a ROM's runs split at function entries); the
  bound is checked and the variant refused.
- **Filed/not filed:** the Host wiring (`Program.cs` loading the embedded project and re-picking
  it on `boot-image`) is compiled and its pieces are exercised (the embedded project through the
  seam in `check-emutos-step`), but a running `TheST.Host` process was not booted in a check;
  the sink is the seam projection that is graded.
- **Residue, not this ticket's:** #456 (cfg lists relocated pointer targets as functions while
  the decompiler's gate rejects them) and #461 (catalogue gaps and packed-Pea call shapes)
  remain open and independent; #441 (reversible assembly) stays deferred.

## The traps that turned out to be real

1. The ROM's base is `0x00E00000`, not the ticket's `0xFC0000` — the `.sym`, the image's first
   word `602E` and the 256K `emutos.ld` agree.
2. The image is not a PRG: the ROM manifest is a second shape, and `compile --verify` compares one
   whole-image segment (262 144 bytes), not a faked PRG header.
3. The entry walk stops at `0xE00070` (the stub's `movec`); the 1 192 `T` symbols plus the two
   stub-installed vector handlers cover 177 948 code bytes; RAM sysvars below the base seed and
   name nothing.
4. `dotnet build TheST.sln` does not rebuild the harness — build `tools/validation-harness`
   explicitly before quoting counts.
5. A brief's count and the `.sym`'s 1 695 rows: 1 199 rows are in the image range, 157 are
   object-name markers that are not C identifiers (skipped), and 1 019 resolve to a recovered
   function entry or data piece; the rest are duplicate/alias names or labels inside another
   function.
6. `Debugger.CpuView.PC` is the prefetch adder and can sit a word into an instruction: the
   projection resolves by the containing statement, not only exact starts (`EmutosProject.Containing`).
7. `Host.StepInstruction`'s slice horizon (see the fix above) — a stepping test that reads a
   frozen PC/time is that bug, not a missing trap.

## Where the tree now stands

- The shipped project: `roms/emutos-1.4/etos256uk-reversec/` (`project.json` 4 382 576 B,
  `project.json.gz` 867 992 B embedded in `TheST.Emulator`, `LICENSE.txt` GPL-2, `README.md`,
  `verify`), regenerated byte-identically by `scripts/build-emutos-reversec.sh`.
- The gate: `check-emutos-reversible` and `check-emutos-step` (both rows in `validate.sh`),
  plus `check-reversec` section 10; `check-reversec` 94 `  ok  `.
- The licence decision: GPL-2, recorded in the README and `design/analysis-toolchain.md` §10.
- Next ticket: **#456** or **#461** — the owner picks (the handoff's two small alternatives; no
  successor brief filed this session because the choice is the owner's). #456 is analysis-only
  and adjacent to the seed authority this session touched (`cfg`'s relocation seeds vs the
  decompiler's trial gate); #461 is the catalogue/packed-Pea residue of the real-world sweep.

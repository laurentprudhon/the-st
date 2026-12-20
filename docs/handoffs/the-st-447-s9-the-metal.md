# #447 — S9: the metal in reversible C — EmuTOS decompiled, named, verified and shipped for stepping

**Session brief, written 2026-12-20 on the owner's host (WSL) by the session that closed #460
(PR #465).** Readings taken on **`f29b730f`** (the #460 code tip; `main` after the #465 merge).
Ticket **#447** is open and unblocked: #431 (S6, the seam's debug wire) and #429 (the reversible C)
have landed; #460 closed the 33-PRG round trip (33/33 equal); #461 and #456 stay independent.
This is the owner's ask of 2026-12-20, quoted in the ticket: *"we should ship with the emulator a
reversible C version of emutos, so that users later can step into reversible C functions to debug
their program up to the metal in a consistent development environment."*

**Next ticket:** #447. **Small alternative:** #461 (catalogue rows and packed-Pea sugars) or #456
(cfg's relocated-pointer seeds). **The owner picks**, and **the licence terms are his before
shipping** (§2.4).

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 447-s9-the-metal /opt/data/the-st-wt/447-s9-the-metal origin/main
cd /opt/data/the-st-wt/447-s9-the-metal

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-447
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release
dotnet build tools/validation-harness -c Debug   # the solution build does not rebuild the harness

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh | grep -c '   ok '    # 16
$H check-disasm   | grep -c '^  ok  '              # 50
$H check-volume   | grep -c '^  ok  '              # 60
$H check-reversec | grep -c '^  ok  '              # 84
$H check-st-calls | grep -c '^  ok  '              # 45

# the S9 subject, as the tree hands it over today
ls -l roms/emutos-1.4/etos256uk.img                       # 262144 bytes
wc -l roms/emutos-1.4/etos256uk.sym roms/emutos-1.4/etos256uk.src   # 1695 / 1705
CLI=tools/analysis-cli/bin/Debug/net11.0/analysis-cli
$CLI cfg roms/emutos-1.4/etos256uk.img --base 0xe00000 --entry 0xe00000 \
  | python3 -c 'import json,sys; d=json.load(sys.stdin); print(len(d["functions"]), len(d["blocks"]), len(d["edges"]), d["coverage"])'
# 1 5 5 {'totalBytes': 262144, 'codeBytes': 40, 'dataBytes': 0, 'unknownBytes': 262104}
$CLI decompile roms/emutos-1.4/etos256uk.img --base 0xe00000
# rc 1: {"ok":false,"error":"prg: the file is not a GEMDOS program ($601A header expected)","where":"decompile"}
```

## §1 — what the tree hands you

| what | the tree today at `f29b730f` |
|---|---|
| **The image and its base** | `roms/emutos-1.4/etos256uk.img`, **262 144 bytes** (0x40000), **based at `0x00E00000`** — the `.sym` has `__text`/`startup.o` at `0x00E00000` and `_main` at `0x00E00030`; the image's first word is `602E` (`bra.s` +0x2E → 0xE00030) at file offset 0; `emutos.ld` in the tarball sets `ROM_ORIGIN 0x00e00000` for the 256K build. **The ticket body's `--base 0xFC0000` is wrong** — check the image's own bytes and the `.sym` before hard-coding a base. |
| **The symbols** | `roms/emutos-1.4/etos256uk.sym`: **1 695 lines / 1 695 entries** — `T` 1 192, `D` 95, `B` 408; 1 543 distinct addresses; **1 199 lines have 0x00e-prefixed addresses** (0x00E00000..0x00E3FFFF, the ROM); the rest are RAM sysvars (`_v_bas_ad` 0x44E, …). `.src`: 1 705 lines with `file:line` and source text. `Annotations/SymbolTable.cs`: `SymbolTable.LoadFile(symPath, srcPath)`, `FindByAddress(addr)`, `FindAddress(name)`, `Entries` (check-disasm section 4 asserts 1 695 / 1 705). |
| **The reversible C is PRG-only** | `Decompiler.Decompile(bytes, loadBase, emitSugars)` → `PrgFile.Parse` → refuses a non-`$601A` file ("the file is not a GEMDOS program"); `Manifest.FromPrg` is the only `Manifest` constructor from bytes (`Tsize/Dsize/Bsize/Ssize`, `Relocations`, `HeaderBytes`, `OriginalText/Data/Symbols/Relocations`); `Compiler.CompileCore` writes a 28-byte PRG header (`WriteHeader`, magic `0x601A`) and `prg = header + text + data + symbols + relocationStream`; `RoundTrip.Verify(project)` compares `OriginalHeader/Text/Data/Relocations` with the compile output. There is **no ROM manifest, no ROM entry point, no `--symbols` on `decompile`** (`disasm` has one; `decompile <prg> [--base <addr>] [--no-sugars] [--out <file>]`). |
| **The CFG on the ROM today** | From `--entry 0xe00000`: **1 function, 5 blocks, 5 edges, 0 jump tables; code 40 bytes, unknown 262 104**. The stub at 0xE00000 runs `bra.s` to `_main` 0xE00030, sets up handlers (`move.l #$E00074,$10`, `move.l #$E00088,$8`), does `reset`/`tst.w $8006` and stops at 0xE00070 (the words `4E7B 0801` = `movec` are not 68000). `ControlFlow.RelocatedSeeds` is PRG-only (relocation offsets); a ROM has none — the seeds have to come from the symbol table (or the vectors). |
| **The decompiler's naming** | `Decompiler.Decompile` builds its `NameTable` from the runs only (`sub_XXXXXXXX` / `L_XXXXXXXX` / `d_XXXXXXXX`); no symbol naming hook exists. `ControlFlow.Build(image, base, entry, symbols, seeds)` already takes a `SymbolTable?` for annotations; the strategy of taking names from the sym file is the decompiler's to add. |
| **The seam's debug wire (S6, #431)** | `src/TheST.Emulator/Seam/DebugProjections.cs` + `Seam/Commands.cs`, witnessed by `check-seam-debug` (39 `  ok  `, "the five verbs and five projections over a fake transport"). **No `ReverseC` reference exists outside `Analysis/`** — the PC → reversible-C statement view is new work. |
| **The project shape** | `Analysis/Kit.cs` `init` writes `disks/ decl/ src/ assets/ analysis/ skills/ project.json verify`; `ProjectDocument.Open(dir)`; `compile --verify <project>`; the manifest JSON `the-st/reversec/1`. |
| **The witnesses and the bar** | `check-reversec` **84 `  ok  `** (section 9: the #460 shapes), `check-disasm` 50, `check-volume` 60, `check-st-calls` 45, `check-layers` 16, seam 23 / 39 / 21 / 38; `src/TheST.Machine` hash `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` (must not move). |
| **Design** | `design/analysis-toolchain.md` §5.3 (code/data gate, closure, relocation-slot rule), §5.5/§7.3 (the decompiled project, `init`, `verify`), §7.1 (the CLI verbs), §9 (witness rows), §10 (the 33/33 breadth). |

## §2 — the asks, in the order to take them

The ticket's six deliverables, split into mechanisms with a **witness** each (a literal or a generated
artefact, never a committed binary unless the deliverable *is* the shipped project — see §2.4).

### 2.1 The code/data split on the real ROM

Make the CFG cover EmuTOS at scale: run the symbol table's text addresses as **seeds** (1 192 `T`
rows; only those inside the image), and/or the vectors the stub installs (0xE00074, 0xE00088). Report
the coverage: code / data / unknown bytes, the function count, the jump tables, the unknown bytes
listed with address and reason (not hidden). No linear sweep; the CFG's rules stay
(entry + seeds + leaders, `EncodesExactly`, the trial-decode gate).

**Witness:** the coverage census printed and the unknown count re-taken (a `check-*` row or the
census in a heavy witness — say which). The entry-only reading is §0's `1 5 5 / 40 / 262104`.

### 2.2 The decompiled EmuTOS project

A **ROM manifest variant** (load base `0x00E00000`, no PRG header — the image's own bytes are TEXT,
no DATA segment, no relocation stream, no symbols appended) and the decompiler path for it:
`decompile <rom> --base 0x00E00000 --symbols etos256uk.sym [--src etos256uk.src]` (or a `rom` verb).
Naming: a symbol at a recovered function entry names the function; a data symbol names the data
piece; RAM sysvars (addresses `< 0xE00000`) must not seed or name anything in the image. Spec:
determinism (same bytes in → same project bytes out). Two things to settle in the code and the design
doc, not left to the session: what the manifest calls the image's first 28 bytes (its own
vector/header words) and how `compile --verify` compares them.

**Witness:** `compile --verify` on the decompiled JSON and on the `init` directory exits 0; the
rebuilt ROM's **sha256 equals the image's** (262 144 bytes); two decompiles byte-identical; the
census prints statements, tiers, functions, data bytes, symbols resolved, unknown bytes.

### 2.3 The gate on the real thing

The witness `check-emutos-reversible` (new row in `tools/validation-harness/Program.cs` and
`scripts/validate.sh`): load the ROM, decompile, compile, compare (both the plain decompile and the
symbol-named project), print the census inside a **stated time budget**; the record says whether the
row is in `validate.sh` or is a heavy witness. Keep it a single command a session can re-run.

### 2.4 Shipped with the emulator

Generate the project as an artifact (a build/package step or a release payload, regenerated by a
tool, never hand-edited), with its licence notice — **EmuTOS is GPL-2 (`roms/emutos-1.4/LICENSE.txt`);
the decompiled project derived from the ROM inherits it — confirm distribution terms with the owner
before shipping it** — a README and the project document; the emulator build can carry it embedded
or beside the ROM (sized/compressed sensibly; give the numbers).

**Witness:** the artifact exists, its size and sha are quoted, a rebuild regenerates it
byte-identically; the licence notice is in the payload.

### 2.5 Stepping into the metal

On the seam's debug surface (#431): the PC resolves into the reversible C project — address →
function name and statement line (each statement line carries its address); a step sequence across a
trap entry (trap #1/#13/#14, an interrupt, an `rte` into the VBL handler) lands in the TOS function's
reversible-C statement; address ↔ line is a bijection over the project's statements; the view names
no host path.

**Witness:** `check-metal-step` (or rows in `check-seam-debug`): at a TOS function address the
project answers the function name and its statement; a step across a trap entry moves the PC into
the TOS C statement; the bijection row. Quote the seam check's count before/after.

### 2.6 The short doc

How the ROM was decomposed, what is verified (sha256, census), what is not known (unknown bytes,
the licence decision).

**Landing order:** 2.1 (seeds + coverage) → 2.2 (ROM manifest + naming + `--symbols`) → 2.3 (the
gate) → 2.5 (the seam view) → 2.4 (the shipped artifact, after the owner's licence word) → 2.6.
Hold 2.4 until the owner answers the licence question; the rest can land without it.

## §3 — the bar to reproduce

Readings on `f29b730f`, clean tree, `TMPDIR=/opt/data/cache/scratch-447` (nothing of yours running):

| witness | reading on `f29b730f` |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors |
| `dotnet build tools/validation-harness -c Debug` | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` |
| `check-disasm` | PASS — 50 `  ok  ` |
| `check-volume` | PASS — 60 `  ok  ` |
| `check-reversec` | PASS — **84 `  ok  `** (may grow by the S9 rows: quote both counts) |
| `check-st-calls` | PASS — 45 `  ok  ` |
| `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` | 23 / 39 / 21 / 38 `   ok `, stay green (may grow for 2.5: quote both) |
| `scripts/validate.sh` / `scripts/cpu-shape-check.sh` | **not owed**: analysis only — `src/TheST.Machine` does not move |
| `src/TheST.Machine` | `git ls-tree -r HEAD -- src/TheST.Machine \| sha256sum` = `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99`, `git diff --stat f29b730f HEAD -- src/TheST.Machine` empty |
| the subject | ROM 262 144 bytes; `.sym` 1 695 lines (T 1 192 / D 95 / B 408); entry-only CFG 1 function / 5 blocks / 40 code bytes / 262 104 unknown |

## §4 — traps

1. **The ROM's base is `0x00E00000`, not the ticket's `0xFC0000`.** The `.sym` is 0xE00000-based
   (`__text` 0x00E00000, `_main` 0x00E00030) and the image's first word `602E` is `bra.s` to 0xE00030
   at file offset 0; `emutos.ld` sets `ROM_ORIGIN 0x00e00000` for the 256K build. Settle it from the
   image's own bytes before hard-coding; say in the record which reading landed and why.
2. **The image is not a PRG.** `PrgFile.Parse` refuses it (`$601A` expected); `Decompiler.Decompile`
   throws `ReverseCException`; `Manifest.FromPrg` is PRG-only; `ControlFlow.RelocatedSeeds` reads
   PRG relocation offsets. A ROM path is a second manifest shape, not a flag on the PRG one.
3. **The entry walk stops after 40 bytes** at 0xE00070 (the stub installs handlers at `$10` 0xE00074
   and `$8` 0xE00088, does `reset`, then `movec`/`4E7B` words that are not 68000): 1 192 `T` symbols
   are the seeds that actually cover the ROM. Two of the installed handler addresses (0xE00074,
   0xE00088) are worth checking against the `.sym`.
4. **The `.sym` mixes ROM and RAM names**: 1 199 of 1 695 lines are 0x00E0xxxx (ROM), the rest
   low-memory/RAM (`_v_bas_ad` 0x44E, …). A name at an address outside `0x00E00000..0x00E3FFFF`
   must not seed the CFG nor name a data piece; count "symbols resolved" on ROM addresses only.
5. **`Project.Verify`'s four segments are the PRG's** (header, TEXT, DATA, relocations): a ROM
   manifest's comparison is the whole image (262 144 bytes) — do not fake a PRG header to reuse the
   four-segment gate.
6. **GPL-2**: the decompiled project derived from EmuTOS inherits the licence; the owner's word is
   the condition for shipping (§2.4). Do not ship before he answers.
7. **`dotnet build TheST.sln` does not rebuild `tools/validation-harness`** — build the harness
   project explicitly before quoting any check count.
8. **The Machine does not move** — analysis only: prove by the hash and the empty diff, not by
   quoting the gate.
9. **A count derived from a directory glob ages**: if you add a section to `CheckReverseC.cs` or a
   new `Check*.cs`, patch every brief that quotes the old count in the same docs pass.
10. **Instrumentation never rides into a commit**; log scratch runs under
    `/opt/data/cache/scratch-447`. The `#460` scratch probe
    (`/opt/data/cache/scratch-460/coverage`) is the 33-PRG sweep's copy — repoint a copy for a ROM
    run, do not edit the 443 probe.

## §5 — reading list

- **#447** (the body and its six deliverables), **#431** (S6, the seam's debug verbs and projections),
  **#429** (the reversible C), **#460** (`docs/handoffs/the-st-460-after-real-prg-roundtrip.md`:
  the code/data gate, the instruction closure, the relocation-slot rule), **#456** (cfg's seeds vs
  the decompiler's gate), **#461** (catalogue rows, packed-Pea sugars), **#425** (the map: S9 is
  the last slice).
- **`design/analysis-toolchain.md`** §5.3 (the decompiler's gate and the compiler's rule), §5.5
  (the decompiled project shape), §7.1 (CLI verbs), §7.3 (`init`/`verify`), §9 (witness rows),
  §10 (the measured breadth).
- **The reversible C**: `src/TheST.Emulator/Analysis/ReverseC/{Decompiler,Compiler,Project,RoundTrip,Lowerer}.cs`
  — `Decompiler.Decompile` / `GateSeeds` / `Reachable`, `Manifest` (fields and `FromPrg`),
  `Compiler.CompileCore` / `WriteHeader`, `RoundTrip.Verify`, `ProjectDocument.Open`.
- **The CFG and symbols**: `src/TheST.Emulator/Analysis/Disassembly/ControlFlow.cs`
  (`Build(image, base, entry, symbols, seeds)`), `Analysis/Annotations/SymbolTable.cs`
  (`LoadFile`, `FindByAddress`), `Analysis/Cli.cs` (`cfg`, `disasm --symbols`, `decompile`).
- **The seam**: `src/TheST.Emulator/Seam/DebugProjections.cs`, `Seam/Commands.cs`;
  `tools/validation-harness/CheckSeamDebug.cs`.
- **The ROM**: `roms/emutos-1.4/etos256uk.img` (262 144 bytes), `etos256uk.sym` (1 695 lines),
  `etos256uk.src` (1 705 lines), `emutos-src-1.4.tar.gz` (`emutos.ld` `ROM_ORIGIN`, `bios/vectors.S`,
  `bios/startup.S`), `LICENSE.txt` (GPL-2).
- **The witnesses**: `tools/validation-harness/CheckReverseC.cs` (sections 1–9), `CheckDisasm.cs`
  (section 4: the real `.sym`/`.src`), `CheckSeamDebug.cs`.

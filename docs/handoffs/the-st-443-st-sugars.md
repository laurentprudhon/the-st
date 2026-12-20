# #443 — S8: the Atari ST standard library, part 2 — tier-3 sugars with one fixed lowering

**Session brief, written 2026-12-20 on the owner's host (WSL) by #442's closing session, after S7
landed** (code `eec52f70`, `beb45796`; base `2c8ae0c5`, the merge of #457). Readings taken on
**`beb45796`** (sources unchanged between `2c8ae0c5` and `beb45796`). Ticket **#443** is open and
unblocked: #442 (the catalogue) and #429 (the reversible C) have landed. Siblings: **#447** (S9,
the metal in reversible C) is unblocked; **#456** (the CFG's relocated-pointer seeds) is small,
independent and analysis-only; #441 is deferred by the owner.

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 443-st-sugars /opt/data/the-st-wt/443-st-sugars origin/main
cd /opt/data/the-st-wt/443-st-sugars

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-443
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh | grep -c '   ok '    # 16
$H check-disasm   | grep -c '^  ok  '              # 50
$H check-volume   | grep -c '^  ok  '              # 60
$H check-reversec | grep -c '^  ok  '              # 48
$H check-st-calls | grep -c '^  ok  '              # 45
$H check-reversec | tail -1                        # reversec PASS — the reversible C ... (the round-trip gate)
$H check-st-calls | tail -1                        # check-st-calls PASS
```

The numbers were taken on `beb45796`; re-take them on the tip you cut the worktree from (the
worktree's base is the merge that landed #442's docs, whose sources are `beb45796`). The catalogue
is data in `TheST.Emulator.Analysis.Annotations` and readable through the CLI:
`dotnet run --project tools/analysis-cli -- library calls|registers|vectors [--family <F>]`.

## §1 — what the tree hands you

| the ticket's bullet | the tree today on `beb45796` |
|---|---|
| **The catalogue (#442, landed)** | `Analysis/Annotations/TrapTable.cs`: **174 rows** (GEMDOS 43, BIOS 12, XBIOS 47, AES 54 = 52 calls + entry 200/201, VDI 18 = 17 calls + entry 115), each with `Signature`, `Arguments` (human text: `sp+0: selector.w, sp+2: handle.w, …`; AES/VDI: `d0.w=200/201/115`, `d1.l=&AESPB/VDIPB`, array fields), `Result`, `Clobbers`, `Provenance`; four `TrapConvention` rows; `Find(trap, selector)` and `Find(trap, family, selector)`. `Analysis/Annotations/HardwareRegisters.cs`: **89 register rows** with `Family`, `Direction`, `Fields`, `Source`, `Reset`, `Provenance`; `PsgRegisters` (16), `MfpSources` (16), `MfpRegisters` (24); `Find` (narrowest), `DecodeValue(address, value)`, `MfpSourcesEnabled/Cleared`. `Analysis/Annotations/VectorTable.cs`: **79 rows** with `Source`/`Enable`/`Ack`/`Handler` and `LowMemoryMap.HandlerConvention`. CLI `library [calls|registers|vectors] [--family <F>]`. Witness `check-st-calls` PASS **45 `  ok  `**. |
| **The trap #2 reading** | `d0.w` is the **entry opcode** (200/201 AES, 115 VDI); the function code is `control[0]`/`contrl[0]` in the block at `d1.l` (EmuTOS `aes/gemdosif.S`, `aes/gemsuper.c`, `aes/gsx2.c`). AES/VDI call argument lists vary and have no single fixed lowering — the ticket says so; keep them raw. |
| **The reversible C (#429, landed)** | `Analysis/ReverseC/`: `Model.cs` (types, AST, machine objects), `Parser.cs`, `LoweringTable.cs` (78 rows, `LoweringTier { Operator, Intrinsic, Sugar }`, `SugarForms` column; tier 3 = "a structured sugar over the branch intrinsics (the compiler's, never the decompiler's)"), `Lowerer.cs` (`LowerSugar` at line ~1030 handles the existing tier-3 branch sugars: `if (cc) goto L;`, `b<cc>_s/_w`, `db<cc>(dNw, L)`), `Decompiler.cs` (emits tier-1 operators and tier-2 intrinsics only; #429's ruling), `Compiler.cs`, `Project.cs` (`Census(Instructions, Tier1, Tier2, Tier3, Families)`, `ProjectDocument`), `RoundTrip.cs`. CLI: `decompile <prg> [--base]`, `compile --verify <project>` (exit 1 on `equal:false` or `ok:false`). |
| **The witnesses** | `tools/validation-harness/CheckReverseC.cs`: 48 `  ok  ` rows, including the totality sweep of all 45 815 non-illegal first words (Decompiler.RenderStatement -> Lowerer.LowerStatementText at one address must come back identical) and the round-trip gate on a literal fixture PRG; `CheckStCalls.cs`: 45 `  ok  ` rows over the catalogue sites. New sugar rows may go in either check (the ticket allows `check-reversec` rows or `check-st-calls`); each check's printed `ok` count is the count. |
| **The design** | `design/analysis-toolchain.md` §5.2 (the language: tier 1 exact-byte operators, tier 2 mnemonic intrinsics, tier 3 structured sugars; #429 landed 56 fixture instructions — 26 tier 1, 30 tier 2, 36 families), §5.3 (decompiler and compiler), §5.4, §10 (`unknown` Whether the sugar classes — TOS calls and machine idioms — are emitted by the decompiler by default (#443, S8): #429's ruling is no sugars from the decompiler; ... the owner's call). Lines 76-77: the decompiler emits tier 1/2 only; "the tier-3 sugars live in the compiler for the agent, and the gate judges" them. |
| **The layering rule** | `TheST.Host → TheST.Emulator → TheST.Machine`; `scripts/check-layers.sh` 16 `   ok `; the sugar registry and the templates are Analysis data in `TheST.Emulator`; no `TheST.Machine` change (analysis-only ticket, proven by hash — §3). |

## §2 — the asks, in the order to take them

### A1 — the sugar registry keyed by catalogue row

- A registry (in `Analysis/Annotations` or beside the lowering table — one authority, not a second
  fact store) keyed by the catalogue row: an **OS call** sugar (GEMDOS/BIOS/XBIOS rows whose
  argument layout and convention give exactly one fixed pattern: pushes + `trap #n` + stack
  adjust) and a **machine idiom** sugar (a hardware register row with its value fields:
  `psg_select(r)` = `move.b #r,$FF8800`; `psg_write(r, v)` = select + `move.b v,$FF8802`; a palette
  register write = `move.w #word,$FF8240+2*i`; a shifter mode write = `move.b #mode,$FF8260`;
  `mfp_enable(source)` = the IER/IMR bit write; the vector subscribe = the two-long move of the
  handler into the vector; the PSG `rte` wrapper; the VBL-queue install — each **only if** a
  literal fixture proves the fixed pattern).
- Each entry: name, signature / argument binding, fixed lowering template, and the matcher the
  decompiler alone uses. **A sugar whose catalogue row is missing, or whose bytes vary (a read in
  a different register, a different instruction order, a different EA size — `abs.w` vs `abs.l` —
  or immediate width), stays raw statements and is named a refusal**, never guessed.
- The catalogue's `Arguments` field is human-readable text; bind the sugar's arguments from the
  same facts (extend the row with structured argument words if needed — data in the existing
  tables, not a second store, and no prose parsing as the compiler's contract).

### A2 — the compiler

- Lower a *call statement* or a *machine-idiom statement* to its template with the arguments bound
  per the row; the template's bytes must be exactly what the encoder/`Lowerer` produces for the raw
  statements it replaces (tier-3 lowering goes through `InstructionEncoder` and the existing
  lowering core, one statement per instruction, no optimisation, no peephole, no folding).
- A sugar name with no template, a missing argument, or an argument whose type/size cannot bind
  is a **named compile error at its line** (the round-trip report's `first` mismatch format is the
  model).
- Wrapper naming stays the default route (`jsr(gemdos_lseek)`, `jsr(psg_init)`,
  `jsr(mfp_install)` — zero byte change, the gate proves the rename); sugars exist for inlined
  sites.

### A3 — the decompiler

- Emit a sugar **only** when the bytes match its fixed lowering; otherwise the raw tier-1/tier-2
  statements stay (annotated by #442's listing facts, never rewritten).
- **Whether the decompiler emits these sugar classes by default is the owner's call** (#429's
  ruling was no sugars from the decompiler; design §10 names this ticket's design question). Ask
  him with the census numbers and the two options (default-off with explicit emission vs
  default-on where a pattern matches) before wiring a default; either way the round-trip gate is
  the judge and the census reports the tier-3 count and which classes were emitted.

### A4 — the census and the gate

- `Census` already prints `tier3`; make it count the new sugar classes too and report which
  classes were emitted (OS calls vs machine idioms) — a report, not a hidden assertion.
- The totality sweep (`45 815` non-illegal first words identical after the Decompiler/ Lowerer
  pass) must stay green: the sweep is the check-in-five-seconds oracle for any
  reader/encoder/decompiler change.

### A5 — the witness

- New rows in `check-reversec` (or `check-st-calls`): literal GEMDOS/BIOS/XBIOS trap sequences and
  literal chip-access sequences (a PSG select/write pair, a palette write, an MFP enable/ack, a
  vector install) compile to the semantic sugar **and back to the same bytes**; a non-matching
  sequence stays raw and the gate still passes; a sugar name with no fixed lowering is a named
  compile error at its line; #429's sweep row is unaffected; the census prints tier 3.

## §3 — the bar to reproduce

| witness | reading on `beb45796` |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` |
| `check-disasm` | PASS — 50 `  ok  ` |
| `check-volume` | PASS — 60 `  ok  ` |
| `check-reversec` | PASS — 48 `  ok  ` (may move by deliberate new sugar rows: quote both counts) |
| `check-st-calls` | PASS — 45 `  ok  ` (may move if you add rows there: quote both counts) |
| `check-seam` / `check-seam-debug` / `check-boot-image` / `check-input-post` | 23 / 39 / 21 / 38 `   ok `, stay green |
| `src/TheST.Machine` | unchanged: `git ls-tree -r HEAD -- src/TheST.Machine \| sha256sum` = `3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` (the base's), `git diff --stat <base> HEAD -- src/TheST.Machine` empty |

Analysis only: by the owner's ruling the full `scripts/validate.sh` gate and the shape check are
not owed while `src/TheST.Machine` does not move; prove it by the hash and the non-Analysis diff.

## §4 — traps

1. **One sugar, one fixed lowering.** No optimisation, no peephole, no "recognition" of a call or
   chip idiom the compiler cannot reproduce byte for byte; where the original's bytes vary (read
   in another register, different order, `abs.w` vs `abs.l`, immediate width), the site stays raw
   and **annotated**, never rewritten. The round-trip gate decides each match.
2. **AES/VDI have no single lowering** (variable block arrays, entry opcode `d0.w` 200/201/115,
   function code in `control[0]`/`contrl[0]`), and Line-A/callbacks neither — keep them raw; the
   catalogue rows exist for the annotations and the agent. A trap #2 site resolved by
   `Annotator` is the entry row, not the function.
3. **The catalogue is the authority and it is data.** Read names, signatures, argument/stack
   locations, clobbers and value-field meanings from `TrapTable`/`HardwareRegisters` (and the
   `library` verb); do not copy them into a parallel list in the sugar registry or the check. A
   missing row is a named refusal, not a guess.
4. **The checks' `  ok  ` counts are their sources'**, not the last run's: `check-reversec` 48 and
   `check-st-calls` 45 at `beb45796`. Run each check after its last edit and quote that run; a
   new row moves the count, and the briefs/design/record quoting the old count must be patched in
   the same docs pass.
5. **The decompiler's default emission is the owner's call** — #429 ruled no sugars from the
   decompiler; put the question with the census numbers, do not decide it in code.
6. **`compile --verify`'s exit is gated on both `"equal":false` and `"ok":false`** (`Cli.Run`), and
   a compile refusal has no `equal` field; a named compile error must carry its statement's line
   and address (the `RoundTripReport.First` shape).
7. **Instrumentation never rides into a commit** (an ablation switch, a temporary print or walk);
   log to `/opt/data/cache/scratch/443`, revert before the commit that keeps the finding.
8. **Machine untouched**: no `src/TheST.Machine` change, no `research/vendor` change; prove by
   the hash and the empty diff.

## §5 — reading list

- **#443** (the body and the sugar examples), **#442** (the catalogue, landed: brief
  `docs/handoffs/the-st-442-st-library.md`, record `docs/handoffs/the-st-442-after-st-library.md`),
  **#429** (the reversible C), **#425** (map), **#447** (the next consumer), **#456** (the CFG
  pointer seeds, parallel alternative).
- **`design/analysis-toolchain.md`** §5.2 (the statement language and tiers), §5.3 (decompiler and
  compiler), §5.4, §7.1 (`library` verb), §10 (the owner's default-emission question).
- **The reversible C**: `src/TheST.Emulator/Analysis/ReverseC/{Model,Parser,LoweringTable,Lowerer,Decompiler,Compiler,Project,RoundTrip}.cs`;
  `Lowerer.LowerSugar` (tier 3 today: branch sugars) and `Census`.
- **The catalogue**: `src/TheST.Emulator/Analysis/Annotations/{TrapTable,HardwareRegisters,VectorTable}.cs`,
  `Annotator.cs`, `Cli.LibraryVerb`, `tools/analysis-cli`.
- **The witnesses**: `tools/validation-harness/CheckReverseC.cs` (sweep, round-trip, mutations),
  `CheckStCalls.cs`, `Program.cs`, `scripts/validate.sh`.
- **The chip sources** for verifying a machine idiom's bytes: `src/TheST.Machine/Chips/*` and
  `design/` (video, timers-and-events, disk-path, input-path, sound-path, blitter); EmuTOS 1.4
  source `roms/emutos-1.4/emutos-src-1.4.tar.gz` for the TOS call sequences.
- **The skills**: `the-st-analysis-toolchain` (the reversible C contract, the lowering rules, the
  envelope), `the-st-handoffs` (landing rules), `the-st-68000-core` (decode families if a fixture
  word misbehaves).

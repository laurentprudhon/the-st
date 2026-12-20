# #431 — S6: the agent's kit and the seam's debugger wire

**Session brief, written 2026-12-20 on the owner's host (WSL) after #430 S5 landed.** Readings taken on
`80c14286` (the #440 merge; #430's code commit `a015e887` adds `check-assets`/`check-input-map` and the
debugger's vector-value read); the docs commit that adds this file carries the #430 record and the closing
brief only. Ticket **#431** is open and unblocked: S1 #426, S2 #427, S3 #428, S4 #429 and S5 #430 have
landed. Parallel alternatives: **#442** (S7, the Atari ST standard library part 1 — the TOS call and
register catalogue, unblocked, filed 2026-12-20). **#443** (S8) waits on #442; **#447** (S9, the metal in
reversible C) waits on S6; **#441** (reversible assembly) is deferred by the owner. #430's residues: **#450**
(STE DMA sound capture) and **#451** (PSG channel anchor writers).

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 431-agent-kit /opt/data/the-st-wt/431-agent-kit origin/main
cd /opt/data/the-st-wt/431-agent-kit

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-431
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh | grep -c '   ok '   # 16
$H check-seam | grep -c '   ok '               # 23
$H check-input-post | grep -c '   ok '         # 38
$H check-boot-image | grep -c '   ok '         # 21 (the TOS half is a documented skip without TOS162_DIR)
```

The numbers above were taken on `80c14286`; re-take them on the tip you cut the worktree from.
`tools/analysis-cli` exists with ten verbs (`survey`, `files`, `extract`, `prg`, `disasm`, `cfg`,
`decompile`, `compile`, `assets`, `keys`) and no `run`/`session`/`init`; `.hermes/skills/` holds three
skills (`the-st-68000-core`, `the-st-perf-measurement`, `the-st-research-studies`) and no
`the-st-disk-analysis`; the seam's `Commands.Names` has thirteen names and none is a `debug-*` verb;
`ProjectionSource.Kinds` has seven kinds and none is `debug-*`; `check-seam-debug` does not exist.

## §1 — what the tree hands you

| the tree today | where |
|---|---|
| **The CLI** (`Cli.Run(args, TextWriter)`, callable in-process): ten verbs and their one-object JSON envelope (`ok`, `verb`, payload), exit 0/1, `--out <file>` (payload file, except `extract` where `--out` is a directory), stable key order, no timestamps or host paths; errors `{"ok":false,"error":"...","where":"..."}`. `tools/analysis-cli` is the thin Exe; `analysis-cli` is in `TheST.sln`. | `src/TheST.Emulator/Analysis/Cli.cs`, `Assets/AssetsCli.cs`, `Inputs/KeysCli.cs`, `tools/analysis-cli/` |
| **The analysis libraries**: `Volume` (FAT12 walk, extraction, diagnostics), `PrgFile` (header, TEXT/DATA, DRI symbols, relocation stream, `ApplyRelocations`), `ControlFlow.Build` (`Cfg` with functions/blocks/edges/jump tables/coverage), `Disassembly` + `InstructionEncoder`/`InstructionReader`, `Annotations/{TrapTable,HardwareRegisters,VectorTable,LowMemoryMap,SymbolTable}`, `ReverseC` (`Decompiler.Decompile(prg, base)`, `Compiler.Compile(project)`, `RoundTrip.Verify`, `ProjectDocument`), `Assets` (planar screen/palette, masked sprites, tiles, PNG, PSG capture, SNDH, RSC), `Inputs` (input map, key injection). | `src/TheST.Emulator/Analysis/` |
| **The live views and the observer**: `MachineDebugger(Engine, MachineView)` with `RunTo`, `StopWhen`, `Cpu`/`Memory`/`Disk`/`Input`/`Video`; `InputView.Ledger` (`InputLedger`: `Bytes`, `Reads`, `Vectors`); `VideoView` (`CommittedFrame`, `Palettes`, `DecodePlanar`); `MemoryView` (`Dump`, `Words`, `Cell`, `ScreenBase`); `Source` of the machine's read-only surface `MachineView` (`Instant`, `Cpu`, `Video`, `Memory`, `Wire`, `Log`, `ReadByte/ReadWord`). | `src/TheST.Emulator/Debugger/`, `src/TheST.Machine/MachineView.cs` |
| **The seam**: `Messages.cs` (the text message codec, `SeamText`, `SeamEvent`, request/response shapes), `Commands.cs` (`CommandSet`, `Names` = thirteen verbs: `power`, `pause`, `resume`, `reset`, `step-instruction`, `run-ticks`, `monitor`, `boot-image`, `port0`, `port1`, `volume`, `disk-insert`, `disk-eject`; `Run(name, argument)` → `CommandResult`), `Projections.cs` (`ProjectionSource`, `Kinds` = `screen-geometry`, `machine-identity`, `status`, `drive-views`, `keyboard-table`, `store`, `images`; `Answer(kind)` → JSON), `SeamSession.cs` (the session: hello, commands, projections, `post`, `Receive` — what the page speaks), `Host/MachineHost.cs` (`PowerOn`, `Tick`, `MachineTime`, `IsPaused`, …), `Host/FrameMailbox.cs`, `Host/FrameWire.cs`. No `debug-*` verb or projection exists. | `src/TheST.Emulator/Seam/`, `src/TheST.Emulator/Host/` |
| **The layering**: `TheST.Host → TheST.Emulator → TheST.Machine`; no product project references a tool; the CLI project references `TheST.Emulator` only; no package; `net11.0`. The seam's payloads are built from Emulator types only — no `TheST.Machine` type crosses the seam surface (ADR 0016 §2); `check-layers.sh` has 16 rows and `check-input-view`'s reflection row asserts the no-Machine-type rule for views. | `scripts/check-layers.sh`, `TheST.Emulator.csproj`, `tools/analysis-cli/analysis-cli.csproj` |
| **The skills**: `.hermes/skills/README.md` (the project's own skill rule: a procedure goes in a skill, a fact about the machine in `design/`/`research/`; one rule per bullet with its reason; no dates/PR numbers; the profile copy and the repo copy are two copies of one text, edit both) and three skills (`the-st-68000-core`, `the-st-perf-measurement`, `the-st-research-studies`). The `the-st-disk-analysis` skill does not exist. | `.hermes/skills/` |
| **The host's spool of the owner's images**: `/opt/data/the-st/store/` holds the owner's own `.st`/`.stx`/`.msa` images under hashed names (the host's spool, not this repo's to commit; the design's `disks/` are the owner's own and never in `the-st`). The end-to-end run needs one of them — ask the owner which image is the subject, or take one already in the spool and name it by its hash. | `/opt/data/the-st/store/` |
| **The witnesses and their rows**: `check-seam` (H4: a recorded session of commands, projections and a frame, decoded without a socket), `check-input-post` (#232: the seam's `post` as machine input, TOS's ring), `check-boot-image` (#295), `check-layers.sh`. | `tools/validation-harness/{CheckSeam,CheckInputPost,CheckBootImage}.cs`, `scripts/validate.sh` |

## §2 — the ticket's asks, in order

The ticket's two questions are settled by the design's own words: the envelope and determinism are
`design/analysis-toolchain.md` §7.1 (one JSON object, exit 0/1, `--out`, byte-stable, no host paths) and the
seam's debug wire is §8 (five verbs in the same command form, five projections as pure functions of a
sample, no `TheST.Machine` type crossing the seam). Build them in this order — the CLI's `run`/`init` want
the debugger views that exist; the report wants them all:

### A1 — the CLI's remaining verbs (design §7.1): `run`, `session`, `init`

- `run <image>` — boot the image in the machine with a condition (a break descriptor and/or an instant) and
  answer the phase map from the debugger's sector ledger, with dumps at breakpoints. The pieces exist:
  `Machine` + `MachineDebugger` (`RunTo`, `StopWhen`, `Disk.Ledger`), `DiskView`'s sector ledger
  (`SectorReadRow`: instant, track, side, sector, DMA address, PC, drive, command, multiple).
- `session` — the session store for an image: `show`, `lint` (evidence), `merge`. Define the store's file
  shape under the project (deterministic JSON), or scope it to what the evidence rule (§5.6) needs: the
  names a session proposes, each with its body fact.
- `init <dir>` — create the decompiled project's shape (§7.3): `disks/`, `project.json` (original PRG hash,
  base, header fields), `src/`, `decl/` (`machine.h`, structs, placed globals and functions), `assets/`,
  `analysis/`, `skills/` (the `the-st-disk-analysis` skill copied), and a `verify` command that runs
  `compile --verify` over the project. Nothing of the emulator is vendored; the project depends on
  `analysis-cli` only.

### A2 — the skill `the-st-disk-analysis` (design §7.2, §7.4)

- `.hermes/skills/the-st-disk-analysis/`: the end-to-end process (§7.4's eight steps) with the commands of
  §7.1, and the references it loads: the reversible-C grammar and lowering rules, the evidence rule for
  names (§5.6 — a name is proposed only with the body fact that supports it), the study's §5 pitfalls
  (relocation `1` bytes, desync-augmented censuses, decimal XBIOS selectors, `_dskbuf`), the per-step
  recipes and the reading order.
- Written for an agent that has the CLI on its path and the web to search. Follow `.hermes/skills/README.md`:
  one rule per bullet with its reason, no dates or PR numbers; keep the profile copy and the repo copy the
  same text (the profile copy is what `skill_view` loads).

### A3 — the seam's debug verbs and projections (design §8)

- Verbs, in `Commands.cs`'s form (`Run(name, argument)` → `CommandResult`), each with its refusal by name:
  `debug-break` (descriptor from the closed set: `time:<instant>`, `chip:<i>:<n>`, `pc:<addr>`,
  `mem:<addr>`, `record:<wire>` — a condition on the engine, answered with the paused state and the instant),
  `debug-break-clear` (clears the condition pause, answers the paused state), `debug-mem` (`<addr>:<len>` —
  bytes and per-cell history), `debug-poke` (`<addr>:<hexbytes>` — accepted only while paused, refused with
  the reason otherwise), `debug-disasm` (`<addr>:<count>` — the next instructions' text, addresses, words).
  The machine's condition API is `Engine.BreakWhen`/`RunUntil`, `Breaks` factories
  (`AtTime`, `AtPc`, `MemoryChanges`, `Record`, …) and the settled-poke rule of
  `design/system-control-unit.md`.
- Projections, in `Projections.cs`'s form (request/response, not per-frame): `debug-state` (powered, the host
  pause, the condition pause, where it stopped, machine time, frame count), `debug-cpu` (registers, SR, PC,
  next instruction text + words, stack top), `debug-mem` (a window around an address, words and history),
  `debug-disk` (FDC registers, both drives, the last sector-ledger rows), `debug-input` (the last keyboard
  ACIA bytes with instants and reading PCs; the installed vectors). Every payload is built from Emulator
  types only — no `TheST.Machine` type crosses the seam (ADR 0016 §2; `check-layers.sh`).

### A4 — `check-seam-debug` (the witness)

- `tools/validation-harness/CheckSeamDebug.cs`, dispatched from `Program.cs`, a row in `scripts/validate.sh`
  after `check-seam`. Over a fake transport (as `check-seam` does: no socket, no timer, no page): the five
  verbs and five projections round-trip, each refusal answers its own reason (a poke while running; an
  unknown descriptor; a malformed argument), every payload names no host path, and the reply shapes are
  stable across two runs. Own printed `ok` count.
- The **end-to-end report**: an agent's run on one of the owner's own disks — survey, phase map, decompiled
  C, `compile --verify` equal, assets, key map — recorded in the decompiled project's `analysis/` and in the
  after-record (the image is the owner's and is not committed to `the-st`); the decompiled project compiles
  equal after the run (`verify` passes).

## §3 — the bar to reproduce

| witness | reading on `80c14286` |
|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 warnings, 0 errors |
| `scripts/check-layers.sh` | 16 `   ok ` |
| `check-seam` | PASS — 23 `   ok ` |
| `check-input-post` | PASS — 38 `   ok ` |
| `check-boot-image` | PASS — 21 `   ok ` (the TOS half is a documented skip without `TOS162_DIR`) |
| `check-assets` / `check-input-map` | 54 / 26 `  ok  ` (#430's rows, stay green) |
| `check-seam-debug` | new PASS, rows = its own printed `ok` count |
| end-to-end report | an agent's run on the owner's disk recorded with the verified recompile |

S6 is a host/seam/CLI slice: `TheST.Machine` must not move. Prove it the same way #429/#430 did —
`git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` equal to the base's and
`git diff --stat <base> HEAD -- src/TheST.Machine` empty. S6 is a host/seam/CLI slice (no runtime code of
the machine moves), so by the owner's ruling the full `scripts/validate.sh` gate and the shape check are
not owed; if anything under `src/TheST.Machine` or the boot path does move, say so and run both, and quote
their stamps and both builds.

## §4 — traps

1. **No `TheST.Machine` type crosses the seam.** `ProjectionSource` and `CommandSet` take `MachineHost` and
   the Emulator's own types (`SeamText`, `MachineIdentity`, `FrameSnapshot`, …); a `usings TheST.Machine` in
   a seam payload is the failure `check-layers.sh` (the Host's row) and `check-input-view`'s reflection row
   exist to catch. Machine-side state is read through `MachineDebugger`/`MachineView` inside the Emulator.
2. **A condition pause and the host pause are two states.** `debug-break` sets an engine condition pause
   (`Engine.Paused`), `pause`/`resume` are the host loop's; `resume` clears a condition pause; `reset`
   refuses while paused (design §8's contract). `debug-poke` is accepted only while paused, between two
   batches, and refused with the reason otherwise; a poke that lands mid-instruction is a different machine.
3. **The views' ledgers are captured at the boundary, never reconstructed.** `MachineDebugger.RunTo` is the
   observation loop; calling `view.Cpu.PC` or `view.Memory` outside it reads the present, not the instant.
   A projection that needs a ledger row asks `MachineDebugger`'s view (the `InputLedger`/`Disk.Ledger`), not
   a second walk. (A vector install's value is read at the write's release boundary — #430's fix — quote it
   if your rows touch vectors.)
4. **The envelope is one object and byte-stable.** `Cli.Run` writes one JSON object with explicit key order
   (`JsonOut`), exit 0/1, no timestamps or absolute host paths; `--out` is stripped by the generic pre-parse
   for every verb except `extract` (where it is a directory). `debug-*` payloads repeat the rule: a path in a
   payload is a test failure, not a formatting choice.
5. **The fake transport is the witness, not a live socket.** `check-seam` records the wire messages, decodes
   them and compares every value; a `debug-*` request/response goes the same way (`Messages.cs`), and a
   refusal must be a named error in the envelope, not a thrown exception across the seam.
6. **`init` copies, never vendors.** The decompiled project gets the `the-st-disk-analysis` skill under
   `skills/` and depends on `analysis-cli` only — no emulator source, no packages; `verify` is one command
   (`compile --verify` over `project.json`).
7. **The owner's images stay out of `the-st`.** `disks/` in the decompiled project is the owner's own and
   never committed; the host's spool (`/opt/data/the-st/store/`) is git-ignored. The end-to-end report lives
   in the project's `analysis/` and in the after-record; note which image (hash or name) the run used.
8. **The skills are two copies of one text.** Editing `.hermes/skills/<name>/` alone leaves the profile copy
   (what `skill_view` loads) stale — the `README.md`'s rule; update both in the session.

## §5 — reading list

- **#431** (the ticket's questions, deliver and witness), **#425** (the map; S6's row and the S7/S8/S9 rows),
  **#430** and its after-record (`docs/handoffs/the-st-430-after-assets-and-inputs.md` — the CLI's envelope,
  the assets/inputs libraries the report calls, `PsgRecorder`'s boundary-observation pattern).
- **`design/analysis-toolchain.md` §7** (7.1 the verbs and envelope, 7.2 the skills, 7.3 the decompiled
  project, 7.4 the process), **§8** (the seam's debug verbs and projections), **§5.6** (the evidence rule
  for names), **§9** (the checks), **§10** (what is still open), **§11** (the slices).
- **The seam and the host**: `src/TheST.Emulator/Seam/{Messages,Commands,Projections,SeamSession}.cs`,
  `src/TheST.Emulator/Host/{MachineHost,FrameMailbox,FrameWire}.cs`, `scripts/check-layers.sh`.
- **The witnesses**: `tools/validation-harness/{CheckSeam,CheckInputPost,CheckBootImage}.cs`,
  `tools/analysis-cli/{Program.cs,analysis-cli.csproj}`, `tools/validation-harness/CheckSeam.cs`'s
  fake-transport pattern and `docs/handoffs/the-st-430-after-assets-and-inputs.md`'s CLI rows.
- **The skills rule**: `.hermes/skills/README.md` and the three skills beside it.
- **After landing**: write the after-record per the `the-st-handoffs` skill; the next slice is **#442 (S7)**
  (unblocked, parallel) or **#443 (S8)** once #442 lands; **#447 (S9)** waits on S6.

# #431 — S6: the agent's kit and the seam's debugger wire — closing state

**Executed and closed 2026-12-20.** Landed as **PR #455**, merge **`d4d1d927`**; the record is
`docs/handoffs/the-st-431-after-agent-kit.md` (read it first). Numbers below re-taken on `fc184af4`
(the rebased tip, sources identical to the merge); the cut was `1ba6379c` (docs-only above
`04955d1f`). Nothing in this file is a program any more — the work is done; what follows is the
tree as it stands and the residue that belongs to other tickets.

**Next ticket: #442** (S7) — the Atari ST standard library part 1, the call and register
catalogue. Its brief is **`docs/handoffs/the-st-442-st-library.md`**, written in the same docs
commit as this closing state. Its Half B is the chip-register vocabulary whose provenance is the
machine's own chip implementations; its Half A is the TOS call catalogue; it is unblocked.
Parallel alternatives and neighbours: **#443** (S8, sugars with one fixed lowering) waits on #442;
**#447** (S9, the metal in reversible C) was waiting on S6 and is now unblocked; **#456** (the
CFG's relocated pointer seeds, filed beside this ticket) is small, independent and analysis-only;
**#450** (STE DMA sound capture) and **#451** (PSG channel anchor writers) remain S5's residues;
**#452**'s remainder is a sibling session's branch (`452-3d-flicker`), not a brief here.

## §1 — what the tree hands you

| mechanism | where | census on `d4d1d927` |
|---|---|---|
| **The seam's debug verbs** | `src/TheST.Emulator/Seam/Commands.cs`, `Seam/Debug.cs` | `CommandSet.Names` = **18** (the five `debug-*` names: `debug-break`, `debug-break-clear`, `debug-mem`, `debug-poke`, `debug-disasm`); the closed break-descriptor set `time:`, `chip:`, `pc:`, `mem:`, `record:` parsed by `CommandSet.TryParseBreakDescriptor` |
| **The seam's debug projections** | `Seam/Projections.cs`, `Seam/DebugProjections.cs` | `ProjectionSource.Kinds` = **12** (the five `debug-*` kinds); `debug-mem` takes an optional window through the projection request's `arg` field; every payload is Emulator types only, no `TheST.Machine` type crosses the seam |
| **The host's observer wiring** | `src/TheST.Emulator/Host/MachineHost.cs` | a `MachineDebugger` created in `PowerOn`, `Tick`/`RunTicks` run through `RunTo`; `ConditionPaused` and `HostPaused` are two states; `resume` clears both; `reset` refuses while either holds; `ArmBreak`/`ClearBreak`/`ArmedBridge` one-shot |
| **The CLI's verbs** | `src/TheST.Emulator/Analysis/Cli.cs`, `Analysis/Kit.cs`, `Analysis/Session/SessionStore.cs`, `Analysis/Assets/AssetsCli.cs`, `Analysis/Inputs/KeysCli.cs` | **13** verbs: `survey`, `files`, `extract`, `prg`, `disasm`, `cfg`, `decompile`, `compile`, `assets`, `keys`, **`run`**, **`session`**, **`init`**; `compile` and `session --lint` exit 1 on a failure |
| **The session store** | `Analysis/Session/SessionStore.cs` | document `the-st/analysis/1` at `<store>/analyses/<id>.json`, `id` = sha256[0..16] of the image file; `show` / `--lint` (evidence rule, §5.6) / `--merge` (union by address+name, conflicts reported) |
| **The decompiled project** | `Analysis/Kit.cs` (`init`), `Analysis/ReverseC/Project.cs` | `init <dir> --prg <file> [--base] [--disks]` writes `disks/`, `project.json` (PRG sha256/base/manifest), `decl/machine.h`, `decl/declarations.c`, `src/statements.c`, `assets/`, `analysis/`, `skills/the-st-disk-analysis/`, executable `verify`; `ProjectDocument.Open(dir)` reads that shape |
| **The skill** | `.hermes/skills/the-st-disk-analysis/` (+ profile copy) | `SKILL.md` + `references/{reversible-c,naming-with-evidence,pitfalls,recipes}.md`; `README.md`'s table lists four skills |
| **The witnesses** | `tools/validation-harness/`, `scripts/validate.sh` | `check-seam-debug` is a row after `check-seam`: **39 `   ok`** (new); `check-seam` 23; `check-boot-image` 21; `check-input-post` 38; `check-reversec` 48; `check-volume` 60; `check-disasm` 50; `check-assets` 54; `check-input-map` 26; `check-layers.sh` 16 |
| **The analysis fixes** | `Analysis/PrgFile.cs`, `Analysis/Disassembly/InstructionReader.cs`, `Analysis/Disassembly/ControlFlow.cs`, `Analysis/ReverseC/Decompiler.cs` | relocation offsets are TEXT-relative; `InstructionReader.EncodesExactly` gates code in the straight-line walk; `Decompiler.DataPointerTargets`/`TrialDecodesToTerminator` gate relocated pointers to code |
| **The end-to-end record** | `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md` (outside the repo) | image `05a43357dff2f9ab.st`, never committed; project `verify` equal; 6 names proposed, 6 accepted |

`src/TheST.Machine` is untouched: `git ls-tree -r d4d1d927 -- src/TheST.Machine | sha256sum` =
`3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99`.

## §2 — the residue that is not this ticket's

- **#442 (S7)** — the catalogue (call rows, hardware register rows with value semantics, vector
  table with subscription state, annotator sites, a `library`/`calls` verb, a witness check). Brief:
  `the-st-442-st-library.md`.
- **#443 (S8)** — the tier-3 sugars and their fixed lowering; serial after #442.
- **#447 (S9)** — EmuTOS decompiled and shipped for stepping; its blocker (S6) is cleared by
  `d4d1d927`; it consumes #442's vocabulary.
- **#456** — `analysis-cli cfg` seeds functions from relocated pointers the decompiler's gate
  rejects; independent, analysis-only, filed 2026-12-20 beside #431.
- **#450 / #451** — S5's residues (STE DMA sound capture; PSG channel anchor writers).
- **`RICK.DAT` on the owner's image** — the second, packed program (99 762 B), the cracktro's
  painter, is not decompiled; it is a decompiled-project matter, not a `the-st` ticket.

## §3 — reading order for the next session

`docs/handoffs/the-st-442-st-library.md` (the program), then
`docs/handoffs/the-st-431-after-agent-kit.md` (what S6 landed and what it cost),
`design/analysis-toolchain.md` §5.3, §6, §7, and the `the-st-analysis-toolchain` /
`the-st-68000-core` skills.

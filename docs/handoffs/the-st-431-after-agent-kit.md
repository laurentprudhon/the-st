# #431 — S6: the agent's kit and the seam's debugger wire — the after-record

**Record of 2026-12-20.** Ticket **#431** (map #425, slice S6), landed as **PR #455**, merge
**`d4d1d927`** (`Merge #431: S6 — the agent's kit and the seam's debugger wire`). Four commits off
`1ba6379c` (origin/main at the cut):

- `eda9fb85` — PRG relocation offsets count from TEXT, not from the file — and code stops where the
  oracle stops spelling it (the parser fix + the canonical re-encode gate + the trial-decode gate)
- `d3fcc9f2` — the seam's debugger wire — five debug verbs, five debug projections, check-seam-debug
- `13b82e70` — the agent's kit — `run`, `session` and `init`; the `the-st-disk-analysis` skill
- `fc184af4` — the skill's assets recipe uses `--png <path>`; `compile --verify` exits 1 on a compile
  refusal

The readings below were taken on `fc184af4` (the rebased branch tip, sources identical to the merge
`d4d1d927`; `1ba6379c` differed from `04955d1f`, the cut, by docs only). S6 is a host/seam/CLI
slice by the owner's ruling: the full `scripts/validate.sh` gate and the shape check were not owed
and not run; `src/TheST.Machine` is byte-identical to the base (below).

## witnesses, before and after

| witness | before (`04955d1f`) | after (`fc184af4`) |
|---|---|---|
| `dotnet build TheST.sln -c Debug` / `-c Release` | 0 / 0 | 0 warnings, 0 errors both |
| `scripts/check-layers.sh` | 16 `   ok` | 16 `   ok` |
| `check-seam` | PASS — 23 `   ok` | PASS — 23 `   ok` |
| `check-input-post` | PASS — 38 `   ok` | PASS — 38 `   ok` |
| `check-boot-image` | PASS — 21 `   ok` | PASS — 21 `   ok` (its row for `Commands.Names` moved 13 → 18) |
| `check-assets` / `check-input-map` | 54 / 26 `  ok  ` | 54 / 26 `  ok  ` |
| `check-reversec` | — (not measured at the base) | PASS — 48 `  ok  ` (18 rows added: init and session) |
| `check-volume` | — | PASS — 60 `  ok  ` (the relocation fixture corrected) |
| `check-disasm` | — | PASS — 50 `  ok  ` |
| `check-seam-debug` | did not exist | **PASS — 39 `   ok`  ** |

`git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` =
`3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` on both `1ba6379c` and
`fc184af4`; `git diff --stat 1ba6379c fc184af4 -- src/TheST.Machine` empty.

**The sharpest proof** was the end-to-end report (§ below): `compile --verify` **equal** on the
decompiled project after the renaming/retyping pass with the rebuilt PRG's sha256 equal to the
original's, and the `run` phase map resolving TOS's own reads — the machine observing in place
(207 sector reads at pc `$E058A0`, the phase map grouping them by DMA range). Inside
`check-seam-debug`, the row that carried the seam half was the mounted literal disk's TOS read
reaching `debug-disk`'s ledger (one row after 306 frames, track 0 sector 1, DMA `$001004`, pc
`$E058A0`) and the five projections byte-identical across two runs.

## what each slice landed

- **The seam's debug wire** (design §8): `Commands.Names` 13 → 18 (`debug-break`,
  `debug-break-clear`, `debug-mem`, `debug-poke`, `debug-disasm`), `ProjectionSource.Kinds` 7 → 12
  (`debug-state`, `debug-cpu`, `debug-mem`, `debug-disk`, `debug-input`), `Seam/Debug.cs`,
  `Seam/DebugProjections.cs`, `MachineHost` (a `MachineDebugger` owned for the machine's life; both
  pauses; `ArmBreak`/`ClearBreak`/`ArmedBridge`; `RunEngine` through `RunTo`). The break
  descriptor's closed set: `time:<instant>`, `chip:<i>:<n>`, `pc:<addr>`, `mem:<addr>`,
  `record:<wire>`.
- **The agent's kit** (design §7.1, §7.3): `Analysis/Kit.cs` — `run <image> [--rom] [--frames]
  [--until] [--break] [--dump]`, `session <image> [--store] [--lint|--merge]`, `init <dir> --prg
  <file> [--base] [--disks] [--skill-source]`; `Analysis/Session/SessionStore.cs` (`the-st/analysis/1`,
  `analyses/<id>.json`); `ProjectDocument.Open(directory)` reads the init shape. CLI verbs 10 → 13
  (+ `run`, `session`, `init`).
- **The skill** `.hermes/skills/the-st-disk-analysis/` (SKILL.md + `references/reversible-c.md`,
  `naming-with-evidence.md`, `pitfalls.md`, `recipes.md`), profile copy mirrored, README table row.
- **Beside the ticket, fixed in the branch**: `PrgFile.ParseRelocations` offsets are TEXT-relative
  (`eda9fb85`); `InstructionReader.EncodesExactly` and the `ControlFlow`/`Decompiler` data gates
  (`eda9fb85`); `compile --verify` exits 1 on a compile refusal (`fc184af4`).
- **Beside the ticket, filed**: **#456** — `analysis-cli cfg` lists the relocated pointer targets
  as functions while the decompiler's gate rejects them.

## the end-to-end report

Image `05a43357dff2f9ab.st` from the owner's spool (`/opt/data/the-st/store/`, never committed; in
the project's `disks/`), the RICK DANGEROUS+ disk. Project and record at
**`/opt/data/the-st-analysis/rick-dangerous/`** — `analysis/report.md` (the eight-step write-up),
`analysis/*.json` (the CLI answers), `project/` (the decompiled project), `store/analyses/05a43357dff2f9ab.json`
(the session store, outside the project).

| step | result |
|---|---|
| survey | `.st` 80×1×9×512, BPB agrees, label none, boot checksum `$6EB0` (not bootable), 0 diagnostics, entropy 0.70/0.17 on tracks 0/1 and 7.28–7.45 from track 2; 4 files: `AUTO/RICK.PRG` 198 B, `RICK.DAT` 99 762 B, `RICK.PRG` 198 B, **`RUN.S` 463 B — the loader's own source** |
| loading phases (`run --frames 1600`, Release) | 207 sector reads, 7 phases at pc `$E058A0`: boot sector → `_dskbuf` `$001004` (7 reads), FAT/root (4 phases), `AUTO\RICK.PRG` to `$0159D4`, `RICK.DAT` 192 reads to `$015BD4`; screen base `$000F8000`; blank at frame 800, painted by 1 600, stable to 5 000 |
| the program | `RICK.PRG` text 162, data 0, fixups `[30, 44, 50, 56]`; 19 instructions (8 tier-1, 11 tier-2); one placed function + an 88-byte data blob; `cfg` reports 5 functions — the 4 extra are the pointer targets (#456) |
| decompiled project (`init` + pass) | `verify` **equal: true** — header 28/28, text 162/162, data 0/0, relocations 8/8; rebuilt sha256 `ab932481…` = the original's; `sub_0001C01C` → `rick_start`, `u8 d_0001C066[88]` → `struct RickParams rick_params @ 0x0001C066`, `pea(d_0001C066)` → `pea(rick_params)`; the names match `RUN.S`'s labels |
| names (`session --lint`) | 6 proposed, 6 accepted, 0 flagged (`clean: true`); 2 candidates (`0x1C06A`, `0x1C06E`) dropped before proposal — fields of `rick_params`, not objects |
| assets (`assets screen`) | 320×200×4, 16-colour palette from the run; PNG 2 294 B indexed-8, `--png-roundtrip` **identical: true**; the cracktro screen "THE MEDWAY BOYS … RICK DANGEROUS+ … ZIPPY …" |
| key map (`keys --frames 900 --type rick --type-frame 650`) | 30 ACIA bytes, 2 reading PCs (`$E082CA` IKBD reset, `$E00DC0` 29 bytes: IKBD status + clock packets + the `r i c k` make/break pairs), 20 vector installs over 4 addresses (`$70`, `$118`, …) |

Not done there and not a `the-st` ticket: `RICK.DAT` (99 762 B, packed) is not decompiled; the
record says so.

> **Correction (2026-12-21, #477 S1).** The RAM dump of the target run reads `RICK.DAT` at
> **`0x0157D4`** (text `0x0157F0`, `p_tbase = 0x0157F0`), `$400` below the `$015BD4` row above: the
> phase-3 read to `$0159D4` is `RICK.DAT[0x200:0x400]` (not `AUTO\RICK.PRG`'s load) and phase 5's
> `$015BD4` is `base + 0x400`. A decompile of `RICK.DAT` at the true base gives the same 177
> instructions / 552 code bytes / 4 functions, with every absolute address `$400` lower (entry
> `0x0157F0`, stub source `0x01593E`, `jmp 0x01593C`). See
> `docs/handoffs/the-st-477-after-s1-the-unpack.md` and
> `/opt/data/the-st-analysis/rick-dangerous/analysis/s1-unpack.md`; the `RICK.PRG` rows above stand
> (its `init` base `0x1C000` is an offline choice, not a RAM reading).

## traps that turned out to be real

1. **A relocation offset counts from the start of TEXT, not from the file.** The parser's
   `usableEnd` and `RangeOk` had been written file-relative and `check-volume`'s fixture agreed with
   it, so the check was green over a wrong rule; correcting one without the other reds six rows.
   With `+ 28` the fixture's text offsets are `[8, 12, 524]` (file offsets 36, 40, 552) and the
   relocated operands land on the code's `pea`s.
2. **The code/data split is the oracle's.** Data decodes as valid, encodable instructions (the
   `rick.dat` and `RICK DANGEROUS` bytes decode as instructions in a linear walk). `EncodesExactly`
   (canonical re-encode equals the file's words) inside `ControlFlow`'s straight-line walk, and the
   trial-decode-to-terminator gate for relocated pointers inside the `Decompiler`, end the runs
   where the bytes are data — and make the reversible listing honest.
3. **`compile --verify` used to exit 0 on a compile refusal.** `CompileVerb`'s error answer is
   `ok:false` with no `equal` field and `Cli.Run` only checked `"equal":false`; the project's
   `verify` script exec'd the CLI and read 0. Fixed in `fc184af4` (exit 1 on either).
4. **A projection asked with no argument needs a named default.** `debug-mem` with no argument is a
   64-byte window at the current PC, word-aligned — the fake transport's first run returned null
   until that default existed.
5. **A bootable boot sector is what makes the disk-ledger row appear.** A zero/data fixture issues
   no Read Sector (0 rows after 240 frames); the bootable literal fixture (`$1234`, `BRA $60`, code
   at `$3E`) has TOS's read on the ledger after 306 frames.
6. **`assets screen` writes its PNG with `--png <path>`; `--write <path>` is the sndh verb's.**
   The skill's first draft had them swapped; corrected in `fc184af4` (both copies).
7. **Release builds for the machine boots.** `run --frames 1600` takes ~12 s in Release against
   ~65 s for 800 frames in Debug; the analysis checks themselves are Debug-only where they drive
   the engine.

## the bar, stamped

Code grade at `fc184af4` (sources identical at the merge `d4d1d927`): Debug and Release 0/0;
`scripts/check-layers.sh` 16; `check-seam` 23; `check-seam-debug` 39; `check-boot-image` 21;
`check-input-post` 38; `check-assets` 54; `check-input-map` 26; `check-reversec` 48;
`check-volume` 60; `check-disasm` 50. `src/TheST.Machine` sha256
`3bc619599f4749a60b93492b022209fd2d3bd47d94ccbc4daf9de69ca9905b99` on both sides. `validate.sh` and
the shape check not run (not owed, analysis-only ruling).

## what is next

**#442** (S7) — the Atari ST standard library part 1, the call and register catalogue: brief
written as `docs/handoffs/the-st-442-st-library.md` in this docs commit. **#443** (S8) waits on
#442; **#447** (S9) was waiting on S6 and is unblocked by `d4d1d927`; #456 (the CFG pointer-seed
finding) is open and independent; #450 / #451 remain S5's residues; #452's remainder is a sibling
session's branch (`452-3d-flicker`).

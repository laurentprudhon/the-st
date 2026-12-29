# #719 — after: `boot --pexec FRAME:PROGRAM`, a GEMDOS PRG started through the VBL queue's door

> **Record, 2026-12-29** (host wslc). Branch `719-pexec`, cut at `origin/main` `1895d99c`; harness,
> a new check row, the skill and this record only — `src/TheST.Machine` and `src/TheST.Emulator`
> untouched. Probe: the worktree's harness (`tools/validation-harness/bin/{Release,Debug}/net11.0/validation-harness`).
>
> **Verdict: #719 met.** `boot --pexec FRAME:PROGRAM` starts the disk's GEMDOS program from the host
> with no desktop click: a ~50-byte Pexec stub in a free `_vblqueue` slot, called by TOS's own VBL
> handler in supervisor mode. `check-pexec` (11 ok, a literal fixture disk) is in the gate: PASS.

## 1. what landed

**`tools/validation-harness/PexecGuest.cs`** — the stub (50 bytes for `A:\PEXEC.PRG`; the length\'s path varies it), its install and its `run.state` line. At the
frame boundary (where `--insert-at` mounts its media) the stub is poked at `(SSP - 0x400) & ~1`, below
the supervisor stack (outside the GEMDOS pool, which allocates downwards from the top of RAM), and its
address is written into the first free `_vblqueue` slot (the long at `$456` points at the 8-slot array):

```
42 B9 <slot>.l     clr.l slot.l            one-shot: the slot clears itself before the trap
46 FC 27 00        move.w #$2700,sr        supervisor, interrupts masked — a clean GEMDOS context
42 A7              clr.l -(sp)             env = NULL
48 7A <disp>       pea cmd(pc)             command line (a length byte + text, or one NUL)
48 7A <disp>       pea name(pc)            "A:\NAME.PRG"
3F 3C 00 00        move.w #0,-(sp)         mode 0: load and execute
3F 3C 00 4B        move.w #$4B,-(sp)       GEMDOS Pexec
4E 41              trap #1
4F EF 00 10        lea 16(sp),sp
4E 75              rts                      back to the VBL handler after the program exits
name: … 0   cmd: …
```

No CPU state is touched: the core's prefetch queue (`_ird`/`_ir`/`_au`) stays whole, the guest makes the
call itself on the next VBL (`bios/vectors.S:436-447`, the tree's own VectorTable row for `$456`).

**`boot --pexec FRAME:PROGRAM`** (`BootCommand.cs`): `FRAME` decimal, the GEMDOS path is the rest of the
argument after the first `:` (the greedy split `--insert-at` uses). A bad form is refused by name
(`boot FAILED — --pexec takes 'FRAME:PROGRAM', not '…'`). `run.state` carries
`pexec=FRAME PROGRAM (stub at $XXXX, N bytes; vblqueue slot S at $ADDR), slot_after=00000000` — or
`pexec=none` without the flag, or `FRAME PROGRAM refused — <reason>` when the queue is full / the
pointer is not RAM / the stack leaves no room.

**`tools/validation-harness/CheckPexec.cs`** (`check-pexec`, `Program.cs` case + usage, the
`validate.sh` row): a literal 720 KB FAT12 volume built in the check (BPB little-endian, FAT12
`$FF9/$FFF`, one root file, data at sector 14) with `PEXEC.PRG` — 28-byte header + 12 bytes of TEXT
(`move.l #$5A5AC0DE,$0000F000` ; `bra.s *`). EmuTOS 1.4 boots it to the desktop at frame 380,
`--pexec 600:A:\PEXEC.PRG` runs it. Graded (11 ok):

| assertion | reading |
|---|---|
| the fixture: 80×2×9×512, Volume.Open parses (not bootable, 1 root file PEXEC.PRG), PRG parse (magic $601A, TEXT 12 B, no DATA) | ok |
| the program run reaches the desktop (`frames_to_desktop`) | ok — 380, exit 1 (G6 red: the program owns the machine at the end) |
| `run.state` carries `pexec=600 A:\PEXEC.PRG (stub at $…, 50 bytes; vblqueue slot 1 at $…)` | ok — stub `$008334`, slot 1 at `$0004d2` |
| `slot_after=00000000` — the stub's own `clr.l` cleared its slot (one call, not every VBL) | ok |
| `--peek F000:4` reads `5a5a c0de` — the program's own first instruction ran | ok |
| a second run reads the same marker and the same `pexec=` state | ok |
| the control run without `--pexec`: reaches the desktop (exit 0), `pexec=none`, `$F000` reads `0000 0000` | ok |

## 2. why this door, and what it was measured on

The catalogue pass (the-st-software `docs/handoffs/catalogue-phase2-2026-12-27.md`) needs "start this
image's program" as one replayable recipe step for disks whose `.PRG` sits in the root. The scripted
pointer (#698) works but costs a coordinate pair per disk (Monkey Island's launch by clicks was measured
on the same image, `--click 1200:146:82:d`, and reaches the same cracktro at frame 3000). The VBL queue
is the door the tree already names (the `the-st-boot-instruments` §5.5 "cheap door") and it costs no
coordinates:

| image | ROM | `--pexec` at | result |
|---|---|---|---|
| `monkey.st` (9331, sha256 `4536adab5512…`) | TOS 1.62 UK | 1000 | Medway Boys cracktro on the tube at frame 1500; `pc e0367a` (the console wait) at 2200 |
| `monkey.st` | EmuTOS 1.4 UK | 800 | guest code running (`pc 01cfbe`, image range) at frame 1500; grey console at 2200 |

## 3. the bar

- `scripts/validate.sh` on the branch tip (`b6d4fa78` + this record), stamp
  `runs/20261229T202449Z`: **PASS** — G8 7.72 ms of 20.03 (budget 11.50, 6.86 on the desktop, n 1399,
  Intel Core Ultra 9 285K × 24, 68 251.5 pops a frame, 2.36 a bus cycle); G1/G2/G9/L1/green, folds
  unmoved (`EXPECT_DIGEST=82335cea…`, `EXPECT_STREAM=8c4f675e…`); `pexec: 11 assertions`; PLAY_DISK,
  WORDPLUS_DISK and TOS 1.62 rows skipped (user-supplied media).
- `check-pexec` (Release): 11 ok, 0 FAIL — PASS.

## 4. traps that were real

1. **The BPB and the FAT are DOS little-endian, a PRG header is big-endian.** The first fixture wrote
   the BPB big-endian; `analysis-cli files` answered `bytes/sector 2` and the volume parsed empty
   (0 files) and EmuTOS never reached the desktop. Same lesson as CheckDebugger's fixture helpers.
2. **`Pexec(0)` is synchronous** — it returns to its caller when the launched program exits (Pterm). The
   stub therefore ends `rts`, not `bra.s *`, and the slot must clear itself before the trap or the VBL
   handler would re-exec the program every VBL.
3. **A pexec run ends with the program owning the machine**, so the boot's desktop-clause rows (G6) read
   red at the end and the boot exits 1; grade the run by `frames_to_desktop` and the `--peek`s.
4. **The stub's address must be below `SSP` and outside the GEMDOS pool** (which allocates downwards from
   the top): `(SSP - 0x400) & ~1`, refused by name when below `$2000`.
5. **`Machine` is a namespace** in this tree (`TheST.Machine`); the guest type needs the
   `MachineModel` alias in a harness file that also uses the machine's names.

## 5. reading list

- `tools/validation-harness/PexecGuest.cs`, `CheckPexec.cs`, `BootCommand.cs` (`--pexec` parse, install
  at the frame boundary, the `pexec=` state line), `Program.cs` (`check-pexec`, usage).
- `.hermes/skills/the-st-boot-instruments/SKILL.md` §2's flag table (`--pexec` row).
- `src/TheST.Emulator/Analysis/Annotations/VectorTable.cs` (`$456 _vblqueue`), EmuTOS `bios/vectors.S`
  436–447; `design/machine-debugging.md` §4.1 documents `probe`'s flags — `boot`'s are the harness
  usage and the skill.

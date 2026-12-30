# #734 — the `--pexec` stub's SR 0x2700 hands an EmuTOS child IPL 7, and its GEMDOS `Crawcin` stops for ever

> **Brief for the next sitting.** Written 2026-12-30 (host wslc). Numbers taken on `main` at
> `e8cba7f6` (the brief lands in the commit after it). Ticket **#734**, open, filed from the
> `the-st-software` catalogue workstream (batch-01 turn 2, ticket #45, Gods `9309`); the full
> measurement dossier is `the-st-software` `docs/emulation/ticket-45-gods-9309.md` (main `774fbb2`).
> No worktree exists yet:
> `cd /opt/data/home/the-st && git worktree add -b 734-pexec-stub-sr /opt/data/home/the-st-wt/734-pexec-stub-sr origin/main`
> (the shared clone has the tracked `roms/`; this host's `tests/680x0/{mame,full}` corpus symlinks are
> absent and this ticket's witness, `check-pexec`, does not read them).

## 1. the ticket and the small alternative

**#734** — the harness `--pexec` stub (`tools/validation-harness/PexecGuest.cs`) sets
`move.w #$2700,sr` before `trap #1` (GEMDOS Pexec). Under **EmuTOS 1.4 UK** a child that calls GEMDOS
console input (`Crawcin`/`Cconin`) then deadlocks permanently; under **TOS 1.62 UK** the same stub
works. Fix the stub's interrupt mask and grade it with a new `check-pexec` row.

The small alternative is nothing separate: the change is one immediate byte in the harness plus a
test row. If the owner would rather not take it now, the next free brief on `main` is **#690**
(`docs/handoffs/the-st-690-emutos-names-residue.md`, worktree `690-emutos-names-residue` exists).

## 2. §0 — the one thing first

Run this block as one command string (a fresh shell does not inherit the exports):

```sh
cd /opt/data/home/the-st && git fetch -q origin \
  && git worktree add -b 734-pexec-stub-sr /opt/data/home/the-st-wt/734-pexec-stub-sr origin/main \
  && cd /opt/data/home/the-st-wt/734-pexec-stub-sr \
  && export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
  && dotnet build TheST.sln -c Release -v q \
  && tools/validation-harness/bin/Release/net11.0/validation-harness check-pexec | tail -1 \
  && tools/validation-harness/bin/Release/net11.0/validation-harness check-pexec | grep -c '^  ok  '
```

Expected on `e8cba7f6` (re-taken 2026-12-30): `Build succeeded.`, `check-pexec PASS`, **11** `ok` rows.
The fixture's three boots print `G6 is red` and exit **1** on the two pexec runs — that is expected
(the program owns the machine at the end); grade them by `frames_to_desktop=380` and the peeks.

## 3. what the tree hands you

- **The stub** — `tools/validation-harness/PexecGuest.cs` `Stub()` (lines 42-77): `clr.l slot.l`,
  then `move.w #$2700,sr` (bytes `46 FC 27 00` at stub offset 6, immediate `27` at offset 8),
  then `Pexec(0, name, cmd, NULL)` through `trap #1`, `lea 16(sp),sp`, `rts`. It is poked at
  `(SSP - 0x400) & ~1` and posted in the first free `_vblqueue` slot; TOS's VBL handler calls it in
  supervisor mode (`bios/vectors.S:436-447`).
- **The failure** (`counted` in `/opt/data/cache/scratch/p2fix_gods/ANALYSIS.md`; dossier in
  `the-st-software` `docs/emulation/ticket-45-gods-9309.md`): EmuTOS's GEMDOS entry preserves the
  caller's interrupt mask and `proc_go()` starts the child with `sp->sr = get_sr() & 0x0700`
  (`bdos/proc.c:549`), so a Pexec called at SR `0x2700` gives child SR **`0x0700`** (user mode,
  **IPL 7**). The child's `Crawcin` → `conin(2)` → `Bconin(2)` → `bconin2()` (`bios/ikbd.c:250`)
  waits with `stop_until_interrupt()`; at IPL 7 that is `stop #$2700` (`util/miscasm.S` stop7, ROM
  `$00E13CBE`), which no interrupt can wake. TOS 1.62's GEMDOS entry runs at SR `0x2300`, so the same
  stub's child starts at SR `0x0300` (IPL 3) and keys work; EmuTOS's AES/desktop also calls Pexec at
  SR `0x2300`, so a desktop launch starts the child at `0x0300` and works.
- **Measured on Gods `9309`** (`2554a669f99c59905ecf3c55e002ec46c10ccbf6c93a372b7bb2c14115f8fc97`,
  blob `~/corpus-cache/blobs/2554a669…`, never committed):
  - EmuTOS 1.4 UK, `boot --floppy gods.st --pexec '1200:A:\ALTAIR.PRG' --frames 3000 --keep-frames
    --scancode 0x39:2000:2004 --frame-out out.ppm`: cracktro drawn, Space ignored, picture sha256
    `b3e5fce8…` identical without the key; probe from frame 1410: pc `$00E13CC2`, SR `0x2700`;
    1590/2548 stuck frames at 3000; child SR `0x07xx` at frames 1370-1372, its GEMDOS calls at
    `0x27xx`.
  - TOS 1.62 UK with the same `--pexec`: child SR `0x0300` at frames 1430-1432, keys taken, Gods
    gameplay at frame 30000 (`tos_pexec_30000.ppm` sha256 `28669b79…`).
  - EmuTOS 1.4 UK via desktop double-click (no `--pexec`): AES calls Pexec at SR `0x2300`, child SR
    `0x0300` at frames 1338-1340, `bconin2` executes `stop #$2300` and wakes on the level-6 MFP IRQ;
    trainer answers accepted, Gods gameplay at frame 30000 (`emu_full_30000.ppm` sha256
    `2994ad15…`, `stuck_frames=0`, pc `01e956`).
- **The check** — `CheckPexec.cs` (`check-pexec`, 11 ok): a literal 720 KB FAT12 fixture with
  `PEXEC.PRG` = 28-byte header + 12-byte TEXT (`move.l #$5A5AC0DE,$0000F000`; `bra.s *`); three
  boots (run, control, second run), graded by `run.state` `pexec=`/`slot_after=00000000` and the
  `--peek F000:4` marker. It never exercises a console read or looks at the child's SR, which is why
  the defect passed #719.

## 4. the ticket's asks (in order)

1. **Change the stub's mask** in `PexecGuest.Stub()`: `move.w #$2700,sr` → **`move.w #$2300,sr`**
   (`46 FC 23 00`), one byte at stub offset 8 (`27` → `23`). Keep supervisor mode (S bit stays set —
   `$2300` is supervisor, IPL 3) and keep the stub length, slot clear and `run.state` shape unchanged.
   Update the file's own header comment (lines 8-18) and the inline comment at line 50, and correct
   the historical stub listing in `docs/handoffs/the-st-719-after-pexec.md` (§1 code block and the
   "supervisor, interrupts masked" note: say "supervisor at the desktop's GEMDOS mask, IPL 3 —
   `move.w #$2300,sr`; #734") and the `--pexec` row of `.hermes/skills/the-st-boot-instruments/SKILL.md`
   §2 (§2's row currently spells `move.w #$2700,sr`).
2. **Grade it in `check-pexec`** (`tools/validation-harness/CheckPexec.cs`), with two rows so the
   child's starting IPL is a real reading, not a comment:
   - extend the fixture PRG (or add a second root file / second fixture) to store its initial SR at a
     cell (`move.w sr,d1; move.w d1,$0000F002`) and assert `--peek F002:2` reads `0300` (or
     `SR & 0x0700 == 0x0300`) under EmuTOS — a stub at 0x2700 yields `0700` and fails the row;
   - optionally a row that calls GEMDOS `Crawcin` (trap #1 fn 7) after writing the SR marker and
     posts a `--scancode 0x39:<frame>:<frame+4>` so the program writes a second marker after the key
     returns; a child at IPL 7 stops at `$00E13CC2` (`stuck_frames>0`) and never writes it. (Keep the
     check's own fixture literal; no owner image.)
   Update the `check-pexec` header comment and header row count; re-run after the last edit and quote
   the check's own `ok` count (was **11 ok, 0 FAIL**).
3. **Re-take the ticket's own reproducer** under both ROMs with the fixed Release harness, using the
   Gods blob if present in the cache (`boot --floppy gods.st --pexec '1200:A:\ALTAIR.PRG'` + the
   ticket #45 key/stick schedule, or at least Space at 2000 then the trainer prompts): EmuTOS 1.4 UK
   must advance past the cracktro instead of stalling (`stuck_frames=0`, pc in guest code), matching
   TOS 1.62's progression. This is the before/after witness for #734; do not commit the image.
4. **Update the ticket** (#734, and the-st-software #45 if useful) with the new `check-pexec` count,
   the stub byte and the EmuTOS/TOS readings; keep the fix in the harness only —
   `src/TheST.Machine` and `src/TheST.Emulator` untouched (this is an instrument context, not an
   emulator bug: the same EmuTOS on hardware halts identically when Pexec is called at IPL 7).

## 5. the bar to reproduce

- On `e8cba7f6` before the change: `dotnet build TheST.sln -c Release -v q` succeeds; `check-pexec`
  **11 ok, check-pexec PASS** (three boots: `frames_to_desktop=380`, pexec runs exit 1 with G6 red,
  `slot_after=00000000`, `--peek F000:4` = `5a5a c0de`; control exit 0, `0000 0000`).
- After the change: `check-pexec` **PASS with the new rows** (quote its own `grep -c '^  ok  '`;
  expect 11 + the added rows), the Gods EmuTOS `--pexec` reproducer no longer stalls, and
  `scripts/validate.sh` PASS (build both configurations first; if a G8 row reds, re-take it quiet on
  the same commit and quote both series). `git diff --stat` must show only `tools/validation-harness/`
  and docs/skill files; `src tools tests '*.sln'` hash taken before/after (docs proof) and
  `src/TheST.Machine` unchanged.

## 6. traps

1. **The immediate is not the SR word order** — `move.w #$2300,sr` is `46 FC 23 00`; the byte that
   moves is the **low** byte of the immediate (`27` → `23`) at stub offset 8, not `0x00`. Changing
   `0x00` would set IPL 0 (not the desktop's mask).
2. **A child that stops at IPL 7 does not fail the existing check**: its marker at `$F000` is written
   before the console read, so `check-pexec` stays green with the bug. Only the new SR/Crawcin rows
   can go red — prove they can fail by running them on the unmodified stub first (expect SR `0700` /
   stuck at `$00E13CC2`), then after the one-byte fix (expect `0300` / progress).
3. **Pexec(0) is synchronous and the pexec boot exits 1** — the program owns the machine; grade by
   `frames_to_desktop`, peeks and `stuck_frames`, not by exit 0 or G6.
4. **Do not confuse `46FC 2700` in `design/os-incompatibilities.md` §3A** (Batman's stage-2 loader
   uses `move.w #$2700,sr` for its own jump into decrypted code) with the harness stub — leave the
   register alone.
5. **The corpus symlinks absent on this host do not block `check-pexec`**; if running
   `scripts/validate.sh`, remember its `cpu-tests` rows need `tests/680x0/{mame,full}` and the vendor
   microcode (`scripts/fetch-m68000-microcode.sh`), and do not `cp -a roms/` over the tracked tree.
6. **`--pexec` paths with backslashes** — `--pexec '1200:A:\ALTAIR.PRG'` as one shell argument; in
   a double-quoted shell string `\A` is literal but keep single quotes.

## 7. reading list

- Issue **#734** (body has the mechanism and the frame/SR readings); the-st-software ticket **#45**
  comment and `docs/emulation/ticket-45-gods-9309.md` (main `774fbb2`).
- `tools/validation-harness/PexecGuest.cs`, `CheckPexec.cs` (`check-pexec`), `BootCommand.cs`
  (`--pexec` parse/install), `Program.cs` (`check-pexec` case + usage).
- `docs/handoffs/the-st-719-after-pexec.md` (§1 stub, §2 why this door, §4 traps);
  `.hermes/skills/the-st-boot-instruments/SKILL.md` §2 (`--pexec` flag row);
  `design/os-incompatibilities.md` §3A (leave it alone; read for the confusion trap).
- EmuTOS 1.4 source (`roms/emutos-1.4/emutos-src-1.4.tar.gz`): `bdos/proc.c:549` (`sp->sr =
  get_sr() & 0x0700`), `bios/ikbd.c:250` (`bconin2` → `stop_until_interrupt`), `util/miscasm.S` stopN
  (`$00E13C78` `_stop_until_interrupt`; stop7 `$00E13CBE` `stop #$2700`), `bios/bios.c:953` `bconin`.
- Scratch measurement: `/opt/data/cache/scratch/p2fix_gods/ANALYSIS.md` (`emu_pexec_keys`,
  `emu_full_30000.ppm`, `tos_pexec_30000.ppm`, `emu_full.log`).

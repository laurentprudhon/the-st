# #687 — 1st Word Plus 2.02 under TOS 1.62 (UK, mono) halts on an illegal instruction at $00171A

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `7aee8325`; sources unchanged since
> `bb719785` (where the sitting's measurements were taken): `git ls-tree -r HEAD -- src tools tests '*.sln' |
> sha256sum` = `ab6334d7…` on both, `src/TheST.Machine` = `1cfd9ee2…`. Ticket: #687 (`bug`, filed beside the
> sitting #412). Branch: `687-tos162-wordplus-halt`. The sitting's probe scripts and dumps:
> `/opt/data/cache/the-st-wordplus-sitting/` (README there).
> `faadfc2f` above it is docs-only (#690's brief): sources byte-identical, `ab6334d7…` both sides.

## Next ticket

**#687** — the third of the sitting's three findings (parallel frontier: #685 the keystroke Shift, #686 the
mangled line tail, #687 here). Found while triaging the sitting: the owner runs the default EmuTOS 1.4 UK; TOS
1.62 UK boots to the desktop and the program halts before drawing. A fault this side of the OS/machine boundary
may move folds — read §3 before landing.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 687-tos162-wordplus-halt /opt/data/the-st-wt/687-tos162-wordplus-halt origin/main
cd /opt/data/the-st-wt/687-tos162-wordplus-halt
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-687; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-boot-image   | grep -c '   ok '    # 27 ok, 0 FAIL
$H check-drive        | grep -c '   ok '    # 96 ok, 0 FAIL
$H check-loader       | grep -c '   ok '    # 120 ok, 0 FAIL
$H check-stx          | grep -c '   ok '    # 69 ok, 0 FAIL
$H check-seam-debug   | grep -c '   ok '    # 39 ok, 0 FAIL
$H check-host-loop    | grep -c '   ok '    # 27 ok, 0 FAIL
```

Taken on `7aee8325` in a throwaway worktree (`/opt/data/the-st-wt/briefs-685-687`).

## 1. What the tree hands you

| the ticket's claim | the tree today |
|---|---|
| the three words of `status.cpu` | `Projections.cs:33–41` `ActivityName`: `Running → "running"`, `Stopped → "stopped"`, else `"stuck"` — the third word is a halted CPU; `debug-cpu` carries `halted`, `stopped`, `pc`, `next` (word and text), `stack`. |
| the sitting's halt reading | TOS 1.62 UK (`boot-image tos162-uk`, `--tos-dir /opt/data/cache/tos162-owner`, file `tos162uk.rom`), mono 640 × 400, disk `718297d3b38e787b` launched from `DISK A` → `status`: `cpu: "stuck"`, `frames: 5952`, `instructions: 38 952 368`; `debug-cpu`: `halted: true`, `pc: 0x00171A`, `next` = `{$001714, $00E0, "illegal"}`, `sp: 0xFFFFFFEE`, stack `$FFFFFFFF ×4` then `$FFFF171A`, `$26000000`, `$00171A2600`, `$0000171A`; `debug-mem 1700:64` = `26000000 171a` repeating. The screen is half-painted (desktop strip, white below). |
| how the sitting reached it | probe shell `--port 8081 --store` a copy, `boot-image tos162-uk`, `monitor mono`, `power off` → `power on`: TOS 1.62 UK desktop, seven disk icons. Pointer posts (picture px, zoom 1, mono x 1 / y 1.108 host px per count): `DISK A` icon (33, 44) double-click; the A: window lists all eleven files without scrolling; `WORDPLUS.PRG` icon at picture (119, ~214) double-click; ~25–30 s → `stuck`. |
| the control | the same disk with the default EmuTOS 1.4 UK mono boots to the 1st Word Plus editor, ruler drawn, typing works — so the disk is fine and TOS 1.62's path is the divergence. |
| the image plumbing | the Host's `boot-image` verb (`Seam/Commands.cs:187`, `BootImages.cs`) lists `emutos-uk`, `emutos-fr`, `tos162-uk`, `tos162-fr` with `available`/`reason`; the harness `boot --tos <dump> --tos-anchors <map>` (`BootCommand.cs:310, 330`) takes the owner's TOS 1.62 dumps on the hash accept-list (ADR 0010 §4, `roms/tos-hashes.json`, `roms/tos-1.62-anchors.json`). `check-boot-image`'s 27 rows grade the list and the refusals, not this crash. |
| the harness cannot launch the app from the desktop | `--click X Y` is one press-and-hold (`BootCommand.cs:150–162`), not a double-click sequence; the witness today is a seam-driven probe shell (a gate row would need a launch door — an instrument ticket, not a fudged row). |
| the break/step doors | `debug-break pc:<addr>` (fires at a PC, `Debug.cs` descriptors), `debug-break mem:<addr>`, `debug-cpu`, `debug-disasm <addr>:<count>`, `debug-mem <addr>:<len>` (cells with `setAt`), `debug-state`; the harness `--ring` prints the last instructions at the end (`BootCommand.cs:170`). |

## 2. The asks, in the order to take them

1. **A1 — reproduce it twice.** Run the launch sequence on a fresh probe shell twice and read `status.cpu`,
   `debug-cpu` (pc, halted, stack) and `debug-mem 1700:64` at the halt. Deterministic or timing-dependent decides
   the next slice; the ticket body's numbers are one run and the body asks for the repeat before any code.
2. **A2 — read the fault.** With the machine halted at `$00171A` (the word there is `$0000`, an `illegal`), read
   the exception frame and the stack words, then walk back: `debug-disasm` around the return addresses, the
   vector cells (the `$26000000 $171a` run around `$1700`), and compare with the EmuTOS path that boots the same
   program to its editor. Deliverable: a comment on #687 naming the instruction that jumped to `$00171A` and what
   is corrupt (stack, vector, a TOS 1.62 AES/VDI call the program makes), with the bytes.
3. **A3 — the fix and its witness.** Fix the machine/OS path the search names; the witness is the launch under
   TOS 1.62 UK mono reaching the editor (`status.cpu` `running`/`stopped`, never `stuck`, the ruler drawn), quoted
   from the probe shell in the record; if the harness gains a desktop-launch door, add the row there and move its
   check's count.

## 3. The bar to reproduce

- `check-boot-image` 27, `check-drive` 96, `check-loader` 120, `check-stx` 69, `check-seam-debug` 39,
  `check-host-loop` 27 — 0 FAIL; `scripts/validate.sh` as the tree leaves it (G8 is the box's — quote it with the
  host and `loadavg`).
- A fix that touches `src/TheST.Machine` is a machine landing: quote the colour and mono `boot --frames 1400`
  pairs against `EXPECT_*` before and after, ask the owner's blessing if a fold moves, and do not fold a machine
  landing into a host page change (the handoff skill's landing rules).
- The record `docs/handoffs/the-st-687-after-tos162-wordplus-halt.md`: the two runs' readings, the faulting
  instruction and what it read, the editor reached under TOS 1.62.

## 4. Traps

1. **`stuck` is the halted CPU, not STOP**: `status.cpu: "stuck"` is `ActivityName`'s third word
   (`Projections.cs:33–41`); a `stopped` CPU is the guest's own STOP. `power on` refusal reads `IsPoweredOn`
   without the gate; recovery from a halt is `power off` → `power on`, not `reset`.
2. **The 68000's stack at `$FFFFFFEE`** and the `$FFFFFFFF` words are the crash signature; read `debug-cpu`'s
   `next.text` ("illegal"), not the PC alone — the PC sits in the low RAM where the vectors are being overwritten.
3. **TOS 1.62 is an external image**: `--tos-dir /opt/data/cache/tos162-owner` on the shell (`tos162uk.rom`),
   the harness `boot --tos <dump> --tos-anchors <map>` on the hash accept-list (ADR 0010 §4); `--image` validates
   against the EmuTOS manifest and refuses TOS by name.
4. **The keyboard layout table follows the image** — TOS 1.62 UK is its own layout data set (the accepted TOS
   1.62 layouts are graded in `check-resolver`); a keyboard-driven repro must ask the image's own table.
5. **The desktop differs between the images**: TOS 1.62 shows seven disk icons and a full-size A: window (no
   scroll); EmuTOS's window needed six scroll clicks. Read the icon by the screenshot before a pointer move.
6. **The owner's host on port 8080 is his session**: probe on another port with a copy of the store.

## 5. Reading list

- **#687** (body and the measurement); **#412** (the sitting); **#685**, **#686** (the sibling briefs);
  **#330–#335** (the earlier look's round).
- `docs/adr/0010-tos-image-provisioning.md` §4; `roms/tos-hashes.json`, `roms/tos-1.62-anchors.json`.
- `src/TheST.Emulator/Seam/Projections.cs` (:33–41); `Seam/DebugProjections.cs` (`debug-cpu`, `debug-mem`);
  `Seam/Commands.cs` (`boot-image` :187); `src/TheST.Emulator/Seam/BootImages.cs`;
  `src/TheST.Machine/Cpu` (`halted`, the illegal-instruction path) and `src/TheST.Machine/ResetNetwork` if the
  vector table is the fault.
- `tools/validation-harness/CheckBootImage.cs`, `BootCommand.cs` (`--tos` :310, `--tos-anchors` :330, `--click`
  :150, `--ring` :170), `CheckDrive.cs`, `CheckLoader.cs`, `CheckStx.cs`.
- `/opt/data/cache/the-st-wordplus-sitting/README.md` and its scripts.

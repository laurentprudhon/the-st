# `#266` `#267` `#268` `#269` — the four page doors

**Briefed 2026-12-12 by the session that closed `#262` and wrote `#278`/`#254`'s brief, on `main` at
`c301ccd`** (this host, Release build; the readings below re-taken there). Four tickets the owner filed
from his own look at a live server. They share one property — each is a **door between the page and the
machine** — and three of them are smaller than their bodies read. The fourth (`#266`) is a search.

**The headline, before anything else: `#269` is already landed.** `5f79f0c` (2026-12-12, one file,
+69/−14) carries the whole of its three-part fix, with the storm proof in its message; the issue is still
open with no comment. That is not work to brief, it is work to **close** — see A4.

| ticket | the door | the state on `c301ccd` |
|---|---|---|
| `#267` | an upload's size bound is a raw sector image's, so a real 1.85 MB Pasti `.stx` is refused | **cause measured; fix is a sniff plus a per-format bound** |
| `#268` | the three case lamps (power, A, B) | **the machine half is done; the page half is not** |
| `#266` | a disk inserted after boot reads "empty" to the guest | **narrowed here to the BIOS's own path; a search** |
| `#269` | the run loop dies on a closing page | **landed `5f79f0c`, unclosed, no row** |

## 0. First, before anything else

```bash
cd /opt/data/the-st && git fetch && \
  git worktree add -b 266-269-doors /opt/data/the-st-wt/266-269-doors origin/main && \
  cd /opt/data/the-st-wt/266-269-doors && \
  cp -a /opt/data/the-st/roms/. roms/ && \
  export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
         DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 && \
  mkdir -p /opt/data/cache/scratch-266-269 && \
  dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release && \
  H=tools/validation-harness/bin/Release/net11.0/validation-harness && \
  $H check-spool && $H check-host-loop && $H check-seam && $H check-drive-sound
```

Four readings, with what they say on `c301ccd` — all four **PASS**, and they are the baselines the
session must not move:

```
check-spool        spool PASS — an upload is named by its content, the two verbs mount it, and the write-back lands in the spool
check-host-loop    host-loop PASS — one frame a tick at both periods, no snapshot when paused, the newest kept
check-seam         seam PASS — the four members' messages, one binary frame, and a session that decodes without a socket
check-drive-sound  drive-sound PASS — a disk in and out, the spindle's two edges, a click a step and a rattle a seek
```

**`TMPDIR` matters here:** `check-spool` writes fixtures under `Path.GetTempPath()`, and a sibling
session's gate can grade the same box. Run the gate as
`TMPDIR=/opt/data/cache/scratch-266-269 bash scripts/validate.sh` and `mkdir -p` that directory first.

No corpus symlinks and no microcode fetch: nothing in these four tickets walks a listing or reads the
vendor tree. `roms/` is needed (every boot, and A3 peeks EmuTOS's own symbols), and it is not in a fresh
worktree.

## 1. What the tree hands you

### `#267` — the bound

| the body says | the tree today |
|---|---|
| `SpoolStore.MaxImageBytes` is the largest raw image | yes: `SpoolStore.cs:61` = `DiskImageLoader.SizeTable.Max(row => row.Bytes)` = **1 548 288** = 84 tracks × 2 sides × 18 sectors × 512 (`BuildSizeTable`, `DiskImageLoader.cs:528`) |
| the upload's first chunk is refused against it before the format is looked at | yes: `Accept` refuses at `SpoolStore.cs:228–231` on `total > MaxImageBytes`, **before** `data` is read; the sentence is `upload: {total} bytes is more than any image the loader takes ({MaxImageBytes})` |
| `Identify` already sniffs the header | yes: `DiskImageLoader.Identify(bytes, path)` at `:96`, and `SpoolStore` already calls it twice (`:165` while listing the directory, `:395` on the completed upload) |
| `store`'s projection answers the bound | yes, **one** number: `maxBytes` at `Projections.cs:251`, documented at `design/host-layer.md:72` as "the loader's largest image" |
| the page's own pre-check reads it | **no — corrected.** `ui/main.js:647–708` has no `maxBytes` and no `chunkBytes`; the page sends `total` and prints the seam's ack sentence. The bound has exactly one speaker, and the fix is therefore one number in one place |

### `#268` — the lamps

| the body says | the tree today |
|---|---|
| the machine's fields exist | yes: `drive-views` already answers `motorOn`, `activity`, `mediaVersion`, `present`, `writeProtected`, `track`, `side`, `rpm`, `sectors`, `blank` per drive (`Projections.cs:208–217`, `design/host-layer.md:70`); `status` answers `power` |
| the motor edge is graded | yes: `DriveSoundChecks.cs` rows 2 and 3 already assert `DriveMotion(Present, MotorOn, Track)` edges (`motor-on`, `motor-off`), so A2's row is about the *projection*, not the drive |
| the page draws them | **no**: the page's drive cells read `present` only (`ui/main.js:587–591`); no lamp, no colour, nothing |

So this ticket's machine half is landed by `#234`/`#255`. What is left is a page element and a colour
table, plus one row that says the projection still carries `motorOn` at the edge the sentinel sees.

### `#266` — the insert

The body's three-road plan is right and this brief shortens it, because the guest's path is now named:

- EmuTOS samples the drives **every eighth VBL** in `flopvbl` (`bios/floppy.c:1337`, `_flopvbl` at
  `$e06758`): when `flock` is clear it selects the drive and side through PSG port A, reads the FDC's
  status register (`get_fdc_reg(FDC_CS)`, `$FF8604`), and latches `wp = status & FDC_WRI_PRO` into
  `finfo[n].wpstatus` and `finfo[n].wplatch` (`finfo[]` is a C static, `floppy.c:284`).
- `flop_mediach` (`bios/floppy.c:455`, `$e05f0e`) answers from that latch: a clear latch is
  `MEDIANOCHANGE`; a set latch is cleared and reported (`MEDIACHANGE` when the current status is clear,
  the second branch otherwise). The desktop asks it through `refresh_window(pw, force_mediach)`
  (`desk/desksupp.c:1671`).
- Our FDC already composes the same two bits from the selected drive — `FdcStatus.MotorOn = 0x80` and
  `WriteProtected = 0x40` (`Floppy.cs:1901–1903`) ORed in at `Floppy.cs:490–514`.
- `DiskDrive.Insert(media, now)` exists (`DiskDrive.cs:481`) and bumps `MediaVersion`, which
  `design/disk-drive-model.md:330` calls "the truth" — **a host field no guest can read**.

So the question is not "is the medium in the model" (it is) and not "does TOS ask" (it does, every 8
frames): it is **whether the sampled status byte changes at the mount and whether the sample reaches the
drive that changed**. `_nflops` (`$4a6`) and `_drvbits` (`$4c2`) are in the ROM's own symbol table, so
the guest's answer is a `--peek` away.

### `#269` — the loop

`5f79f0c` landed all three guards, and they are in the tree: `FrameReady` answers nothing for a closed
client (`Program.cs:720`), each notification stands alone in the loop (`Program.cs:337`'s own `try`, its
message at `:341` naming `#269`), and `RunMachineLoopAsync` supervises the task and restarts it with its
stack printed (`Program.cs:260–293`). Its message carries the storm proof (25 pages opened and closed at
once, 15 reloads, frames advancing; and the pre-fix state reproduced to the number: `running · 492
dropped`, picture 0, `power on` refused).

**No row carries it, and no row can carry it as things stand**: the harness has no `serve` verb
(`tools/validation-harness/Program.cs`'s case list) and `CheckHostLoop.cs` has no client machinery at
all — it grades the loop through `MachineHost`, not through the shell. A storm row needs a harness that
spawns the shell and opens N WebSocket clients; that is an instrument ticket, not a slice of this one.

## 2. The asks, in the order to take them

### A1 — `#267`, the bound belongs to the format (half a sitting)

1. `Accept` sniffs the first chunk's `data` with `DiskImageLoader.Identify` and picks the bound from the
   format it answers — a raw `.st`/`.stx`-less sector image bounded by `SizeTable`'s maximum, a Pasti
   container by its own track/sector limits (the reader's, `StxReader`), an `.msa` by the tracks it
   names, an `.stt` by its header. A file that identifies as nothing keeps today's sentence.
2. `store`'s projection stops answering one `maxBytes` as if it were every format's: either a per-format
   object (the honest shape) or `maxBytes` as the outermost ceiling plus `byFormat{}`. `design/host-layer.md:72`'s
   sentence moves with it ("the loader's largest image" → the per-format table).
3. `check-spool` gains the two-sided row: a **1 848 556-byte** `.stx` fixture (header + a legal track
   layout, built by the row) spools and reads back `entries[0].bytes == 1848556`; beside it the negative —
   a 1 600 000-byte raw `.st` is still refused, and by **the geometry table's sentence**, not by the
   generic one. Two sentences, two rows.

**Witness:** the spool row above, plus `check-loader`'s mount of the same fixture (the door is the spool;
whether the *model* runs the game is `#267`'s own "not it" line).

### A2 — `#268`, three lamps and the case's colours (half a sitting)

1. The page draws three lamps beside the command bar in the case's own order: power left, A and B right.
   The states are the seam's — `status.power` and `drive-views.drives[].motorOn` — and the page decides
   nothing (`ui/main.js:245`'s `drive-views` ask is where the panel already reads from).
2. The colour table lives in the page as one table, with the case's own values: green power; the drive
   lamp's lit colour as the owner confirms it (the ticket asks a photo of an STE for that cell — the
   STF generation is green power and orange drive, and the STE's drive lamp is the one to confirm); dark
   `off`. One line changes when he does.
3. A `claim` row, not a picture row: `drive-views` still carries `motorOn` at the instant
   `DriveSoundChecks`' own motor edge fires (that check already reads the same field, so the row is a
   one-ask assertion rather than new machinery).

**Witness:** the seam's numbers plus the owner's eyes (M1 is his row, not this one). Say in the record
that the drawing is graded by `check-seam`'s member and by his look — not claim a headless page check
that does not exist.

**`motorOn` is the lamp, not `activity`:** the case's lens follows the motor line (the drive selected and
spinning); `activity` is the recent-access hint `#255` added for the sound, and using it would light the
lamp on a seek the motor is not part of.

### A3 — `#266`, the search (one sitting)

Three questions, cheapest first; each has its instrument and its kill.

1. **Does the status byte change at the mount?** Boot to the desktop with `--peek` on the FDC status's
   source and `--watch` on the drive, mount a write-protected disk, and read the FDC status as the guest
   reads it (a type-I status read at `$FF8604`) with the drive selected. *Kill:* the byte's bit 6 is set
   after the mount — then the machine is right and the defect is the AES's cache (question 3).
2. **Does the sample reach the changed drive?** `flopvbl` selects through **PSG port A** before it reads,
   and reads only one drive every 8 VBLs. Trace the PSG writes and the FDC selects for 32 VBLs after the
   mount: the sampled drive must alternate 0/1 and the status read must follow the selection. *Kill:* the
   guest's own select lands and the status answers per drive — then it is (1)'s byte or (3).
3. **Is it the guest's cache?** `--peek $4c2:2` (`_drvbits`) and `--peek $4a6:2` (`_nflops`) before and
   after the mount, and `mediach`'s answer if the session can drive it (a `jsr $e05f0e` through the ROM's
   VBL queue is `the-st-boot-instruments`' cheap door, but a peek of `_drvbits` is cheaper still).
   *Kill:* the numbers do not move and the drive reports the medium — then the FDC's status is the address
   and (1) was answered wrongly.

**The design sentence this ticket corrects, in place:** `design/disk-drive-model.md:330`'s "the disk-change
signal is optional on the ST's connector; the host's insertion event is the truth" is true for the host's
projections and false for the guest: TOS infers the change from the FDC's write-protect bit sampled by its
own VBL hook. Rewrite it with the chain (and keep the host's side of it, which is right).

**Witness:** a boot to the desktop, a mount, and a BIOS path that answers "changed" — then reads sector 0
with 0 in D0. Headless, that is a `check-drive`-family row; live, the owner's double-click.

### A4 — `#269`, the close and the row that does not exist (fifteen minutes)

1. **Close it**, quoting `5f79f0c` and its storm proof: the ticket's Done ("the storm is invisible to the
   machine") is met, and the fix's three guards are in the tree at the lines §1 names.
2. **The row** cannot be written without an instrument: the harness has no `serve` verb and
   `CheckHostLoop` has no clients. Either file "the shell's door: N clients open and close mid-publish and
   frames keep advancing" as its own instrument ticket (it needs a `serve` case plus a WebSocket client in
   the harness), or close `#269` on the landed proof and say in the close comment that the row is that
   ticket's. Do not claim the storm is graded today.

## 3. The bar to reproduce

- **The gate**, from a clean committed tree, `TMPDIR` its own:
  `TMPDIR=/opt/data/cache/scratch-266-269 bash scripts/validate.sh` → PASS. Quote the stamp's real
  directory and its row counts; the fold pair is the blessed one (`EXPECT_DIGEST=a92b5f47…`,
  `EXPECT_STREAM=53ce4ce5…`, desktop 789) and the mono pair (`c53961fa…`/`2f53134c…`, desktop 780).
- **The four checks of §0** re-taken on the branch and unmoved: `check-spool`, `check-host-loop`,
  `check-seam`, `check-drive-sound`.
- **A2 and A3 move no fold.** They are a page element, a projection member and a row: `run.digest`/
  `run.stream` stay at the blessed pair, and a fold that moves in either is a signal that the machine was
  touched by accident. **A3's fix may move nothing either** if the defect is the FDC's status byte: that
  byte is guest-visible only through a read the boot does not take, so measure before claiming a bless.
- **A1 is host-side**: the store and its projection are not on the machine's path. The pair unmoved, the
  spool rows green.

## 4. Traps

1. **`#269` is landed — do not re-implement it.** `5f79f0c` has all three guards; a session that reads only
   the ticket body will write the fix a second time. The work is the close, and the row if the owner wants
   the instrument.
2. **`MaxImageBytes` is a *raw* table's maximum, not "the loader's largest image".** 1 548 288 =
   84×2×18×512; a Pasti container is legitimately bigger. A bound derived from a format's *name* is as
   wrong as one derived from a table's maximum: sniff the header (`Identify`), and remember the first chunk
   may be shorter than the header it must read.
3. **`check-spool`'s two sentences are two rows.** The raw-image refusal must keep the geometry table's
   wording (a 1 600 000-byte `.st`), and the accepted `.stx` must be the *legal track layout* fixture —
   a header with a zero body is accepted today (the ticket's own 1 500 000-byte probe) and would pass a
   row that only reads `bytes`.
4. **The page has no pre-check**, whatever the ticket says; the bound is answered by the seam alone. Do not
   add a second speaker for it in `ui/` — two bounds is the defect this ticket exists to remove.
5. **`motorOn` is the lamp; `activity` is the sound's hint.** The case's lens follows the motor line. A
   lamp lit by `activity` blinks on seeks the real lamp ignores.
6. **The STE's drive-lamp colour is the owner's cell.** The STF's pair is green and orange; the STE's is the
   one to confirm from a photo before the page hard-codes it. Land the mechanism, leave the one cell
   changeable in one line, and say so rather than inventing a colour.
7. **`flopvbl` samples one drive every 8 VBLs and not at all while `flock` is set.** A mount that lands
   while the FDC holds a command is not sampled at all, and the latch (`wplatch`) is *ORed*, so a change is
   reported once and then forgotten by the next `mediach`. A trace shorter than 32 VBLs can honestly show
   nothing.
8. **`finfo[]` has no symbol in `etos256uk.sym`** (it is a C static in BSS): `wpstatus`/`wplatch` are found
   from `_flopvbl`'s own disassembly (the `lea`/absolute operand), not from the symbol table. `_nflops`
   (`$4a6`), `_drvbits` (`$4c2`), `_flop_mediach` (`$e05f0e`) and `_flopvbl` (`$e06758`) *are* in it.
9. **A design doc's reading is not a ruling.** `design/disk-drive-model.md:330`'s "the host's insertion
   event is the truth" is a sentence about the host's projections; the guest's path is the WP latch. When
   A3 measures it, correct the sentence in place and quote the chain — that is this ticket's docs half.
10. **Two of these four are page tickets and one is a machine ticket.** Do not let A2 or A4 add a fold row;
    do not let A1's spool work reach into `src/TheST.Machine`.

## 5. Reading list

- `#269`'s body (the 74-minute stuck process, the `FrameReady`/`Dispose` race) and `5f79f0c`'s message —
  the proof is there, not in the ticket.
- `#267`'s body (the owner's eight files and their sizes) beside `SpoolStore.cs:150–245`,
  `DiskImageLoader.Identify` (`:96`) and `SpoolStore.cs:165`/`:395`.
- `#268`'s body beside `design/host-layer.md:70` (the `drive-views` member list) and `DriveSoundChecks.cs`
  rows 2–3 (the motor edges), and `ui/main.js:245`, `:587–591`.
- `#266`'s body beside EmuTOS's `bios/floppy.c:455` (`flop_mediach`) and `:1337` (`flopvbl`), and
  `design/disk-drive-model.md` §5.3 (`:324–330`) — the write-protect, media-change and write-back section.
- `the-st-boot-instruments` for A3's VBL-queue door and the peek/watch flags; `design/host-layer.md` §4
  (the run loop) and §V2's panel contract for A2's page shape.
- `design/emulator-limitations.md` — no row of these four is a limitation; nothing here belongs in the
  register.

**After this file:** `#279` (the mono frame cell) and the page queue (`#261` `#264` `#253` `#252`), then
`#278`'s search with `#254` beside it — that pair's brief is
`docs/handoffs/the-st-278-254-the-halted-mono-guest.md`.

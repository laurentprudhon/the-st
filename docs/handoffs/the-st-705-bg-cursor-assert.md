# #705 — Debug: ASSERTION 8 in the SCU's BG cursor aborts a machine run that loads 1st Word Plus from the desktop (TOS 1.62)

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `main` at `f38da28e` (the merge of #706);
> `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` = `ddbe3b03…`, `src/TheST.Machine` =
> `ac7195a7…`. Ticket: #705 (`bug`, filed beside #687's record §6). Branch: `705-bg-cursor-assert`.
> The #687 session's scratch driver: `/opt/data/cache/scratch-687/driver/` (may be pruned — the recipe
> is in §1).

## Next ticket

**#705** — a defect: a Debug machine run that launches `WORDPLUS.PRG` from TOS 1.62's desktop aborts on
the SCU's own assertion, from a cursor the SCU left behind when no burst was in flight. One mechanism,
one file side to touch (`src/TheST.Machine/Chips/SystemControlUnit.cs`), one check row to add. The small
alternative: write the row and the note first (the assert stays red on a desktop launch) and fix the
cursor in a second session — the owner picks.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 705-bg-cursor-assert /opt/data/the-st-wt/705-bg-cursor-assert origin/main
cd /opt/data/the-st-wt/705-bg-cursor-assert
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-705; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-arbitration   | grep -c '   ok '    # 29 ok, 0 FAIL
$H check-blitter       | grep -c '   ok '    # 106 ok, 0 FAIL
$H check-disk          | grep -c '   ok '    # 64 ok, 0 FAIL
$H check-scu-trace     | grep -c '   ok '    # 9 ok, 0 FAIL
$H check-window        | grep -c '   ok '    # 13 ok, 0 FAIL
$H check-boot-image    | grep -c '   ok '    # 27 ok, 0 FAIL
$H check-host-loop     | grep -c '   ok '    # 27 ok, 0 FAIL
```

Taken on `f38da28e` in `/opt/data/the-st-wt/brief-705`. `check-window` is G7 (`WindowChecks.cs`), the
ring's algebra and its live sampler; `check-disk` is the burst's own check; `check-scu-trace` is the
SCU's wake-chain golden (`ChipTrace.cs`).

## 1. What the tree hands you

| the ticket's claim | the tree today |
|---|---|
| the abort | `ASSERTION 8 failed — BG: a cursor at seq 175592655 is below the window (oldest held 229451967, 3204 overwritten) — the scan would silently skip what it lost (#43 rule 3; design/scheduler.md §4)`, thrown at `ValueLog.OnCursor` (`ValueLog.Debug.cs:41`) ← `ValueLog.IndexAfter` (`ValueLog.cs:169`) ← `SystemControlUnit.ConsumeGrantChain` (`SystemControlUnit.cs:1065`) ← `SCU.Run` (`:282`), out through `SimTaskBuilder.SetException` and killing the run. |
| when | during **frame 900** of the driver's run — the first DMA burst of the `WORDPLUS.PRG` launch (the double-click was posted at frame 801, the app loads from A: through frame ~1750). Same site on the parent's model: `a cursor at seq 197160124 is below the window (oldest held 241191508, 3204 overwritten)`. |
| the two cursors | `_rdySeq` / `_grantSeq` (`SystemControlUnit.cs:164–165`), both `long.MinValue` at reset and drained in `ConsumeGrantChain` (`:1041–1080`): `IndexAfter` then a loop of `ServeReady` / `ServeGrant` for each record with `Instant <= Clock`. |
| only while a burst is armed | `ConsumeGrantChain` returns at once when `_burstFifo is null` (`:1042`), and `Wires.DiskReady` / `Wires.Bg` are subscribed only while a FIFO is published (`:322–366`, `ArmBurst`'s own doc). **`ArmBurst` and `DisarmBurst` (`:1022–1032`) never move the cursors** — a cursor stays frozen from the end of one burst to the start of the next, however long that is. |
| the first burst is safe | `OnCursor` returns without checking when `seq == long.MinValue` (`ValueLog.Debug.cs:33–37`) — the initial cursor cannot trip, only one an earlier burst set. |
| what moved the ring | `Wires.Bg` is the grant relay (`BusGrant.cs:213`), logged whenever the line moves (disk and blitter grants). `Record.Seq` is the **engine's global counter** (`Engine.cs:1032`), so the gap 175 592 655 → 229 451 967 is 54 M records *across every channel*, not 54 M BG records; the BG ring is `DefaultCapacity` = 256 (`ValueLog.cs:37`) and its own `Overwritten` is 3 204 — the ring had trimmed its head past the frozen cursor. |
| which bursts | on a TOS 1.62 UK boot with the disk in A:, a burst runs in the boot's mount of A: (the read the harness's own `--floppy` boot reports at frames 645–705); the launch's first burst (~frame 900) reads with the cursor set at the mount and the ring trimmed in between. |
| the Release path is wrong too | `IndexAfter(seq)` below the window returns **0**, not −1 (`ValueLog.cs:167–187`: `if (_records[_head].Seq > seq) return 0`). So `ConsumeGrantChain`'s apparent recovery — `if (at < 0 && grant.Count > 0) _grantSeq = grant[^1].Seq` (`:1050–1051`, `:1067–1068`) — never runs for a trimmed window; Release walks all 256 held records and calls `ServeReady(Clock, …)` / `ServeGrant(Clock)` on each. `ServeReady` is latched by `_burstWanted`; `ServeGrant` does not check the record's instant against the burst: a stale edge with `Pads.BGI` high does `BurstGrants++`, `BGACK`, `_burstAt = Clock` (`:1103–1117`). |
| why the gate is green | every harness boot without a disk never arms a burst (`boot --frames 1400`, `boot --tos`, `check-boot-image`); the disk checks burst back-to-back, so no cursor is ever outside the window there. `scripts/validate.sh` boots no app from the desktop at all (§1's last row of #687's record: no launch door — #698). |
| the driver | a scratch console project referencing `src/TheST.Machine/TheST.Machine.csproj` and `src/TheST.Emulator/TheST.Emulator.csproj`: `new Machine(TheST.Machine.Monitor.Mono)`, `LoadRom(tos162uk.rom)`, `Insert(0, "718297d3b38e787b")` (the STX in a store copy), `m.Start()`, then per frame `m.Engine.Run(f * Ticks.Frame)`; pointer posts through `m.Controllers.Move(dx, dy, left, right, now)` at `paintFrame + 20`: `(33,44)` double-click (select, then two clicks 5 frames apart), 90 frames later `(86,170)` double-click — DISK A then `WORDPLUS.PRG`. Build **Debug** (assertions are compiled out of Release: ADR 0008 §6). |

## 2. The asks, in the order to take them

1. **A1 — reproduce on a fresh tree and read the two numbers.** Run the driver on `f38da28e` (Debug) and
   quote the assertion with its frame, the frozen cursor's seq, the window's oldest seq and
   `Overwritten`. Confirm which burst set the cursor (the boot's mount read) and which one trips
   (the launch's first) — the driver's `f == 900` trace line and the `ArmBurst` point at `Disk.cs:588`
   (`Flush`) / `:531` are the two ends. Deliverable: a comment on #705 with the frames.
2. **A2 — the fix.** When a burst is armed there is nothing to serve from before it: advance both
   cursors to their log's newest record in `ArmBurst` (and only there — a cursor that goes stale *while*
   a burst is in flight is the real overrun and the assertion must keep catching it). That also repairs
   the Release scan above without touching `ValueLog`. Check the sound path (`ConsumeSoundRequest`'s
   `_sreqSeq`, drained every wake while `SoundEnabled`) and `Wires.Bus`'s `_busSeenSeq` (drained every
   wake) so you do not clamp what is already fresh.
3. **A3 — the witness.** The driver's TOS 1.62 launch runs past frame 950 in **Debug** with no
   assertion (and the editor still reached in Release — the #687 probe-shell flow: DISK A (33,44),
   `WORDPLUS.PRG` (119,214), OPEN FILE OK (402,305), alert OK (260,252), editor `A:\TEST`); `BurstGrants`
   and the folds unchanged (§3).
4. **A4 — the row that would have caught it.** In `tools/validation-harness/CheckDisk.cs` (the check that
   grades the burst, not the nearest ring command): a Debug row that runs a transfer, lets the BG log trim
   with no burst in flight (`Overwritten > 0`), then starts another burst — red today (Debug throws, and
   Release would read the trimmed window), green after A2. Move `check-disk`'s count in §0 (64 today) and
   add it to the record's table.

## 3. The bar to reproduce

- The checks of §0 — 29 / 106 / 64 / 9 / 13 / 27 / 27, 0 FAIL; `scripts/validate.sh` as the tree leaves
  it (G8 is the box's — quote it with the host and `loadavg`, the budget is 11.50 ms and the quiet-box
  reading on this tree was 11.28 / 10.92 ms against the parent's 10.79 ms).
- A fix in `src/TheST.Machine` **must leave both EmuTOS folds byte-identical** —
  colour `82335cea…` / `8c4f675e…`, desktop 1121, 68 251.5 pops; mono `12c25539…` / `7ab87ff8…`,
  desktop 1191, 73 460.0 pops (measured 2026-12-28 on `ee2d745a` and `f38da28e`): no harness boot arms a
  burst with a cursor outside its window (else the Debug gate would have thrown), so the clamp is a
  no-op there. Quote the pair before and after; a moved fold means the fix changed something a harness
  run observes — stop and look, do not re-bless. `EXPECT_*` lives in `scripts/cpu-shape-check.sh`
  (`:541–547`); the TOS 1.62 pairs in `scripts/tos162-check.sh` are stale on `main` (its own rows are
  skipped without `TOS162_DIR`) and are not this ticket's.
- The record `docs/handoffs/the-st-705-after-bg-cursor-assert.md`: the assertion's two ends, the fix, the
  new row's count, the folds' pair.

## 4. Traps

1. **`seq == long.MinValue` is skipped by `OnCursor`.** A repro that has never run a burst before its
   first cannot trip — the cursor must have been set by an earlier burst, then the ring trimmed.
2. **`Overwritten` is the log's own; the seq is global.** 54 M seq between the cursor and the head is
   not 54 M BG records — the BG ring holds 256 and its `Overwritten` was 3 204.
3. **`IndexAfter` returns 0 below the window, never −1.** The `at < 0` recovery in `ConsumeGrantChain`
   is dead for a trimmed window; fixing only the assertion (or only `ArmBurst` for Debug) leaves Release
   serving 256 stale edges.
4. **Do not weaken rule 3.** A cursor that falls behind *while a burst is in flight* is the failure
   `ValueLog.Debug.cs` exists for; the idle gap is harmless only because nothing reads it.
5. **Debug only**: the throw comes from `SimTaskBuilder.SetException` (`SimTask.cs:125`); Release compiles
   the check out (ADR 0008 §6) — a green Release run is not evidence here, the driver must be Debug.
6. **No launch door in the harness** (#698): the repro is the scratch driver, or the probe shell on a
   port other than 8080 with a copy of the store (`--tos-dir /opt/data/cache/tos162-owner` for TOS 1.62).
7. **The owner's host on 8080 is his session.**
8. **Frame numbers move with the tree**: #687's fix moved TOS 1.62's desktop from 649 to 567 — quote the
   frame with the tree it was read on.

## 5. Reading list

- **#705** (body); **#687** (`docs/handoffs/the-st-687-after-tos162-wordplus-halt.md` §6); **#698** (the
  harness's desktop-launch door); **#43** (rule 3); **#434** (the SCU's `RDY`/`BG` subscription guard).
- `design/scheduler.md` §4; `design/validation.md` §3 (G7).
- `src/TheST.Machine/ValueLog.cs` (`:37`, `:144–215`), `ValueLog.Debug.cs` (`:31–58`), `Record.cs`,
  `Engine.cs` (`:1019–1032`), `Chips/SystemControlUnit.cs` (`:164–165`, `:270–370`, `:1022–1120`),
  `Chips/BusGrant.cs` (`:213`), `Chips/Disk.cs` (`:530`, `:575–600`).
- `tools/validation-harness/CheckDisk.cs`, `WindowChecks.cs`, `ChipTrace.cs`, `Program.cs` (`:170`,
  `:439`); `scripts/validate.sh`; `scripts/cpu-shape-check.sh` (`:541–547`).
- `/opt/data/cache/scratch-687/driver/Program.cs` (the #687 session's repro, while the scratch lasts).

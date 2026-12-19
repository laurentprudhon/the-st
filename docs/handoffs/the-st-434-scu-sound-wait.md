# #434 — the SCU's sound wait spins forever on a stale burst cursor (owner's braindamage sitting: frozen shell)

**Session brief, written 2026-12-19 on the owner's host (WSL).** Numbers taken on `0aaa7952`
(`origin/main` at write time — the closing handoff of #424; sources identical to the merge
`cea99599`). Ticket **#434** (filed 2026-12-19 from the owner's #412 sitting report: *"after trying
the 'braindamage' demo, i can't power off or reset the machine, and the screen is black"*) is **open
and the frontier** — the owner said he will fix #434 before testing games again. Single ticket; no
session alternative.

Read the ticket's body first: it carries the `dotnet-dump` measurements this brief summarises (the
SCU / Engine field values on the frozen live Host). This is a machine-path ticket: **the fix is
expected to move no record, no fold, no golden** (no boot sets `SCNTL` bit 0), but that is a forecast
— measure it (§3) and treat a moved pair as a bless ask, never as bookkeeping to cut.

## §0 — the block to run first

```bash
git fetch -q origin
git worktree add -b 434-scu-sound-wait /opt/data/the-st-wt/434-scu-sound-wait origin/main
cd /opt/data/the-st-wt/434-scu-sound-wait

# the fresh-worktree setup, same as every worktree
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-434
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-sound | tail -1              # sound PASS — the PSG's arithmetic, the requester's … and the committed block
$H check-sound | grep -c '   ok '     # 123
$H check-sound-boundary | tail -1     # PASS (the requester's FIFO/divider/split/D2 rows, Debug only)
$H cpu-tests --corpus mame --quiet | grep 'exact-clock tests'   # 317,500 (4 x bus + internal == length: 100.0 %)
$H boot --frames 1400 --out "$TMPDIR/fold" | grep -E 'digest_sha256|stream_sha256|frames_to_desktop'
# digest_sha256=6b42ff6e0f58…  stream_sha256=859b48161ceb…  frames_to_desktop=939   (~2 min, Debug)
bash scripts/check-layers.sh | tail -1  # layers PASS — Host → Emulator → Machine
```

The fold pair above is the colour bar of `scripts/cpu-shape-check.sh` (:443–445, `--frames 1400`,
Debug, from the repo root): `EXPECT_DIGEST=6b42ff6e`, `EXPECT_STREAM=859b4816`,
`EXPECT_DESKTOP=939`, and the mono pair at `:447–449` is `bba91c42` / `1bcfebfc` / `929`
(`boot --frames 1400 --monitor mono`). This ticket adds no record: **the pair must come back
unchanged** and no bless is asked for; if it does move, stop and take the bless path (§3).
`boot --frames 300` fails its settle cut — use 1400.

## §1 — What the tree hands you

| the tree today | where |
|---|---|
| `WaitForAwaiter` (the SCU's multi-wire await): `IsCompleted` is the **OR** of `_instant <= _chip.Clock` and `Log(wire).HasRecordAfter(cursor)` for every wire passed; `Register` calls `Engine.WaitForEither` | `Chip.cs:222-290` (`IsCompleted` :269-274, `Register` :285) |
| `HasRecordAfter(seq)` is *the newest record in the ring has Seq > seq* — **Instant is not consulted** (`_count > 0 && _records[(_head + _count - 1) & _mask].Seq > seq`), so a record in the future, or any record from earlier DMA activity still in the 256-record ring, counts | `ValueLog.cs:213`; `IndexAfter` :167; `DefaultCapacity = 256` :37 |
| `SystemControlUnit.Run()` — the SCU's wake loop: `ConsumeBusRecords()` (advances `_busSeenSeq = record.Seq` over **every** record in the Bus ring, any instant) → `ConsumeGrantChain()` → `ApplyReset()` → `if (SoundEnabled) ConsumeSoundRequest()` (advances `_sreqSeq`, **breaks at `record.Instant > Clock`**) → `_answerInstant` handling → `NextEvent()` → the inner `while (due <= Clock) { HandleEvent; … }` with its guard **`if (++guard > 2000) throw new InvalidOperationException("scu spin")`** → `wakeAt = min(_answerInstant, due)` → the three-way await | `SystemControlUnit.cs:268-342`; `ConsumeBusRecords` :416-441; `ConsumeSoundRequest` :451-465; `NextEvent` `SystemControlUnit.Raster.cs:346`; the guard :302-311 |
| the three-way await: (a) `_burstFifo is null && !SoundEnabled` → `WaitFor(wakeAt, Bus, _busSeenSeq)` (:317-321); (b) **`SoundEnabled` → `WaitFor(wakeAt, Bus, _busSeenSeq, DiskReady, _rdySeq, Bg, _grantSeq, SoundRequest, _sreqSeq)`** (:323-331) — passes the two burst wires **regardless of `_burstFifo`** ← the defect; (c) else (`_burstFifo` live, sound off) → `WaitFor(wakeAt, Bus, DiskReady, Bg, default)` (:332-340) — correct | `SystemControlUnit.cs:314-340` |
| `ConsumeGrantChain()` is the **only** place `_rdySeq` (:1028) and `_grantSeq` (:1045) move, and its first line is **`if (_burstFifo is null) return;`** (:1013). `ArmBurst` :993 / `DisarmBurst` :1000 (`_burstFifo = null`) | `SystemControlUnit.cs:1006-1055` |
| the design's own rule, already written in `ArmBurst`'s doc comment: *"`RDY` and `BG` are registered only while a FIFO is published, because nothing else can move them … With no transfer in flight the subscription could not fire, so not arming it changes no state, no output and no later sample"* | `SystemControlUnit.cs:984-991` |
| who moves those wires: `Disk.cs` writes `Wires.DiskReady` inside its block loops (:589-591, :697-699) and arms/disarms the FIFO around the transfer (:531/563, :588/680, :653/696), waiting on `Wires.Bgack` (:605-620); the CPU grants `BG`; the Sound chip writes `Wires.SoundRequest`. `SoundEnabled => (SoundControl & 0x01) != 0` (SCNTL `$FF8901` bit 0) | `Disk.cs`, `SystemControlUnit.Sound.cs:121` |
| the gate that turns a stuck engine into a dead shell: `MachineHost._gate` guards `Tick` (:388-401) around `Engine.Run(_deadline)`, and `PowerOn` (:157), `PowerOff` (:194), `Insert` (:228), `Eject` (~:258), `Reset` (:333), `RunTicks`, `StepInstruction`. `Pause` (:350) / `Resume` (:353) do not take it. The projections (`status`) read fields without the gate — so a stuck shell still **answers** status, frozen | `src/TheST.Emulator/Host/MachineHost.cs` |
| the dump's numbers (ticket body): SCU `Clock` = `Engine.MachineTime` = 4 879 257 512 (equal, frozen); `_burstFifo = null`, `_bgack = 0`, `_burstAt = -1`; `_rdySeq = 709 326 182` while the newest `RDY` record in the ring is **Seq 709 326 203** (Value 1, Instant 3 607 187 864) → `HasRecordAfter(_rdySeq) = true`; `_grantSeq = 709 326 197` = newest `BG`; `_sreqSeq = 1 002 283 189` = newest `SREQ` (Value 1, Instant 4 879 257 512); `_soundAddress = 181 010`, `_soundFrameTop = 242 782`; `_recordSeq = 1 002 283 191`; Bus newest = `_busSeenSeq` 1 002 283 188; `Engine._immCount = 1`, `_datedChips = 3`, `_minDateInstant = MachineTime` | #434 body |
| the bench the witness can use: `BlockChecks`' `Bench` (:700-810) — `Enable(at)` writes `SCNTL` bit 0 (`$FF8901` 0x01/0x03, :729), `Program(at, base, top)` (:735), `RunTo(instant)` (:801); every existing `Dma(mode)` row (:309) runs a **fresh** Engine whose RDY/BG rings are empty, so `HasRecordAfter` is false and none of them can see this defect | `tools/validation-harness/BlockChecks.cs`; `check-sound` = `PsgChecks.Run` (`Program.cs:220`) → `RequesterChecks.Run`, `MicrowireChecks.Run`, `BlockChecks.Run`; 123 `ok` rows today, `scripts/validate.sh:552` names 123 |

Green and must stay so (re-taken on `0aaa7952`): check-sound PASS, 123 `ok` rows; the colour pair
`6b42ff6e… / 859b4816…` desktop 939 and mono `bba91c42… / 1bcfebfc…` desktop 929; corpus 317 500 /
317 500 (127 files); layers PASS.

## §2 — The ticket's asks, in order

### A1 — the fix (`TheST.Machine`)

The rule the design states (and the one this ticket lands): **watch `RDY` and `BG` only while a
burst FIFO is published.** In `SystemControlUnit.Run()`'s `SoundEnabled` branch (:323-331), await
the four wires while `_burstFifo` is not null and Bus + SoundRequest only while it is null — pick
the matching `WaitFor` overload (`Chip.cs:167-220`: `WaitForOneAwaiter` is one wire; `WaitForAwaiter`
takes two to five, absent ones `default`/0). Keep the `wakeAt` computation and the `if (_burstFifo is
null && !SoundEnabled)` branch as they are; the else-branch (sound off, burst live) stays three wires.

Optional belt, decided in the record: `DisarmBurst()` could also drop the two cursors onto the ring
tails (or `ConsumeGrantChain` could advance them before its early return) so a stale cursor can
never exist again. Prefer one, not both, and say which; the wire-list fix is the design's own
sentence and the only one with a zero-cost argument. Either way the ticket's mechanism must be
described in a comment at the changed line, naming the dump (a cursor left behind by an earlier
burst, `HasRecordAfter` true without a burst in flight, the await completing synchronously).

Check the other `await WaitFor(` sites while there (re-derive, don't inherit: 18 hits in
`src/TheST.Machine/Chips/*.cs` today — SCU 3, Disk 4, Floppy 3, Blitter 2, Video 2, one each in
Acía/Controllers/Sound/Timers): the defect needs a subscribed wire whose cursor the chip doesn't
advance while the state permits. Only the SCU's three-way await does that today; confirm rather
than assume.

### A2 — the witness row (red before the fix, green after)

A row in `check-sound`'s block section (`BlockChecks.Run`, a new section beside `TheDmaMix` — the
bench already has `Enable`/`RunTo`), whose subject is **the SCU's wake loop with a stale burst
cursor and the channel enabled**:

1. a bench whose RDY (or BG) ring holds a record after the SCU's cursor with `_burstFifo` null —
   the cheapest deterministic door is to append one `DiskReady` record (the harness is
   `InternalsVisibleTo` the Machine: `Engine`/`ValueLog` internals are reachable; or drive the
   Disk chip's burst once, then let it disarm) — then `Enable(at)` + `RunTo(FrameTicks)`;
2. **the guard is part of the row**: before the fix the await completes *synchronously* inside
   `Execute* → Continuation.MoveNext()`, so the call never returns and no row prints anything — a
   check that hangs is not a red row. Run the frame on a background worker with a wall timeout
   (`Task.Run(() => bench.RunTo(...))` + `Task.Wait(TimeSpan.FromSeconds(2))`, FAIL with the
   sentence on timeout; thread-pool threads are background threads, so the process can still exit
   and print the failure). Prove it red first on the unfixed tree, then green on the fixed one;
   keep both verdicts in the record;
3. assert after the fix: the frame completes, `MachineTime` advanced by `FrameTicks`, and the
   SCU's own counters (`WakeLoops`/`Events`) moved a sane amount — a row that only says "did not
   hang" should also show it ran;
4. the row changes check-sound's count (123 → 124): bump the step label at `scripts/validate.sh:552`
   in the same commit with what added it (the label-count rule — re-read the label after your last
   edit to the check file and quote the check's own `grep -c '   ok '`).

### A3 — the gate, the record, the close

Build Debug and Release; run `scripts/validate.sh` on a quiet box (stash docs with
`git diff > <scratch>/434-docs.patch && git checkout -- …`, never `git stash` — siblings share the
stack) and keep its stdout in `/opt/data/cache/scratch/434-gate.log`. Quote the stamp it writes, the
`ok`/`FAIL` counts and G8 with `loadavg`. Then `scripts/cpu-shape-check.sh` (corpus, folds, G8,
interface, comments checker) — this ticket's bar is **PASS on both**; then merge the PR, close
#434 with the graded table, and write the after-record (`docs/handoffs/the-st-434-after-*.md`).
The sitting round itself (#412) is the owner's, not the session's.

## §3 — the bar to reproduce

| witness | reading on `0aaa7952` (re-taken in this session) |
|---|---|
| `check-sound` | PASS, **123 `ok`** rows (on `0aaa7952`, run in the #424 worktree) |
| `check-sound-boundary` | PASS (`SoundChecks.Run`, Debug) |
| `cpu-tests --corpus mame --quiet` | **317 500 / 317 500**, 127 files, 0 failures |
| colour fold (`boot --frames 1400` Debug, from `scripts/cpu-shape-check.sh:443-445`) | `digest_sha256=6b42ff6e…`, `stream_sha256=859b4816…`, `frames_to_desktop=939` |
| mono fold (`--monitor mono`, `:447-449`) | `bba91c42… / 1bcfebfc…`, desktop 929 |
| `scripts/validate.sh` (last graded tree: `97f225b4` on `deacf13c`, stamp `runs/20261219T153826Z`) | PASS — 2 971 `ok`, 0 `FAIL`, G8 7.36 ms of the 7.50 budget (desktop 6.64), `pops_per_frame` 38 572.2 |
| `scripts/cpu-shape-check.sh <parent>` | five verdicts green on the branch's own tip; folds against the constants above; the script's own `EXPECT_*` is the authority |

The bar for this ticket: **the fix's own row red→green, the full gate green, and the pair / traces
unmoved**. Frame-time note: the fix only removes two wire subscriptions in a state that before
froze (so no steady-state cost on a boot); a G8 read on a quiet box with `pops_per_frame` identical
is the record's line. If a **trace golden** moves (`check-scu-trace --re-bless`, `check-mfp-trace
--re-bless`) a watch change should not — a moved golden means a record changed, which this fix
must not do; re-read the change before blessing anything.

## §4 — Traps

1. **The spin is synchronous and invisible to the engine's own guards.** `Engine.Run` is inside
   `DrainInstant → Execute* → continuation.MoveNext()`; the SCU coroutine never suspends (`await`
   completes on the stack because `IsCompleted` is true), so `Clock` and `MachineTime` freeze, no
   queue entry is made (`_immCount` sits at 1 from the batch), and the SCU's inner
   `if (++guard > 2000) throw "scu spin"` (:302-311) never fires because it only guards
   `while (due <= Clock)`, not the outer loop. A diagnostic must put a wall-clock bound around the
   run (or sample the process); a hang is **not** a FAIL line.
2. **`HasRecordAfter` ignores Instant** (`ValueLog.cs:213`) — a future record or a leftover from
   boot keeps `IsCompleted` true. `IsCompleted` ORs over *all* wires passed. So (a) never "fix" the
   ring side by advancing `_sreqSeq` past a future record — `ConsumeSoundRequest`'s `break` at
   `Instant > Clock` is deliberate (the subscription wakes when that record's instant arrives);
   (b) the fix is the wire list, not the awaiter.
3. **Two branches are right, one is wrong.** `_burstFifo == null && !SoundEnabled` → Bus only;
   `_burstFifo != null && !SoundEnabled` → Bus + RDY + BG (correct); `SoundEnabled` → currently
   Bus + RDY + BG + SREQ regardless of `_burstFifo` (the defect). With the fix the SoundEnabled
   branch is conditional: four wires while `_burstFifo` is non-null, `Bus + SoundRequest` while it
   is null. Do not drop the burst wires while a burst is live with sound on.
4. **Do not try to reproduce the freeze with `boot --floppy`.** In the probe Host (same `0aaa7952`
   build, port 8081 with a copy of the store) booting either `braindamage_a.msa` or
   `braindamage_b.msa` alone did **not** freeze — A ran past 9 000 frames, B past 12 000, no
   stall; the freeze comes the moment a DMA-sound guest sets `SCNTL` bit 0 with a burst cursor
   stale after earlier floppy DMA (the demo's own loader path never got there in the probe). The
   bench is the deterministic door; the demo is the owner's replay at the end.
5. **Dumping a stuck Host (if needed again).** `dotnet tool install --tool-path <dir> dotnet-dump`
   (it fetches from the network; the box has it), then `dotnet-dump collect -p <pid> -o live.dmp
   --type Heap` (375 MB — delete it after reading), and `dotnet-dump analyze live.dmp -c "clrstack
   -all -a" -c "exit"`. `dumpobj <addr>` prints a class's fields **with values**; `dumparray` on a
   value-type array prints interior pointers; `Record` is 40 bytes stride (`0x28`), and `dumpvc
   <MethodTable> <addr>` prints one record's fields (`Instant`, `Seq`, `Channel`, `Driver`, `Mask`,
   `Value`). The wire logs are the engine's `_wireLogs` array (64 entries, index = Channel.Id:
   Bus 1, DiskReady 23, SoundRequest 24, Bg 27; `Wires.Make` order in `Wires.cs`).
6. **Server hygiene for the owner's replay.** Stop the old Host by pid (`kill`, then `kill -9` if
   the pid still lives); start with `exec` in the background command so the pid is the dotnet
   process; the token is minted at every start so a restart makes the old URL a 403; pass
   `--store /opt/data/the-st/store --tos-dir /opt/data/cache/tos162-owner`; prove from his side
   (Windows PowerShell: bare 403, token URL 200) before handing the URL over. The owner is
   currently *not* running a shell (he had it stopped: "I will fix #434 before I test the games
   again").
7. **Folds and bless.** Forecast: no movement (the boot never enables DMA sound; fresh Engine has
   empty RDY/BG rings and `SoundEnabled` false → the Bus-only branch, unchanged). Measure on the
   branch before claiming it; if the pair *does* move, both tubes + both traces re-bless as one
   `bless(#434)` commit after the owner's word, and the PR never touches `EXPECT_*`.
8. **Two gates.** `scripts/validate.sh` is the row gate and the G8 reading; `scripts/cpu-shape-check.sh
   <parent>` is the corpus + folds + interface + comments gate. The ticket's bar is PASS on both;
   quote each in its own line.

## §5 — Reading list

- [#434](https://github.com/laurentprudhon/the-st/issues/434) — the dump table, the mechanism and
  the fix paragraph.
- [#412](https://github.com/laurentprudhon/the-st/issues/412) — the owner's sitting ticket (M1).
- `src/TheST.Machine/Chips/SystemControlUnit.cs` — `Run()` :268-342 (the await :314-340),
  `ConsumeBusRecords` :416-441, `ConsumeSoundRequest` :451-465, `ArmBurst`/`DisarmBurst` :979-1004,
  `ConsumeGrantChain` :1006-1055.
- `src/TheST.Machine/Chip.cs` :167-290 — `WaitFor` overloads and `WaitForAwaiter.IsCompleted`.
- `src/TheST.Machine/Engine.cs` :247-310 `Run`, :354-… `DrainInstant`, :712-731 `WaitForEither`.
- `src/TheST.Machine/ValueLog.cs` :37, :167, :213.
- `src/TheST.Machine/Chips/Disk.cs` :520-700 — the burst, `Wires.DiskReady`, `ArmBurst`/`DisarmBurst`.
- `src/TheST.Machine/Chips/SystemControlUnit.Sound.cs` :121 `SoundEnabled`, :374-430 `SoundSlotAt` /
  `SoundSlot`.
- `src/TheST.Emulator/Host/MachineHost.cs` :56 `_gate`, :157 `PowerOn`, :194 `PowerOff`, :228
  `Insert`, :333 `Reset`, :350/:353 `Pause`/`Resume`, :388-401 `Tick`.
- `tools/validation-harness/BlockChecks.cs` :309 `Dma(mode)`, :700-810 the `Bench` (`Enable` :729,
  `Program` :735, `RunTo` :801); `PsgChecks.cs` :43-70; `Program.cs:220` (`check-sound`).
- `scripts/validate.sh:552` (the sound step label), `scripts/cpu-shape-check.sh:443-449` (folds).
- `docs/handoffs/the-st-424-audio.md` (closed brief: the fold constants, the reading protocol);
  skills `the-st-handoffs` and `the-st-68000-core`.

# `the-st` — `#101` the peripherals' reset input: which chips take `/RESET`, and what it clears

**This one is a measurement before it is a build.** `#92` landed the line and no receivers: the wire, the
pin and the instruction's two edges exist, nothing subscribes, and a subscriber *can move the boot*
(EmuTOS sets the MFP's vectors and the video base around its own `RESET`). So the ticket's first act is a
reading, not a mechanism — subscribe one candidate at a time and say which of them the reference machine's
reset actually costs this tree.

**Numbers** re-taken 2026-12-11 on `origin/main` `36e243a` (the `#88` merge), Debug, from the worktree root:

```
--corpus mame                    317,500 / 317,500, exact-clock 317,500 (100.0 %), T2 corrections 4,445
--corpus clk --dir tests/680x0/full  864,218 / 1,000,060, exact-clock 819,372 (81.9 %)
decode-golden                    65,536 / 65,536
boot --frames 800                89804647… / 18dfb5fc…, desktop 786, 38 071.4 pops, 15 204 bus cycles a frame
folds --frames 1400 colour       4c060260… / 59ceddae…, desktop 786, 37 646.5 pops
folds --frames 1400 mono         b60344df… / b475e68b…, desktop 776, 40 301.3 pops
cpu-surface                      0 divergences
```

**The body's boot figures are filing-day and stale**: it says the desktop arrives at frame 602 with
34 122.2 pops a frame, which was `#92`'s tree. On this tree it is **786 and 38 071.4** (`--frames 800`),
and 786 / 37 646.5 on the 1400-frame fold. A brief that quotes the old pair against a new fold reads as a
moved machine; quote the fold's own pair with the fold's own command.

## 0. The worktree

```bash
git worktree add -b 101-the-reset-input /opt/data/the-st-wt/101-the-reset-input origin/main
cd /opt/data/the-st-wt/101-the-reset-input
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
scripts/fetch-m68000-microcode.sh          # the comments checker and every microcode-walk read it
git status --short                         # empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug            # Build succeeded
dotnet build TheST.sln -c Release          # validate.sh runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H cpu-tests --corpus mame                 # 317,500 / 317,500, exact-clock 100.0 %
$H boot --frames 800 --out /tmp/b0         # 89804647… / 18dfb5fc…, desktop 786, 38 071.4 pops
```

**Do not work in `/opt/data/the-st`** — it is shared with other sessions. **Never `git add -A`**: stage the
files you mean, by name. A brief or a build in the shared clone disturbs whoever is measuring there.

## 1. What the tree hands you

| the body's premise | the tree today |
|---|---|
| `Wires.Reset` carries the level, `Pins.RESET` reads it | **true, and the wire has exactly one writer**: `DriveReset(bool)` (`M68000.ControlStores.cs:517`, `Write(Clock, Wires.Reset, 0x1, …)`), called twice in the `RESET` script. `Pins.RESET` (`M68000.Pins.cs`) reads `Engine.ValueAt(Wires.Reset, Clock) & 1`. **Nothing else writes the wire — not even the power-on pull**: a boot's log carries two records, both the instruction's |
| the instruction holds the line 124 clocks, and a chip can be woken inside the hold | the script is `M68000.Scripts.cs`'s `case 0x4E70` (~8172): `rset1`/`rset2` idles, `DriveReset(true)` at `rset2`, 31 passes of `rset3`/`rset4` (`4 + 4 × 31 = 128` clocks derived, the line low for **124** of them), `DriveReset(false)` in `rset5` before its one `TrailingFetchAsync`. Three numbers are in play — 124 on the pin, 128 as the charge row, 132 as the family's total in `tests/680x0/LENGTH.md` §4 — and **none of them is this ticket's to settle** |
| each chip already has a reset entry point — `SystemControlUnit.Reset()`, `TimersAndEvents.Reset()`, `Stubs.cs`'s `Sound`/`Disk`/`Controllers.Reset()` | **three exist, not five, and `Stubs.cs` is gone.** `SystemControlUnit.Reset()` — the SCU, which the ticket's own scope says does *not* take the instruction (its `Reset()` is the power-on entry its `Launch` calls, `SystemControlUnit.cs:1460`). `TimersAndEvents.Reset()` — the MFP: `_r` cleared, `_inputs` at the lines' rest, `_pending`/`_enabled`/`_masked`/`_inService`, the four expiries at `long.MaxValue`, `_tai` cleared, `_irqAsserted` false. `Sound.Reset(long instant)` — registers, pages, the three tone counters, the noise LFSR, the envelope, `_clock = instant`. **`Video`, `Disk`, `Controllers`, `Acia6850`, `Blitter` have no `Reset()` at all** |
| the wake vocabulary is there | `ReadNext(from, Wires.Reset)` (`Chip.cs:152`) for a chip that arms one subscription, or `WaitFor(t, wire1, seq1, …)` where the loop already arms several — **the MFP's own loop is that shape already** (`TimersAndEvents.Run`: `Wires.MfpSelect`, `Wires.De`, `Wires.SoundFrameEnd`, `Wires.FloppyDone`, four cursors and one deadline), so `Wires.Reset` joins an existing wait rather than adding a loop |
| nothing subscribes | **true**: no chip's `Run` loop reads `Wires.Reset`. The census is one grep, `grep -rn Wires.Reset src/` → the writer, the pin, and nothing else |
| the boot executes `RESET` | **true** — it is why `#92`'s pair moved. A Debug boot's `Wires.Reset` log holds the two edges, and their instants are the pin's timeline |

**And the instrument does not exist.** No check reads `Wires.Reset`, and `boot`'s report does not print it:
the timeline the body calls "the cheap witness" is a *row to write*, not a reading to take.

## 2. The questions, in the order they can invalidate each other

1. **What does the pin's timeline actually read?** The two records' instants and their difference, on a
   program that runs `RESET` — is it 496 ticks (124 clocks) on this tree, and does the release precede the
   `rset5` read? If the timeline is not what the body says, every later question is about the wrong line.
2. **Who takes it, and what is a reset's *content* for that chip?** The three `Reset()` methods exist; the
   question is whether each chip's `Reset()` clears what the reference machine clears on `/RESET`, and what
   the chips with no `Reset()` would have to clear (Video's `_shifter` and its phase, Disk's controller
   state, Controllers' ACIA windows). Answer this per chip, in the register of
   `design/emulator-limitations.md`.
3. **Does a subscriber move the boot?** The measurement the ticket exists for: subscribe one candidate,
   `boot --frames 800`, and record the desktop frame, the pops and the pair. This is the question that
   decides whether the ticket lands with its subscribers or lands as a finding plus a successor ticket.
4. **Which edge?** The instruction's hold is a *level* for 124 clocks, so a chip acts on the asserting edge
   — and a chip that is woken on a record must read `Engine.ValueAt(Wires.Reset, Clock)`, not assume the
   value carried by the wake.
5. **What is a reset at power-on?** The host pulls the line (the reset network is not a chip,
   `design/crossings.md`), and today nothing writes a record for it — so the chips' `Reset()` calls from
   their own `Launch` are the power-on path, and the instruction's edge is the only *runtime* one.

## 3. The phases, each with its instrument and its witness

**Phase 1 — the timeline row (no behaviour).** Add the harness row, not a boot dump: a
`check-reset`-shaped command (or a section of `check-bus`'s own file if the row is three lines) that runs a
minimal program — `RESET`, then `STOP` — on the `CodeBench` idiom `CheckBus.cs` now carries, and asserts
the two `Wires.Reset` records: **one edge each way, and `496` ticks between them**, with the release's
instant at or before the trailing fetch's assertion. *Witness*: the row passes on the parent's tree too (it
reads the same two records), so it is a reading of the line, not of the change.

**Phase 2 — the census of what a reset clears.** One table, one row per chip: does it have `Reset()`, what
does it clear, what does the reference machine's `/RESET` clear for it (the MFP's registers and its
vectors; the Shifter's registers and its phase; the DMA/sound registers; the ACIA's; the RTC's), and which
of those the model actually holds. This is a `design/emulator-limitations.md` §"the reset row" update, and
it is the deliverable if Phase 3 finds the boot does not survive a subscriber.

**Phase 3 — the measurement, one candidate at a time.** `Timers` (the MFP) first, then `Sound`, then any
chip Phase 2 says needs a `Reset()` written. For each: the subscriber armed at `Launch` (the asserting
edge only), `boot --frames 800`, and quote **the desktop frame, the pops and the pair** beside the
unsubscribed tree's. A moved pair is a *finding*, not a failure: it says the reference machine resets that
chip and this tree's `Reset()` is what differs.

**Phase 4 — the edge semantics.** The subscriber reads the level at its own clock (`ValueAt(Wires.Reset,
Clock)`) and re-arms from the record's `Seq`; the reset must **not** touch the engine's clock, its armed
wakes or its date, and it must **not** re-launch the coroutine.

**Landing order and the held condition.** Phase 1 lands on its own (an instrument, no behaviour). Phases 2–3
land together with the table. **A moved fold pair is a re-bless and the owner's word** — quote the measured
pair with the desktop figures in a ticket comment and wait, and do not touch `EXPECT_*` in the branch that
moved it.

## 4. The bar

`--corpus mame` **317 500 / 317 500 state and exact-clock** · `--corpus clk --dir tests/680x0/full`
**864 218 / 1 000 060** with its red-file set identical record for record and exact-clock **819 372** ·
`decode-golden` **65 536 / 65 536** · `boot --frames 800` **`89804647…` / `18dfb5fc…`**, desktop **786**,
**38 071.4** pops · folds (`--frames 1400`) colour **`4c060260…` / `59ceddae…`** (786, 37 646.5) and mono
**`b60344df…` / `b475e68b…`** (776, 40 301.3) · `cpu-surface` PASS · `comment-states.py --check` 0 in
**14** files · `scripts/cpu-shape-check.sh <parent>` with its stamp taken on a clean tree — and **G8 is the
host's number**: quote the three interleaved pairs, the parent's own absolute and a `ps -eo pcpu,args`
sample, and never re-roll for a green. On `36e243a` the box read 6.9–7.7 ms with a sibling session's
harness at 111 % CPU; a quiet reading is not owed by this ticket.

## 5. Traps

1. **A reset is not a re-launch.** Restarting a chip's coroutine re-runs its power-on writes at an
   arbitrary instant; clearing state and resuming the loop is the only shape the engine allows
   (ADR 0008/0009).
2. **A chip that resets must not clear what the *engine* owns** — its clock, its armed wakes, its date, its
   record cursors (`_selectSeq`, `_groupSeq`, `_busSeenSeq`…). Clearing a cursor re-reads records that were
   already applied.
3. **Read the level, not the release.** The line is low for 124 clocks; a wake's carried value is not the
   level at the chip's clock, and a subscriber that caches it holds the assertion for the wrong span.
4. **The SCU has a `Reset()` and is not a receiver.** Its method is the power-on entry its `Launch` calls,
   and the ticket's own scope (and the hardware) say the bus, the video timing and the arbitration are not
   reset by the instruction.
5. **`Sound.Reset(long instant)` takes an instant** — pass the edge's own instant, never `Clock` read after
   the fact.
6. **Two of the three "stubs" no longer exist as stubs.** `Disk` and `Controllers` are real chips with no
   `Reset()`; giving them one is a *new* mechanism (and Disk's controller state includes the FDC's phase),
   so it belongs in Phase 2's table with its own line, not in the subscriber's first slice.
7. **`comment-states.py --check` counts the files it is given** — 14 today; a new CPU file changes the
   number and the row is the directory's, not the ticket's.

## 6. Reading list

- #101's body and #92's record (`docs/handoffs/`); the `RESET` script in `M68000.Scripts.cs` (`case 0x4E70`)
  and `DriveReset` in `M68000.ControlStores.cs`.
- `M68000.Pins.cs`'s `RESET`; `tests/680x0/LENGTH.md` §4 (the 124 / 128 / 132 row).
- `Chip.cs`'s `ReadNext` and `WaitFor`; `SystemControlUnit.Run`'s four-wake loop as the idiom.
- `TimersAndEvents.Reset()`, `Sound.Reset(long)`, `SystemControlUnit.Reset()` — and the absence of one in
  `Video.cs`, `Disk.cs`, `Controllers.cs`, `Acia6850.cs`, `Blitter.cs`.
- `design/emulator-limitations.md`'s reset row; `design/crossings.md` §"the reset network is not a chip";
  ADR 0006 (several wakes, one resume), ADR 0008/0009 (a coroutine is long-lived).
- `tools/validation-harness/CheckBus.cs` — the `CodeBench` idiom and the row style the timeline row should
  copy.

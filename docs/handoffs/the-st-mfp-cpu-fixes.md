# #362–#369 — the MFP as the CPU sees it: pending gates, counters, control registers, EOI

> **EXECUTED — 2026-12-16, branch `mfp-cpu-fixes`: #362–#369 fixed, witnessed and closed; boot-pair re-bless asked.**
> Commits on the rebased branch: `1f4d307` (#362), `a92787f` (#363), `155322c` (#364–#366),
> `2d8c915` (#369), `f060783` (#368), `e2c7199` (#367), `3fed0d3` (docs + validate row),
> `6fd6f43` (check-io-polls IER rows, re-blessed goldens, drive-sound window). Full record:
> `docs/handoffs/the-st-362-after-mfp-cpu-fixes.md`. `check-timers-interrupts` PASS — 54
> assertions, 3 confirmed-ruling notes; `validate.sh` `runs/20261217T012137Z` all rows PASS
> except G8 7.52 ms under sibling load (parent 7.43 ms at the same load; desktop 6.68 vs 6.69);
> the canonical boot pair moved (desktop 864 → 938; first at #364–#366) and awaits the owner's
> bless — see the record; the `EXPECT_*` constants are untouched.

**`3c34614`** on `main` (`test(timers): CPU-facing MFP timer/interrupt suite with oracle comparison...`).
That commit lands the witness and the decision record only — **no product code changed**:

- `tools/validation-harness/TimersInterruptsChecks.cs` — new Debug-only command `check-timers-interrupts`
  (`Program.cs` dispatch + usage line). 54 assertions across bus reads/writes and real 68000 handler
  programs (`Guest`), plus 3 `note`s for the owner-confirmed Timer D ruling.
- `research/timers-interrupts-oracle-comparison.md` — the 26 failing rows grouped into 8 root causes,
  source/oracle/datasheet citations, and the ticket mapping.
- ADR 0013 + `design/timers-and-events.md` — dated 2026-12-16 correction blocks: Timer D §4 ruling
  confirmed; the VR S-bit `modelled-not` deferral withdrawn (#369).

On `3c34614`: `check-timers-interrupts` = **54 assertions, 28 ok, 26 FAIL, 3 notes**
(`FAIL — 26 of 54 assertion(s) differ`); `check-mfp-corners` 15 ok, `check-gpip-channels` 16 ok,
`check-timer-a` 17 ok, `check-gpip-port` 22 ok (all PASS). Nothing is fixed yet.

## Owner's rulings (2026-12-16) — quoted, these settle the two judgement calls

- **Timer D (#7): confirmed** — keep the ADR 0013 §4 ruling. Timer D is arithmetic while the USART is a
  stub: no date, no expiry, no pending source 4, no CPU interrupt; `TDDR` reads back the programmed value.
  Both oracles run Timer D live and the datasheet models all four timers; the suite asserts the ruled
  behaviour and prints `note`s for those three differences. **Do not fix Timer D; no ticket exists.**
- **VR S-bit flip (#10): no longer deferred** — the `modelled-not` in ADR 0013 §5 is withdrawn (ticket
  #369). Clearing `VR`'s S bit must clear `ISRA`/`ISRB` and re-evaluate `IRQ`, per datasheet §4.3.4 and
  both oracles.

Annotations and the comparison report are already updated to say this; do not revert them.

## Ticket table

| # | Title | Suite rows | Root cause | Depends on |
|---|---|---|---|---|
| #362 | MFP pending latch is ungated and IERB writes/readback are wrong | 6 | §1+§2: `SetPending` unconditional; IERB mask inverted; `_r[0x0B]/[0x0D]` stale after IER clear | — |
| #363 | MFP timer data reads return the reload value, not the live down-counter | 4 | §3: `CaptureCounters` reads never-decremented `_xCounter`; `check-mfp-corners` `TheLatch` encodes the defect | — |
| #364 | MFP stop/restart discards the timer main counter | 2 | §4: `RestartCounters` reloads from data on stop/restart; datasheet §6.2.2 preserves it | #363 helper |
| #365 | MFP timer control writes restart every timer and restart on unchanged values | 4 | §5: one `RestartCounters` recomputes A/B/C/D on any control write | #364/#366 |
| #366 | MFP timer control registers store unused bits and break the stopped-data load | 4 | §6: TACR/TBCR raw bytes, TCDCR raw `FF` not `77`; `LoadStoppedCounter` tests raw byte | #365 |
| #367 | MFP pulse-width timer controls decode as event count instead of delay | 2 | §8: bit 3 treated as event count; both oracles only treat exact `0x08` as event count and mask 9–15 to delay | #366 |
| #368 | MFP Timer B event count ignores AER bit 3 and the DE release edge | 2 | §9: `ApplyInputs` counts only asserting DE records; AER bit3=0 counts release | — |
| #369 | MFP VR S-bit clear does not clear ISR or re-evaluate IRQ | 2 | §10: `Register` case `0x17` stores and returns; deferral withdrawn | — |

All are labeled `bug`; each issue body carries the full evidence and row names. Fix order in one
session: **#362 → #363/#364/#365/#366 → #369 → #368 → #367**, tests and gates after each slice. One
worktree, commits per ticket (or per coherent pair) on `main` only after the full gate.

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b mfp-cpu-fixes /opt/data/the-st-wt/mfp-cpu-fixes origin/main
cd /opt/data/the-st-wt/mfp-cpu-fixes

# the fresh-worktree setup (same as every worktree)
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-mfp-cpu-fixes
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# baseline on 3c34614 (expected trailing comments)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-timers-interrupts | tail -3
# 28 ok, 26 FAIL, 3 notes; timers-interrupts FAIL — 26 of 54
tools/validation-harness/bin/Debug/net11.0/validation-harness check-mfp-corners  | tail -1  # mfp-corners PASS (15 ok)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-gpip-channels | tail -1  # gpip-channels PASS (16 ok)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-timer-a     | tail -1  # timer-a PASS (17 ok)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-gpip-port   | tail -1  # gpip-port PASS (22 ok)

TMPDIR="$TMPDIR" bash scripts/validate.sh
```

The suite is not in `scripts/validate.sh` yet: its job in this session is the witness; **add the
`check-timers-interrupts` block to `scripts/validate.sh` in the last slice** once it is green (already
proven: use the same `harness Debug ... | tee` shape as the MFP block at `scripts/validate.sh:551-584`,
count `   ok ` and `   note `, and fail on nonzero). Do not edit `EXPECT_DIGEST`/`EXPECT_STREAM` without
the owner's bless; if the boot pair moves (MFP pending/IRQ changes can move TOS boot timing), report
both boots (branch and parent) and ask, never self-bless. `scripts/cpu-shape-check.sh origin/main` on
a quiet tree is the final machine-side witness. Worktree only: the shared `/opt/data/the-st` tree is
other sessions' territory.

## §1 — slices, exact asks and traps

### #362 — pending/enable semantics (6 rows, 4 existing checks)

Source: `src/TheST.Machine/Chips/TimersAndEvents.cs`.

1. **Gate every pending set on the channel's IER bit.** Datasheet §4.3.1: a disabled channel is
   “completely inactive; interrupts received on the channel are ignored by the MFP”; §4.3.2: pending is
   set when an interrupt is received on an *enabled* channel. Hatari `MFP_InputOnChannel`
   (`hatari/src/mfp.c:1099-1101`) sets pending inside `if (*pEnableReg & Bit)`; Steem
   `GetInterrupt` (`steemsse-V4.2.0_R10/steem/mfp.cpp:877-881`) and GPIP (`iow.cpp:1576-1588`) gate the
   same way. `SetPending` currently (`:986`) sets `_pending` unconditionally. Best place is one helper:
   `SetPending(source, instant)` checks the source's enable bit (`source>=8` → `_enabled` high byte,
   `source<8` → low byte; verify the bit mapping in `Mfp`/`SourceMask`), and if disabled ignores the
   event (do not latch). Route timer expiry, GPIP edge evaluation, Timer A/B event counts, TAI cross-talk
   source 6 and `SetMfpInterrupt` paths through it (check `EvaluateEdges`, `SintTransition`,
   `CountDe`, `Expire*`).
2. **Fix the IERB mask.** `Register` case `0x09` (`:606-611`) currently keeps the *disabled* bits:
   `_pending &= (ushort)(0xFF00 | (data ^ 0xFF))`. Datasheet §4.3.1: a zero bit in IER clears that
   pending bit; both oracles do `IPRB &= IERB` (`hatari/src/mfp.c:2912`, `iow.cpp:1618`). Make IERB keep
   pending bits whose new `data` bit is 1: `_pending &= (ushort)(0xFF00 | data)` (IERA's high-byte
   formula is already right; keep it symmetric and test `IERB=00` and `IERB=20→20`). IER writes must
   re-evaluate `UpdateIrq` at the write instant so disabling an enabled pending source releases IRQ.
3. **One source of truth for `IPRA`/`IPRB` reads.** `ReadRegister` returns `_r[0x0B]`/`_r[0x0D]`
   (`:762-766`), but IER clear mutates `_pending` without refreshing those shadow bytes. Prefer
   deriving the read bytes from `_pending` (`(byte)(_pending>>8)` / `(byte)_pending`) or update `_r` in
   every pending/clear site; do not leave `SetPending`/`ClearPending`/IER/IPR writes inconsistent.
   Search all uses of `_r[0x0B]`/`_r[0x0D]`/`_r[0x0F]` before choosing.
4. **Fix the existing rows that encode the ungated law** (they pass only because pending is
   unconditional):
   - `CheckMfp.cs` `ChannelRow` (`check-gpip-channels`): set `Ierb`/`Iera` enable bits before the edge
     assertions; remember the IER write clears pending first.
   - `CheckMfpTimerA.cs` `IntervalMode` and `TheCrossTalk`: set `Iera` bit 5 (0x20) / `Ierb` bit 6 (0x40)
     respectively before expiry/cross-talk pending asserts.
   - `CheckMfpPort.cs` `TheDriversMoveTheLines`: enable the relevant `Ierb` lines before expecting
     pending on a falling edge.
   - Negative corners `TheFallingEdge` (an AER write that changes nothing) and `TheDdrWrite`: enable
     the channel first so “nothing pending” remains a falsifier under the new gate.
5. Expected note: changing `IERB`/`IERA` to zero also clears pending; enabling a channel later must
   not fire an event that arrived while disabled (the suite row with the timer stopped before enabling
   is the clean proof). `design/timers-and-events.md` §6 already states `IPR &= IER`; update the design
   if it says anything contradicting the gate (check §3's pending prose).

Witness rows: `a timer expiry with IERB clear sets no pending bit`; `enabling a channel afterwards does
not resurrect an event that arrived while it was disabled`; `a GPIP edge on a disabled channel sets no
pending bit`; `writing IERB=00 clears the pending bit it disables — both the state and its readback`;
`writing IERA=00 clears Timer A's pending bit — both the state and its readback`; `rewriting IERB with the
same enable value leaves Timer C's pending bit set`; plus all four existing checks with adjusted rows.

### #363 — live timer data reads (4 rows + `TheLatch` rewrite)

1. `ReadRegister` currently returns `_aLatch…_dLatch` captured by `CaptureCounters` from
   `_aCounter…_dCounter` (`:732`), which only change at expiry/reload. Datasheet §6.2.1: read captures the
   value of the *main counter* at the DS edge. Hatari `MFP_ReadTimer_AB/CD` (`hatari/src/mfp.c:1552,1596`)
   computes remaining from `CycInt_FindCyclesRemaining` via `MFP_CYCLE_TO_REG` (`mfp.c:393`); Steem
   `CalcTimerCounter` (`mfp.cpp:364-412`) from the deadline/current fraction. Compute the live value for
   A/B/C in delay mode from the same expiry and divider the scheduler uses (exact 625/48 rational; round
   within one count; suite tolerance ±4; check `TicksFor`/`Divider`/`MfpClock` helpers).
2. **Do not apply the live formula to event-count mode** (exact control 8 after #367; counter only
   changes on edges) or to a stopped timer (read returns the preserved main counter). Timer D stays the
   ruled static read; do not add D here.
3. The bus read must sample at its own bus-cycle instant; if `ReadRegister` lacks the instant, thread
   the bus-cycle instant through (the capture path and `ReadRegister` are the seam). Do not move the
   grid sampler's bus latch or make reads mutate state; `CaptureCounters` still records the DS sample
   for the register log.
4. Rewrite `CheckMfp.cs` `TheLatch` (`check-mfp-corners`): its two reads are one `Step` = 8 192 ticks
   ≈ 9.8 timer counts at ÷64 apart, and it currently asserts both equal `$C0` with the false label “no
   count between them”. Replace with an independent expected count (programmed data at first read,
   smaller by elapsed counts at second, armed data write visible only after roll-over).

Witness rows: `TCDR read at half a period answers the remaining count (~100), not the reload value 200`;
`TCDR read at three quarters answers ~50, so the counter follows time`; `TADR read answers the live
down-counter, not the reload value`; `TBDR read answers the live down-counter, not the reload value`.

### #364 — stop/restart preserves the main counter (2 rows)

Datasheet §6.2.2: stopped counting does not affect the main counter; residual prescaler count is lost.
`RestartCounters` (`:802-891`) currently sets `_xCounter = data` on every control write. On a stop
(control field 0), capture the timer's live remaining count into its main counter and drop the prescaler
residual; on a restart with no intervening data write, arm from the preserved count (Hatari
`MFP_ReadTimerC(..., true)` at `mfp.c:3274`, `MFP_ReadTimer_AB` at `mfp.c:1552`; Steem stop
`CalcTimerCounter`/preserved `mfp_timer_counter` at `mfp.cpp:161-190, 250-260`). A data write while
stopped still loads data register and counter immediately (`LoadStoppedCounter`). Coordinate with #363's
remaining-count helper and #365's per-timer split.

Witness rows: `stopping Timer C preserves its main counter — the read after the stop answers ~100, not 200`;
`restarting without rewriting TCDR continues from the remaining count (~100), not a fresh 200`.

### #365 — per-timer control-change gating (4 rows) and #366 — control masks (4 rows)

Do #366's decoding/masking and #365's change-gating together in one refactor of `Register` cases
`0x19/0x1B/0x1D` + `RestartCounters`:

- TACR/TBCR: store/read only the low nibble (bits 7–5 unused read zero, bit 4 `RESET TAO/TBO` is an
  output-reset pulse not retained — both oracles mask `&0x0F`, `mfp.c:3174,3218`, `iow.cpp:1648`).
  TCDCR: store/read `0x77` shape (bits 6–4 C, bits 2–0 D; bits 7 and 3 zero; Steem `iow.cpp:1657`;
  do not copy Hatari's raw-write corner on FF).
- `LoadStoppedCounter` must test the decoded control field == 0, not the raw byte, so `TACR=0x10`
  followed by `TADR=0x44` loads the stopped counter and reads `44`.
- Compare each timer's previous control field with its new one; if unchanged, **do nothing** for that
  timer (same-value TCDCR is a no-op). If changed, stop/capture or start/re-arm **only that timer**:
  `TACR` never moves Timer B/C/D; `TBCR` never moves A/C/D; TCDCR high nibble never moves D; TCDCR low
  nibble never moves C. D stays arithmetic (no expiry) regardless.
- Hatari/Steem references: `mfp.c:3176` (`if (pMFP->TACR != new_tacr)`), `mfp.c:3238-3330` (C/D fields
  separate), Steem `SetTimerReg` `mfp.cpp:153`; datasheet §6.2.2. Keep the existing `2 × 64` restart
  arithmetic choice; recalculate `nextDeadline`/update IRQ after a change; anchors still record every
  register write.

Witness rows #365: `re-writing TCDCR with the same value leaves the running deadline untouched`;
`a TACR write changes Timer A only — Timer C's deadline is untouched`; `a TBCR write changes Timer B
only — Timer A's deadline is untouched`; `changing only TCDCR's low nibble (Timer D) leaves Timer C's
deadline untouched`. Witness rows #366: the TACR/TBCR/TCDCR masks and `TACR bit4 is RESET TAO, not a mode
bit — a data write after it loads the stopped counter`. Update design §6's control-register row to say
per-timer, unchanged-write no-op.

### #367 — pulse-width controls 9–15 decode as delay (2 rows)

Both oracles model only exact `0x08` as event count; `0x09–0x0F` fold to delay of the low three bits:
Hatari `MFP_StartTimer_AB` (`hatari/src/mfp.c:1360-1371`, `TimerControl > 8` clears bit 3), Steem
`SetTimerReg` (`steemsse-V4.2.0_R10/steem/mfp.cpp:153-160`, masks with `MFP_TIMER_DELAY_MASK = 7`;
exact 8 takes event path). The model currently uses bit 3 as event count, so `TACR=09`/`TBCR=09` never
use the prescaler and consume auxiliary edges. Make event count exact `0x08` only; decode 9–15 as delay
with the low-three-bit divider. Update code comments and design §10.7: pulse-width itself remains not
modelled, but controls 9–15 now follow the oracles' declared delay approximation (record that ruling).
Keep Timer A interval/event checks green (`check-timer-a` 17 ok baseline).

Witness rows: `TACR=09 is the pulse-width control — both oracles run it as delay ÷4 and it expires`;
`TBCR=09 is the pulse-width control — both oracles run it as delay ÷4 and it expires`.

### #368 — Timer B AER bit 3 selects the DE edge (2 rows)

`ApplyInputs` counts only DE records with value bit 0 = 1 (asserting) and ignores the release record.
Datasheet §6.1.3: “The active edge of the auxiliary input signal is defined by the associated channel's
edge bit … GPIP3 defines the active edge for TBI.” Hatari `MFP_ActiveEdge_WriteByte` (`mfp.c:2738`,
`Video_AddInterruptTimerB`) and Steem `ComputeNextTimerB` (`mfp.cpp:754-795`) choose DE start vs end from
AER bit 3 (`MFP_GPIP_BLITTER_MASK`). Count the record whose level equals AER bit 3 (bit3=1 → asserting
value 1; bit3=0 → releasing value 0), never both. Check a change of AER bit 3 in event mode against the
datasheet/oracles (may produce a count pulse), at minimum the two DE edge rows. Fix design §2's DE/TBI
sentence that says Timer B counts the asserting edge only.

Witness rows: `Timer B event count with AER bit3=0 — ignores the DE start-of-line edge (counts the
release)` (no pending at the first active line's start, 80 200); `with AER bit3=0 Timer B counts the DE
release edge (end of line)` (pending after 81 208); keep the bit3=1 row green. Check boot pair/`_frclock`
(G6) if DE counts move.

### #369 — VR S-bit clear clears ISR and re-evaluates IRQ (2 rows)

`Register` case `0x17` (`:649-651`) returns after storing `_r[0x17]`. Datasheet §4.3.4: in-service bit
cleared whenever the S bit of VR is cleared; Hatari `MFP_VectorReg_WriteByte` (`mfp.c:3106-3145`) clears
`ISRA`/`ISRB` when S goes to 0 and calls `MFP_UpdateIRQ`; Steem (`iow.cpp:1660-1672`) clears both when
written 0 and calls `UpdateNextIrq`. On a VR write whose new S bit is 0, clear all `_inService` and
refresh `_r[0x0F]/_r[0x11]`, then call `UpdateIrq(instant)` at that bus-cycle instant so a pending lower
source asserts IRQ (Hatari only on a 1→0 transition; Steem on any S=0 write; clearing zero again is
harmless — state the chosen law in the commit and match §4.3.4). The ADR/design corrections are already
on main; add any design §5 prose if missing. Boot pair may move because software writes VR — report both,
do not self-bless.

Witness rows: `writing VR with S=0 clears the in-service bits — datasheet §4.3.4 and both oracles`;
`clearing VR's S bit clears ISRA and lets the pending Timer C interrupt run`.

## §2 — final bar and close-out

- `check-timers-interrupts` prints **`timers-interrupts PASS — 54 assertion(s)`**, 54 ok, 0 FAIL, 3
  `note`s (Timer D confirmed ruling); return code 0. Add its block to `scripts/validate.sh` after
  `check-gpip-port` and quote the printed count.
- Existing checks green with their updated rows: `check-gpip-channels`, `check-mfp-corners`,
  `check-timer-a`, `check-gpip-port`; update `research/timers-interrupts-oracle-comparison.md` from
  "26 FAIL" to green-state (leave the historical finding section; note the fix tickets and commits) and
  fix design §2 DE edge / §6 register table / §10.7 pulse-width as named.
- Debug **and** Release builds of `TheST.sln` 0 warnings/0 errors.
- `TMPDIR=/opt/data/cache/scratch-mfp-cpu-fixes bash scripts/validate.sh` PASS; on a quiet tree run
  `scripts/cpu-shape-check.sh origin/main`. If the boot pair moved, quote both boots and ask the owner;
  do not edit `EXPECT_DIGEST`/`EXPECT_STREAM`.
- Push `HEAD:main` from the worktree once all commits are ready; git identity
  `laurent.prudhon@hotmail.fr`; extract the live GitHub token from the clone's `origin` URL for `gh`
  (the exported token in the environment is stale). Comment on each ticket #362–#369 with its commit
  and the green witness rows, then close the eight tickets with `gh issue close`; no ticket for Timer
  D (#7). Leave one after-record/hand-off if the session ends with anything open.

## §3 — reading list / traps

- `research/timers-interrupts-oracle-comparison.md` — the complete evidence table, line references
  and per-row names (start here).
- `tools/validation-harness/TimersInterruptsChecks.cs` — the exact `Check(...)` rows and `Bench`/`Guest`
  helpers; `CheckMfp.cs`, `CheckMfpTimerA.cs`, `CheckMfpPort.cs` for the four existing checks.
- Oracles: `hatari/src/mfp.c` (`InputOnChannel` 1090-1135, `MFP_ReadTimer_*` 1552/1596,
  `MFP_Timer*Ctrl_WriteByte` 3150-3330, `MFP_Enable*_WriteByte` 2856/2890, `MFP_VectorReg_WriteByte`
  3106-3145, `MFP_ActiveEdge_WriteByte` 2738, `MFP_InterruptRequest` 993-1010); Steem
  `steemsse-V4.2.0_R10/steem/mfp.cpp` (`SetTimerReg` 142-300, `CalcTimerCounter` 364-412,
  `GetInterrupt` 877, `ComputeNextTimerB` 754), `iow.cpp` (1560-1672 masks/IER/VR); datasheet
  references in the report (MC68HC901 §4.1.1, §4.3.1/2/4, §6.1.1/3, §6.2.1/2).
- Traps found while writing the suite: `TheLatch`'s two reads are ~9.8 counts apart, not zero; IER
  writes clear pending *before* enabling — set pins/clear pending in the right order; Timer C's fast
  period (`data=4 ÷4`) re-expires during handlers and pollutes observations unless stopped with
  `Tcdcr=0`; `SetPending` is also reached by GPIP edges and TAI cross-talk; `_r` shadow registers are
  separate from `_pending`; `ReadRegister` may need the bus instant threaded for #363; `LoadStoppedCounter`
  currently reads raw `_r[0x19]`; `RestartCounters` is one monolithic function called from all three
  control cases; the existing `2 × 64` restart arithmetic is an existing model choice — don't change it
  accidentally.
- Ticket bodies live on GitHub (#362–#369); every row name in this brief matches the exact string in
  `TimersInterruptsChecks.cs` so `grep` can confirm it turned `ok`.

> **EXECUTED — #349 is CLOSED (2026-12-15).** Landed by `6e63ccd` (`check-io-polls`: the polled-status suite through the bus (#349)) on branch `349-io-poll-suite` off `08b3784` (the merge tip carrying #351's briefs). The work is `tools/validation-harness/IoPollChecks.cs` + `io-polled-status.tsv` (15 rows, 8 devices), registered in `Program.cs` and `scripts/validate.sh`; no product code changed (`git diff --name-only origin/main..HEAD` = those four files).
> Gate: `scripts/validate.sh` on `6e63ccd`, stamp `runs/20261215T225029Z` (log `/opt/data/cache/scratch-349/validate-349.log`), exit 1 — the only red row is G8: `FAIL  G8: 8.06 ms a frame of 20.03 (budget 7.00, 8.51 on the desktop) — n 1254, 12th Gen Intel(R) Core(TM) i7-12700H × 20, 38154.8 pops a frame (2.48 a bus cycle)`, measured at loadavg 2.15–3.17 with two sibling gates running on the host (`348-bus-boundary-suite`, `342-344-stx-fdc-fidelity`) — the ambient host, not the change. Everything else green, including `ok    io-polls: 67 assertions, 15 table rows, 8 devices`, `ok    boot: reached the desktop at 864`, colour fold `6ab59f69… / ba2b2d98…` with 38 154.8 pops and mono desktop 929 (the blessed pair as `runs/20261215T225029Z/boot` and `/mono` read). The four §0 checks reproduced: `gpip-port PASS`, `acia PASS`, `fdc PASS`, `blitter PASS` (plus `io-widths PASS`).
> Falsifiers: T-1 bench mutation (early counter byte expected $78 instead of $80) went red with `FAIL  the low counter byte advances with the groups … $FF8209=$80 … (wanted $80 → $A0)`; T-2 dropped the `scc` table row and the suite went red (`14 row(s) parsed`, 7 devices) then aborted on the missing row; both restored and the suite read `io-polls PASS — 15 table rows, 8 devices, 67 assertions`.
> Measured divergence recorded, not changed: the absent-SCC row (`$FF8C81/83/85/87`) answers the block's idle image `$FF` with 0 bus faults (the `$FF8000–$FF8FFF` idle-image law), whereas #340's §4 table said the page faults; the row and the check's section 7 name both sides. Record: #349 closure comment. No successor handoff.

# #349 — the IO polled-status suite: every status byte a guest busy-waits on — the brief

**Session** 2026-12-15, written after #340's merge and its follow-up repair (`main` at `ee9e126`).
Host the laptop (12th Gen Intel i7-12700H × 20). Numbers re-taken on `origin/main` at `ee9e126`.
Record of #340: `docs/handoffs/the-st-340-after-the-oracle-sweep.md` §4 is the polled-status table this ticket
turns into rows; §1/§8 the bus and two-layer law.

**In it:** #349 — one Debug-only, table-driven **polled-status suite** through `Machine`/the CPU bus, grading the
busy-wait loops of the blitter, FDC/DMA, MFP, ACIA keyboard/MIDI, STE sound DMA, video counter and the absent
SCC. **Named, not in it:** #348 (the table-driven bus-boundary width/lane suite), #350 (five open width/lane
rulings), #341 (video base/counter roles), #342–#344 (STX), #331–#335, the corpus. Do not change a device's
behaviour inside this ticket: a red row that names a real machine defect is a finding for its own ticket/record.

## 0. The one thing first — copy-paste, one block, env inside it

```bash
cd /opt/data/the-st && git fetch -q origin main && git log --oneline -1
git worktree add -b 349-io-poll-suite /opt/data/the-st-wt/349-io-poll-suite origin/main
cd /opt/data/the-st-wt/349-io-poll-suite
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                      # fetched, never tracked
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-349
mkdir -p "$TMPDIR"
dotnet build tools/validation-harness -c Debug
H=tools/validation-harness/bin/Debug/net11.0/validation-harness.dll

dotnet $H check-gpip-port | tail -1    # gpip-port PASS
dotnet $H check-acia | tail -1         # acia PASS
dotnet $H check-fdc | tail -1          # fdc PASS
dotnet $H check-blitter | tail -1      # blitter PASS
```

The two oracles live in the shared tree (read them there; never copy them into a worktree):

```bash
ls /opt/data/the-st/hatari/src/ioMem.c /opt/data/the-st/hatari/src/ioMemTabST.c \
   /opt/data/the-st/hatari/src/ioMemTabSTE.c \
   /opt/data/the-st/steemsse-V4.2.0_R10/steem/headers/device_map.h \
   /opt/data/the-st/steemsse-V4.2.0_R10/steem/ior.cpp /opt/data/the-st/steemsse-V4.2.0_R10/steem/iow.cpp
```

## 1. The next ticket — #349, and the alternative

**#349** — <https://github.com/laurentprudhon/the-st/issues/349>. Table-driven polled-status rows; starts from
the #340 record §4 table. **Alternative if the owner wants the address matrix first:** #348 (the bus-boundary
suite) is independent; #349 can run parallel in its own worktree provided the two checks do not edit the same
harness source file (e.g. keep `IoPollChecks.cs` separate from `IoWidthChecks.cs`).

## 2. What the tree hands you

- `docs/handoffs/the-st-340-after-the-oracle-sweep.md` **§4**: one row per device — blitter `$FF8A3C` bit 7
  BUSY (`tas` loop, completion via MFP `GPIP3`/`BINT`), FDC/DMA `$FF8604` status + `$FF8606` DMA status +
  `GPIP5`, MFP `GPIP`/`IPRA`/`IPRB`/`IERA`/`IMRA` (`GPIP5` FDC, `GPIP7` XSINT/mono, `GPIP4` keyboard/MIDI IRQ,
  pending bits in `IPRA`/`IPRB`, `old & written` clear), keyboard/MIDI ACIA status `$FFFC00`/`$FFFC04`
  (RDRF/TDRE/DCD/CTS/FE/OVRN/PE/IRQ; `TDRE` wait on send, `RDRF` wait on receive; `IRQ` level → `GPIP4`, MFP
  source 6), STE sound DMA `SCNTL` `$FF8901` bit 0 play / bit 1 repeat, `$FF8909/0B/0D` counters, `GPIP7`/Timer A
  frame end, video counter `$FF8207/$FF8209` beam poll, SCC `$FF8C81/83/85/87` absent on this 1040STE. Read the
  row's "if stuck" column carefully; the suite tests the **normal release/timeout** path, not a fault injection.
- `tools/validation-harness/CheckBlitter.cs` — `TheGuestPath` (the CPU-program row for `move.b $FF8A3C` / TAS
  wait); `CheckControllers.cs` + `MfpBench.cs` — MFP `GPIP`/timers benches and `Bench.Read(..., bytes: true)`
  (an even-address byte register needs that flag); `CheckAcia.cs`; `CheckDisk.cs` (`BusBench`/FDC status/DMA
  rows and `GPIP5` sampling); `CheckVideo.cs` / `CounterChecks.cs`; `SteIdentityChecks.cs`; `SoundChecks.cs`, `PsgChecks.cs`,
  `MicrowireChecks.cs`, `RequesterChecks.cs`; prefer the existing bench idiom you find in each, not a new one.
- `tools/validation-harness/BusDriver.cs` — `WorkloadDriver.Step(Instant, Kind, Address, Value, Byte=false)`:
  **a word step is not a byte store** (`Byte: true` for even-address byte registers; odd addresses auto-select
  byte; a word write takes the high byte for the even lane and the low byte for the odd). `BusBench` and
  `WorkloadDriver` are `#if DEBUG` — wrap the check file/call site so Release compiles.
- `src/TheST.Machine/Chips/SystemControlUnit.cs` bus-section comment (the cycle mapping and two-layer note) and
  `SystemControlUnit.Surface.cs` header; `design/system-control-unit.md` §18; the owning design sections:
  `design/blitter.md`, `design/timers-and-events.md` (MFP/GPIP edge rule), `design/disk-path.md` (FDC/DMA),
  `design/input-path.md` §2 (ACIA), `design/sound-path.md` §7 (DMA sound/SCNTl), `design/video.md` (counter).
- `the-st-virtual-chips/references/io-byte-lanes.md` (byte/word lanes and two layers), `references/check-rows.md`
  (bench traps, never run past an instant then poll backdated; a negative row passes vacuously — assert the
  value), `references/boot-failure-triage.md` (ring/peek instruments if a loop freezes).

## 3. The ticket's asks — separable slices, in order

1. **Data first**: create `tools/validation-harness/io-polled-status.tsv` (or `.json`) from the §4 table:
   `device`, `address`, `width/lane`, `polled_bits`, `release_transition`, `timeout_law`, `row_id`, and a
   `design_ref`/`oracle_ref`. The check reads the data; it does not hard-code its rows twice. Keep the pinned
   device count and assert derived device set == recorded set (the skill's data-row rule).
2. **One Debug-only check** (proposed `check-io-polls` in a new `IoPollChecks.cs`; register in `Program.cs` and
   `scripts/validate.sh`, user-facing summary line). Every row drives the **CPU bus / `Machine`** (use
   `WorkloadDriver`/`BusBench`/the guest-program pattern), asserts the polled bit transitions and that a bounded
   wait loop terminates or times out with the expected state. Minimum coverage:
   - **Blitter** — BUSY bit 7 at `$FF8A3C` (even byte; TAS/byte read) starts set by a control write, clears at
     completion; a guest `tas/ bmi` wait exits; completion's `GPIP3`/`BINT` level/edge as the MFP sees it;
     include the no-HOG vs HOG distinction the model actually supports.
   - **FDC/DMA** — `$FF8604` status byte (`BUSY`, `DRQ`/`Index`, `Track0`/`LostData`, CRC, etc.), `$FF8606` DMA
     status word (`error`, count-not-zero, `DRQ`), `GPIP5` active-low assertion/release; a status read clears
     `INTRQ` (assert before/after in the right order); a poll with no completing disk times out per the model.
   - **MFP** — `GPIP` `$FFFA01` (odd byte; active-low bits for GPIP4/5/7), `IPRA` `$FFFA0B` / `IPRB` `$FFFA0D`
     pending bits, `IERA/IERB`, `IMRA/IMRB`; edge rule `GPIP XOR AER` falls to 0; pending bit clears via
     `IPRA/IPRB` `old & written`; a timer pending wait; interrupt level to the CPU/GPIP path as available.
   - **ACIA keyboard and MIDI** — `$FFFC00`/`$FFFC04` status (even byte, high lane; odd aliases named
     divergence), `TDRE` bit 1 wait releases after a transmit slot, `RDRF` bit 0 wait releases on a received
     byte and is absent (timeout/not ready) before; `IRQ` level → `GPIP4` (MFP source 6) level.
   - **STE sound DMA** — `$FF8901` `SCNTL` bit 0 play / bit 1 repeat, `$FF8909/0B/0D` read-only counters,
     the real registers in `design/sound-path.md` §7 (`$FF8903/05/07` base,
     `$FF890F/11/13` top; `$FF8920/21` SAMPMOD, `$FF8922/24` Microwire words); a frame-end wait via `GPIP7` /
     Timer A (or the SoundFrameEnd/SINT path the model exposes); `top == base` with no repeat stops at once —
     assert the release, not only the absence.
   - **Video counter beam poll** — `$FF8207/$FF8209` running counter bytes change at the scheduled line/group
     instants (not constant `$FF`); a bounded wait for a byte to pass a value resolves; the read-only pair
     rejects stores (assert value + counter).
   - **Absent SCC** — record `$FF8C81/83/85/87` as out of scope on this board (no row or an explicit fault row
     with the model's decode); state it in the data file so it is not an omission.
3. **Negative and absence rows** assert the value as well as the absence (e.g. `TDRE` set and status `$02` at
   reset, no received byte gives RDRF clear *and* status value; do not let a feature-never-ran pass).
4. **Register once, gate once.** No product-code change expected; register in `Program.cs` + `scripts/validate.sh`
   (Debug), quote the new `ok`/`FAIL` counts in the record/PR. If a row finds a real model defect, stop, quote
   the red row and file it as its own ticket rather than editing a chip under this ticket's name.

Witness for each slice: the §0 check summary lines stay green, the new row's own answer detail names the bit,
address, instant/transition and count, and the suite can fail when a transition is withheld (prove by mutating
the data/bench or a temporary test hook; restore before commit).

## 4. The bar to reproduce

`origin/main` at `ee9e126`: `scripts/cpu-shape-check.sh` expects colour `6ab59f69… / ba2b2d98…`, desktop 864,
`38 154.8` pops; mono `a7714bb5… / 1fd9b6fd…`, desktop 929, `41 216.5` pops (read the tip's `EXPECT_*` constants;
they are the authority). A check-only ticket **passes by not moving the machine**: folds, desktop frame and
corpus unchanged against `ee9e126`; `check-gpip-port`/`check-acia`/`check-fdc`/`check-blitter` remain PASS and
the new check is PASS with its quoted count. Run `scripts/validate.sh` with its own `TMPDIR`; do not run the
shape gate's G8 beside a Debug boot (the host reading trap).

## 5. Traps

1. **Byte step vs word step** — `WorkloadDriver.Step.Byte` defaults to false (word); even-address byte registers
   (`$FF8A3C`, `$FF8207`, `$FFFA0B` is odd so auto, `$FF8800/02` even, `$FFFC00/04`, `$FF8901` odd auto) need
   `Byte: true` where even. A word step takes the high lane at even, low at odd — not "the low byte lands there".
2. **A polled read can clear the thing you're polling.** FDC status read clears `INTRQ`; do not sample after a
   read that already consumed it — the row must clone the model/branch or use `BusBench` order deliberately.
3. **Active low is not a bit set.** `GPIP5`/`GPIP7`/ACIA IRQ levels and MFP `AER` edge rule: assert the pin
   level *and* the pending bit; a `GPIP` bit value of 0 is the asserted line. `IPRA/IPRB` writes are `old &
   written`, not assignment.
4. **Never run past an instant then poll backdated** (`check-rows.md`): `WorkloadDriver` steps are staged before
   `RunTo`/`Launch`; a read appended mid-script is not taken.
5. **Negative rows pass vacuously** — assert the concrete value (`TDRE` set and status `$02`; no byte → RDRF
   clear) beside the absence. A row that only checks "no hang" can be green before the feature exists.
6. **No clones, no chip edits.** Use the existing benches/idioms; the poll suite grades observability of the
   busy-wait, not the chip's internal semantics. Keep rows in the data file; pin the count; if #348 lands a
   divergence registry, reference its row ids rather than duplicating the wording.
7. **Debug-only types.** `BusBench`/`WorkloadDriver` are under `#if DEBUG`; build both Debug and Release.
8. **Gate hygiene**: no `scripts/validate.sh` edits while a gate runs; own `TMPDIR`; commit before any gate
   stamp; quote the check's actual printed count, not arithmetic.

## 6. Reading list

- #349 (this ticket), #340 record §4 (the table) and §8 (bus law), #348 (width suite), #350 (five rulings),
  #341 (roles).
- `design/system-control-unit.md` §18; `design/blitter.md`; `design/timers-and-events.md` §6/§7 (GPIP/AER/IPR);
  `design/disk-path.md` §4; `design/input-path.md` §2; `design/sound-path.md` §7; `design/video.md` §4.
- `the-st-virtual-chips/references/io-byte-lanes.md`, `references/check-rows.md`,
  `references/boot-failure-triage.md`, `references/engine-seams.md`.
- Harness: `CheckBlitter.cs` (`TheGuestPath`), `CheckControllers.cs`, `MfpBench.cs`, `CheckAcia.cs`,
  `CheckDisk.cs`, `CheckVideo.cs`, `CounterChecks.cs`, `SoundChecks.cs`, `PsgChecks.cs`, `MicrowireChecks.cs`,
  `RequesterChecks.cs`, `BusDriver.cs`, `IoWidthChecks.cs` (for the bus-row idiom), `Program.cs`,
  `scripts/validate.sh`.
- Oracles: `/opt/data/the-st/hatari/src/ioMem*.c`, `/opt/data/the-st/steemsse-V4.2.0_R10/steem/{ior.cpp,iow.cpp,headers/device_map.h}`.

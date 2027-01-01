# #738 — Timer D: a live TDDR read and a full Timer D model (expiry, source 4, wake)

> **Brief for the next sitting.** Written 2026-12-31 from #735's boot triage. Numbers taken on `main`
> at `8df58dde` (after #735's merge; ticket #738 opened the same day). §0's block was run end-to-end in
> a throwaway worktree (removed) before this file landed. The owner lifted ADR 0013 §4's "Timer D
> stays arithmetic" ruling on 2026-12-31; this ticket is the reversal and the full timer model.
>
> **Closing state — 2026-12-31 (reworked to the gated design).** Branch `738-timer-d-live-full` (base
> `4ae933c4`), final code commit **`e6a126b2`**, PR **#739**. The owner ruled the gated shape the same
> day: Timer D's expiry is a date only while source 4 is enabled (`IERB` bit 4); while disabled its
> rollovers are arithmetic at the accesses that see them — no wake, anchor or pending (the always-armed
> first build `42af7ee2` is superseded; its measurement is FINDINGS §32). Gate on `e6a126b2`:
> `runs/20270101T210838Z` — **PASS, 4 256 ok / 0 FAIL**, G8 **7.79 ms** of 20.03 (budget 11.50, 6.88 on the desktop, n 1399, 68 249.9 pops). Witnesses: `check-timers-interrupts` **67 ok / 0 notes**, `check-mfp-corners`
> **23 ok**, trace boots re-blessed (mfp 218 905 → 219 062, `32cb303e…`; SCU 7 134 840 → 7 135 545,
> `912f83e3…`), scripted legs unmoved; six Release pairs base → gated: 7.71/6.92 → 7.81/6.88 ms
> (+0.10 overall / −0.04 desktop, within noise; always armed was +0.80/+0.70). Folds: colour
> `b89e6db9…` / `07382306…` desktop 1121, mono `6683cf56…` / `9be8d6ec…` desktop 1191 — the guest's own
> 167 Timer D interrupts (EmuTOS enables source 4 briefly at frame ~12); **blessed by the owner
> 2027-01-01** (*"bless the pair and merge"*): the constants are applied in the bless commit and PR
> #739 merges (the gates were not re-run after the bless, at the owner's word). Speedball 2 reaches its
> intro; Spectrum 512 reaches its editor on the P1-patched disk under EmuTOS 1.4. After-record:
> `docs/handoffs/the-st-738-after-timer-d-live.md`. **Merged as `fb68e274`** (PR #739), 2027-01-01.

## 1. the ticket and the small alternative

**#738** — make Timer D a real MC68901 timer: a live `TDDR` down-counter read, expiry, source 4
pending, the wake list, and the same stop/restart/armed-write/remainder laws as Timer C. Today the
model (on `8df58dde`) is arithmetic-only: `UpdateTimerD()` arms no date (`_dExpiry = long.MaxValue`),
there is no `ExpireTimerD`, no source 4 pending bit, `CaptureCounters` answers `_dLatch = _dCounter`
forever, and `TCDCR`'s low field cannot start or stop it.

Two shipped witnesses:

- **Speedball 2 (Pasti Original).stx** (`c2ddc582…`): after #735 the disk loads under EmuTOS 1.4 UK and
  TOS 1.62 UK, then the guest's timer calibration waits at `$0108B6` (`cmp.b (a2),d3 ; bne.s`, reading
  `TDDR` at `$FFFFFA25`) for the counter to reach `1`. With a scratch live-read build (not committed)
  the same 5 000-frame boot reaches the intro screen ("ATTEMPTING TO REGAIN PUBLIC INTEREST. THE SPOR",
  `final.ppm` sha256 `bc00805f…a7006`). See `docs/handoffs/the-st-735-after-stx-track-image-size.md` §3.
- **Spectrum 512** (`design/emulator-limitations.md` M10, #693): its VBL handler arms Timer D
  (`ori.b #$04,$FFFA1D` at `$B8CA`) and its startup waits at `text+$5C5E` on the callback its Timer D
  handler would run (`$BF54`); the handler is never reached.

The small alternative is a **live-read-only slice** (fix `CaptureCounters` and a minimal counter) which
would unblock Speedball 2's intro but leave Spectrum 512's interrupt unanswered and keep `TDDR`
expiry untestable. The owner asked for "a live timer D (and a full timer D model)", so the full model
is the ticket; take the live read and the expiry as one mechanism (a live read needs a running
deadline), not as two landings.

## 2. §0 — the one thing first

Run this block as one command string (a fresh shell does not inherit the exports):

```sh
cd /opt/data/home/the-st && git fetch -q origin \
  && git worktree add -b 738-timer-d-live-full /opt/data/home/the-st-wt/738-timer-d-live-full origin/main \
  && cd /opt/data/home/the-st-wt/738-timer-d-live-full \
  && export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
  && dotnet build TheST.sln -c Debug -v q \
  && dotnet build TheST.sln -c Release -v q \
  && H=tools/validation-harness/bin/Debug/net11.0/validation-harness \
  && $H check-timers-interrupts | tail -2 \
  && $H check-mfp-corners | tail -2 \
  && $H check-mfp-trace | tail -3 \
  && $H boot --frames 1400 --out /opt/data/cache/scratch/738/boot-base >/dev/null 2>&1 \
  && grep -E '^(digest_sha256|stream_sha256|frames_to_desktop|pops_per_frame|frames_run)' /opt/data/cache/scratch/738/boot-base/run.state
```

Expected on `8df58dde` (all quoted from the tree):

```
timers-interrupts PASS — 59 assertion(s)                  # 3 of them print `note` (the Timer D ruling)
mfp-corners PASS                                          # 15 assertions
mfp-trace PASS                                            # scripted golden 5356534367e91ead…, 4 840 wakes; boot 3837fd09…, 218 905 wakes
digest_sha256=82335cea320b75b51e784dd63c552ec551994c399f5ecf8fc91b1f1038d2a56f
stream_sha256=8c4f675eb487d285952e6c6b0df91a85fa98edb1b071d72d961f433396cd3395
frames_to_desktop=1121
pops_per_frame=68251.5
frames_run=1400
```

The `boot` line is the Debug `--frames 1400` fold pair; the Release gate baseline on the same merge
(`scripts/validate.sh`, stamp `20261231T003424Z`) is **3 216 ok / 0 FAIL**, G8 **7.44 ms** a frame of
20.03 (budget 11.50, 6.63 on the desktop, n 1399), `stx: 84`, `pexec: 13`. On this host the git-ignored
corpus (`tests/680x0/mame`, `tests/680x0/full`) and `research/vendor/m68000` are absent — `validate.sh`
SKIPS the corpus row loudly, and no witness in this ticket reads them. `roms/` is tracked: never copy
over it.

## 3. what the tree hands you

All line references are on `8df58dde`.

**`src/TheST.Machine/Chips/TimersAndEvents.cs`** (1 392 lines) — Timer C (lines 1002–1023) is the
template; Timer D is four small members and one call away from being its twin:

| site | today |
|---|---|
| fields (lines 40–50) | `_dExpiry` = `long.MaxValue` with the comment "Timer D arms nothing while the USART is a stub (ADR 0013, #63)"; `_dCounter`, `_dLatch` exist; there is **no `_dRemainder`** (C/B/A have one) |
| `ResetRegisters()` (lines 137–166) | clears `_dExpiry`, `_dCounter`, `_dLatch`; would need `_dRemainder = 0` too |
| `Run()` (lines 197–238) | checks `_aExpiry`, `_bExpiry`, `_cExpiry` only; comments say "A, B and C … Timer D is arithmetic by ruling (ADR 0013 §4), so it is not here" |
| `NextDeadline()` (lines 283–285) | already includes `_dExpiry`; comment calls D "the absent D's" |
| `Register` `0x1D` TCDCR (lines 694–717) | compares `oldC/newC` (bits 6–4) and `oldD/newD` (bits 2–0) separately; calls `UpdateTimerD()` with no arguments |
| `Register` `0x1F…0x25` data writes (lines 720–740) | stores `_r[index] = data`; `LoadStoppedCounter` (lines 761–782) loads D when `TCDCR & 0x07 == 0` into `_dCounter`/`_dLatch`; while running it is already armed (reload reads `_r[0x25]` at expiry) |
| `CaptureCounters` (lines 795–803) | `_aLatch/_bLatch/_cLatch` from `LiveCounter`; `_dLatch = _dCounter;` — static, the ruled read |
| `ReadRegister` `0x25` (line 867) | returns `(byte)_dLatch` |
| `UpdateTimerD()` (lines 1025–1029) | `_dCounter = CountFromData(_r[0x25]); _dExpiry = long.MaxValue;` — no deadline, no divider |
| `ExpireTimerA/B/C` (lines 1042–1100) | C's shape: `TimerCExpiries++`, `Anchor(Channels.Slot(1, "timer C"), (ushort)_cCounter)`, `SetPending(5, Clock)`, reload `CountFromData(_r[0x23])`, `MfpClock.TicksFor(count * Divider(...), ref _cRemainder)`; there is no `ExpireTimerD` and no `TimerDExpiries` property (A/B/C each have one) |
| `SetPending` (lines 1126–1151) | gates on `_enabled` (IERB bit 4 = `0x10` for source 4), sets `_pending` bit 4 (IPRB), `UpdateIrq` asserts; nothing D-specific to add beyond calling `SetPending(4, Clock)` |
| `TimersAndEvents.Debug.cs` | `ITimersView.TimerD => _dCounter`, `DExpiry => _dExpiry` already exposed; `ChipTrace.FormatMfp` already prints `d=` and `dexp=`; `FormatMfpGrid` prints only `a/c/b` (if you add `d=` it re-blesses the scripted golden) |

**`Channels.TimerD`** (`Channels.cs:80`, id `0x4A`, "timer D") is registered by the coverage audit and
owes no anchor today (`Channels.cs:92`); `design/analysis-toolchain.md:301` says "no history
(arithmetic by ADR 0013 §4) — channel added". Use it for `ExpireTimerD`'s anchor (value
`(ushort)_dCounter`, matching C/B/A's expiry anchor shape) and update that row and the channel's
doc comment. Do not invent a slot; A/B/C keep their `Channels.Slot(1/2/3, …)` names.

**The checks today:**

- `check-timers-interrupts` — **59 ok, 3 `note`s** (the suite grew from 54; `design/timers-and-events.md`
  line 45 still says 54 — correct the count in the record). The three ruled rows and notes:
  - `TheLiveCounter` lines 240–250: `benchD` writes `TDDR=200`, `TCDCR=0x06` (D ÷100) and asserts
    `0xC8` (static); the note says both oracles compute ~100 (`$64`). Flip to the live expectation —
    the generic helper `CheckTimerLive("D", bench => bench.Write(1 * Step, Mfp.Tddr, 200),
    (bench, at) => bench.Read(at, Mfp.Tddr), bench => bench.Write(2 * Step, Mfp.Tcdcr, 0x06))`
    already fits D; its expected is `CeilCounts(period / 2, 100)` ≈ `$64 ±4`.
  - `TheTimerModes` lines 413–425: `benchD` enables `IERB=0x10`, `TDDR=4`, `TCDCR=0x01` (D ÷4, 16 MFP
    clocks = 209 ticks) and asserts IPRB 0 / pending bit 4 clear; flip to expiry + pending source 4 and
    drop the note. `CheckIntervalExpiry` has the right shape but its `uint ipr = name == "C" ? Mfp.Iprb
    : Mfp.Ipra;` (line 441) maps **D to IPRA wrongly** — include D in the `Iprb` branch, then call
    `CheckIntervalExpiry("D", Mfp.Ierb, 0x10, Mfp.Tddr, Mfp.Tcdcr, 0x01, 0x0010, 0x10)`.
  - `TheCpuPrograms` `(g)` lines 976–1000: the guest writes `TDDR=20`, `TCDCR=0x01`, `IPRB=FF`,
    `IERB=0x10`, `IMSB=0x10`, `VR=0x40` and asserts marker `0x00`; flip to marker `0xA1` (handler
    reached via vector `$44` = `(VR&$F0)+4`) and drop the note.
  Existing rows to extend, not replace: `TheTimerRestarts` `(d)` (lines 190–202) only asserts Timer C
  is untouched when `TCDCR 60→61`; add that Timer D now starts/arms its own deadline. `TheArmedDataWrite`
  (lines 331–389) has live armed-write rows for A/B and a stopped-load row for all four — add the
  live D armed-write row. `TheStopAndRestart` (lines 280–328) covers Timer C only — add the D twin
  (stop captures ~half the count, restart continues from it). `TheResetAndTheLevel` / reset rows: check
  `_dRemainder` clears and D's deadline drops with the other three.
- `check-mfp-corners` — **15 ok** (`CheckMfp.cs`): `ArmedWrite` and `TheLatch` are Timer C only
  (`RunCorners` lines 86–97). These are the check's two datasheet corners (#136) for a single timer;
  add the Timer D twins (D ÷4/÷100 armed write at roll-over; `TDDR` DS-latch read live, not the reload
  or the armed byte). That is where the armed-write and latch law is graded for all four timers.
- `check-mfp-trace` — **PASS**: scripted golden `tests/golden/mfp-scripted.trace.gz` sha
  `5356534367e91ead…`, 5 225 lines, **4 840 wakes**; boot golden `tests/golden/boot-mfp-wakes.txt`,
  **218 905 wakes** over 100 frames, sha `3837fd09f694caea…`, 12 900 grid samples, top rung
  `3837fd09…` (`rung 1 650f6e89…`). The scripted leg programs `TCDCR 0x70` (low field 0 = D stopped)
  then `TDDR 0x40` (stopped load), so **the scripted golden need not move** unless you add `d=` to the
  grid line; the **boot leg moves by construction**: EmuTOS programs `TCDCR 0x51` / `TDDR 2`, and the
  boot trace's last line today reads `d=2 … dexp=none`. Re-bless only with
  `check-mfp-trace --re-bless` (`--scripted-only` / `--boot-only` to split) and quote its summary
  (wakes before → after, top rung moved/agreed, ladder). Never hand-edit a golden.
- **Folds and G8** — live Timer D expiries append anchors on `timer D` and wake the chip, so the Debug
  boot fold pair (`82335cea…` / `8c4f675e…` above) moves by construction; the owner's re-bless is
  needed for the pair. Cost forecast from #63 (issue #63 and ADR 0013 §4): EmuTOS's `TCDCR 0x51`,
  `TDDR 2` = 8 MFP clocks = 104 ticks a deadline → **6 008.7 expiries a frame**, **4 353 103 anchors in
  724 frames**, **0.52 ms a frame** (the measured cost of the armed D before #63's cut; #63's total
  pair moved −1.27 ms). Measure the new mean with six alternating Release pairs around the gate's
  7.44 ms baseline; do not assume the 0.52 ms figure — it is a forecast.

**Design/doc statements that are stale or wrong (fix them in the record; do not inherit them):**

- `design/timers-and-events.md:143` says "TCDCR bits 0–2, Timer D's in the high half of `TCDCR`" —
  wrong: **C is bits 6–4, D is bits 2–0** (`TimersAndEvents.cs:694`; §4's source table has channel 4 =
  Timer D). Correct the sentence.
- `design/timers-and-events.md:45` says `check-timers-interrupts` **54** assertions, 3 Timer D notes;
  the tree reads **59** assertions, 3 notes. Correct it.
- The ruling statements to reverse: `design/timers-and-events.md` lines 36–38 (correction 2026-12-16),
  120–121 (deadline is min over A, B and C), 193 (Timer D is arithmetic), 239 (source 4 "arithmetic
  only"), 283–284/310 (TDDR read), 443–446 (USART note "same rule as Timer D"); ADR 0013 lines 34–37
  (owner correction), 113–142 (Timer D arithmetic, wake list three, §5 reversal), 177 (considered
  option "Timer D on the wake list"); `design/emulator-limitations.md:216` row M10 ("ours, ruled
  non-goal"); `design/analysis-toolchain.md:301`.

## 4. the ticket's asks, in order

1. **Timer D as a delay timer (arm → expire → reload).** Add `_dRemainder`; make `UpdateTimerD(long
   instant, int oldField, int newField)` mirror `UpdateTimerC` exactly: stop captures the live counter
   into `_dCounter` and drops `_dRemainder`; start from stopped continues from the preserved counter
   (`_dCounter == 0 ? 256 : _dCounter`); a field change while running restarts from
   `CountFromData(_r[0x25])` with `Divider(newField)`; `_dExpiry = ArmDelay(instant, _dCounter,
   Divider(newField), ref _dRemainder)`. Call it from `Register` `0x1D` with `instant` when
   `oldD != newD`. Add `if (Clock >= _dExpiry) ExpireTimerD();` in `Run()` (before `ApplyInputs`,
   beside C's check), and `ExpireTimerD()`: `TimerDExpiries++` (new reported counter, beside
   `TimerCExpiries`), `Anchor(Channels.TimerD, (ushort)_dCounter)`, `SetPending(4, Clock)`, reload
   `_dCounter = CountFromData(_r[0x25])`, re-arm with `MfpClock.TicksFor((long)_dCounter *
   Divider(_r[0x1D] & 0x07), ref _dRemainder)`; if the divider is 0 set `_dExpiry = long.MaxValue`
   (stop between arm and expiry). `ResetRegisters` clears `_dRemainder`; update the comments on
   `_dExpiry`, `Run()` and `NextDeadline()` to say four timers. **Witness:** `check-timers-interrupts`
   `TheTimerModes` D row + `CheckIntervalExpiry("D", …)`; `TheTimerRestarts` D start; the armed-write /
   stop-restart D twins; the `ExpireTimerD` anchor is visible in `check-mfp-trace`'s boot golden.
2. **The live `TDDR` read.** `CaptureCounters`: `_dLatch = LiveCounter(_dExpiry, instant, _dCounter,
   Divider(_r[0x1D] & 0x07), false, _r[0x25]);` (stopped D preserves `_dCounter`; a running data write
   is armed in `_r[0x25]` and only lands at roll-over, so `LiveCounter`'s reload fallback must read
   the register, as C's does). Update `TheLiveCounter` D row to the live `~$64 ±4` expectation and
   delete its `Note`; add the D corner twins (`check-mfp-corners` `ArmedWrite`/`TheLatch`).
   **Witness:** the flipped `TDDR read answers the live down-counter` row; Speedball 2's boot.
3. **Source 4 through the encoder and CPU.** `ExpireTimerD` calls `SetPending(4, Clock)` — the existing
   enable gate (IERB bit 4 `0x10`), `IPRB` bit 4, `IMRB` bit 4 `0x10`, `VR=$40` → vector `$44`, and
   the acknowledge/in-service path already work for any source. Flip the `(g)` CPU-interrupt row to
   `0xA1` and delete its `Note`. **Witness:** `Vector 0x44` handler entry in `check-timers-interrupts`;
   Spectrum 512's callback `$BF54` from `text+$5C5E` (M10's probe, #693) as the guest witness.
4. **Re-bless the witnesses and price the cost.** `check-mfp-trace --re-bless` on the boot leg (and
   scripted only if it moved); quote the summary in the record; the new fold pair (both shas, desktop
   frame, pops) and G8 mean with six alternating Release pairs; `scripts/validate.sh` PASS stamped on
   the merged tree (both configurations built first); update the design/ADR/limitations/
   analysis-toolchain statements named above and the `Channels.TimerD` comment. **Witness:** the
   gate stamp, the new pair, the `--re-bless` summary, the record's before/after table.
5. **End-to-end witnesses (not new gate rows).** Speedball 2 boots to the intro: copy
   `~/corpus-cache/blobs/c2ddc582ed2993177cede7de23e289603974e4907f16aef5a8557208300430cb` to
   `/opt/data/cache/scratch/738/sb2.stx` (no image bytes committed), then `boot --floppy … --frames
   5000 --keep-frames` under EmuTOS 1.4 UK and TOS 1.62 UK (`--tos /opt/data/home/roms/tos162uk.rom`);
   exit 2 is expected (the game replaces the desktop) — inspect the final frame (the scratch live-read
   build reached "ATTEMPTING TO REGAIN PUBLIC INTEREST. THE SPOR", `final.ppm` sha
   `bc00805f737ac989759f3265c7a1f32b537ff4301046a345fec43ea9d75a7006`); the probe's `pc=0108bc` is the
   prefetch adder four bytes ahead of the `$0108B6` loop. Spectrum 512 (M10's disk) reaches its Timer
   D handler/callback; record what the screen and `pc` say.

**Out of scope, declared:** the USART stays the stub (`UCR/SCR/RSR/TSR/UDR`, sources 9–12 never set);
the `TDO` pin output is still dropped (design §3: timer output pins reach nothing on this board) even
though the silicon study has `TDO` pin 16 wired back to `TC`/`RC` for the USART baud clock
(`research/standard-parts-implementation.md` §3.1) — a serial ticket consumes it; the timer output
square wave and pulse-width controls `0x09–0x0F` stay out (ruled in design §3/§10); no GPIP, Timer A/B
or Sound change.

## 5. the bar to reproduce

| witness | on `8df58dde` | after #738 |
|---|---|---|
| `check-timers-interrupts` | 59 ok / 3 notes | 59+ ok / **0 notes** (the 3 rows flipped, plus the added D rows) |
| `check-mfp-corners` | 15 ok | 15+ ok (D twins of `ArmedWrite`/`TheLatch`) |
| `check-mfp-trace` scripted | golden `5356534367e91ead…`, 4 840 wakes, 5 225 lines | unchanged (D stopped in the scripted leg) or re-blessed with its summary if the grid changed |
| `check-mfp-trace` boot | golden `3837fd09…`, 218 905 wakes, 100 frames | re-blessed; quote wakes/ladder; `dexp=` live in the trace |
| Debug `boot --frames 1400` | digest `82335cea…`, stream `8c4f675e…`, desktop 1121, pops 68 251.5 | moved by construction; new pair quoted; owner re-bless |
| G8 (Release 1400) | 7.44 ms mean (budget 11.50, 6.63 desktop, n 1399) | re-measured (forecast +~0.5 ms from #63's 0.52 ms/frame; six alternating pairs) |
| `scripts/validate.sh` | 3 216 ok / 0 FAIL (`20261231T003424Z`) | PASS with the new stamp; `stx: 84` and `pexec: 13` unchanged |
| Speedball 2 boot | 5 000 frames parks at `$0108B6`, blank frame `07ef2847…` | intro screen class (scratch live read: `bc00805f…`); TOS 1.62 the same |
| Spectrum 512 | handler `$B8D4` not reached; stops after clearing the screen | handler reached / callback `$BF54` runs (M10's probe) |

## 6. traps

1. **`TCDCR` fields are C = bits 6–4, D = bits 2–0.** The design's §3 line (143) says the opposite;
   the register case (`TimersAndEvents.cs:694-698`) and §4's source table (channel 4 = Timer D) are
   right. Valid mask is `0x77`; bits 7 and 3 read zero.
2. **`ExpireTimerD` must re-read `_r[0x25]` through `CountFromData` and carry `_dRemainder`.** A
   mid-period `TDDR` write is armed, not applied: the running expiry stands and the next period is
   the new data value (the existing `TheArmedDataWrite` law); `data 0` is 256. `Divider(0) = 0`; never
   arm a zero-divider deadline, and don't divide by zero when re-arming.
3. **Arming `_dExpiry` without a `Run()` expiry check is #63's bug in reverse.** `NextDeadline()`
   already includes `_dExpiry`, so a missing `ExpireTimerD` makes the chip wake at its own deadline
   and spin (`Engine` assertion: a queued Resume exists at or before the deadline). Add the check next
   to `_cExpiry`'s and test with `check-mfp-trace` before anything else.
4. **`SetPending` gates on the enable bit.** A disabled source 4 sets nothing (datasheet §4.3.1; both
   oracles) and an `IERB` write with bit 4 zero clears the pending bit — do not bypass this to "make
   the D row pass"; the `(g)` guest already writes `IERB=0x10` and `IMSB=0x10`.
5. **The `CheckIntervalExpiry` helper's IPR choice is wrong for D** (`name == "C" ? Iprb : Ipra`, line
   441). Add `D` to the `Iprb` branch before calling it, or the row will assert against IPRA and fail
   for the wrong reason. `CheckTimerLive`'s "three other timers" comment is likewise stale.
6. **The rule that moves everything: EmuTOS programmes Timer D at boot.** `TCDCR 0x51`, `TDDR 2` →
   6 008.7 expiries/frame, 4.35 M anchors in 724 frames, 0.52 ms/frame forecast (#63). Do not take D
   off the wake list while `IERB` bit 4 is clear — A/B/C arm regardless of enable and the live
   `TDDR` read needs a running counter. The cost is the reversal the owner asked for; re-bless the
   folds and quote G8's measured mean, not the forecast.
7. **Use `Channels.TimerD` (0x4A), not a new slot**, for the expiry anchor (value `(ushort)_dCounter`,
   C's shape); it is registered with no anchor today, and `design/analysis-toolchain.md:301` and its
   doc comment must move with it. The `--re-bless` writes `tests/golden/mfp-scripted.*` and
   `boot-mfp-wakes.txt`; never hand-edit them, and quote the printed summary (wakes before → after,
   rung).
8. **Resets:** `ResetRegisters()` clears `_dExpiry`, `_dCounter`, `_dLatch` — add `_dRemainder = 0`;
   `Reset()` is `ResetRegisters()` plus the pins; `check-reset`'s MFP row only pins the register file
   and pending/deadline clearing, so verify it green rather than assuming.
9. **Silicon/oracle facts to grade against (not the model's own calls):**
   `research/standard-parts-implementation.md` §3.1 (the 2.4576 MHz crystal is the timers' clock;
   `TDO` pin 16 → `TC`/`RC`, the USART baud clock; `TAO/TBO/TCO` open), §3.2 (the four corners:
   prescaler edge indeterminate, armed data write, DS latch, output toggles at twice the period),
   §3.3 (one expiry end to end: C ÷64 data 192, pending channel 5, encoder, IRQ, vector, IACK),
   §3.4/§8 (the old snapshot's rows; keep the historical study, don't rewrite it);
   `research/timers-interrupts-oracle-comparison.md` §7 (Hatari `MFP_InterruptHandler_TimerD`
   `mfp.c:1832–1850`, `MFP_ReadTimer_CD` `mfp.c:1596`, Steem `CalcTimerCounter` `mfp.cpp:364`,
   `mfp_timer_irq[3] = 4`). Both oracles run D live: source 4, live read, expiry; the datasheet is the
   same.
10. **Boot reproducer exits 2 by design.** `boot --floppy sb2.stx --frames 5000 --keep-frames` ends
    `never reached the desktop` because Speedball 2 replaces the desktop; read `final.ppm`, not the
    exit code. The blob has no `.stx` suffix in `~/corpus-cache/blobs/` — copy it under that suffix to
    scratch, and commit no image bytes.
11. **Counts in docs are stale:** `design/timers-and-events.md:45` says 54 assertions / 3 notes; the
    tree is 59 / 3. Re-take with `$H check-timers-interrupts | grep -c '   ok '` and the notes count;
    correct the sentence in the record rather than inheriting the 54.

## 7. reading list

- **#738** (this ticket), **#735** and `docs/handoffs/the-st-735-after-stx-track-image-size.md` §3 (the
  static read's boot reproducer and the `$0108B6` disassembly), **#693** and
  `design/emulator-limitations.md` M10 (Spectrum 512's Timer D callback), **#63** (the cut this ticket
  reverses, with its 6 008.7 expiries/frame and 0.52 ms measurements).
- `docs/adr/0013-the-mfp-is-one-encoder-on-one-line.md` §4 (the ruling being reversed), §5 (the stub and
  reversal sentence), §6/§8 (timers and deadlines), and lines 34–37 (the 2026-12-16 correction).
- `design/timers-and-events.md` §2 (deadline list), §3 (four counters, prescaler, modes), §4 (source
  table, source 4 = Timer D), §5 (USART stub), §6 (register table, DS capture), §7 (USART note, lines
  443–446), §8 (records/deadlines).
- `research/standard-parts-implementation.md` §3.1–§3.4, §8 row 7; `research/timers-interrupts-oracle-comparison.md`
  §7 (the oracles' Timer D lines; the historical 28-ok audit).
- `research/standard-parts-implementation.md` §3.2's four corners and §3.3's expiry walk; `design/chips-silicon.md:142`
  (`data 00 means 256`).
- Code: `src/TheST.Machine/Chips/TimersAndEvents.cs` (fields 40–62, `Run` 197–238, `NextDeadline`
  283–285, TCDCR 694–717, data writes 720–782, `CaptureCounters` 795–803, `LiveCounter` 811–827,
  `UpdateTimerC` 1002–1023, `UpdateTimerD` 1025–1029, expiries 1042–1100, `SetPending` 1126–1151,
  `ResetRegisters` 137–166), `TimersAndEvents.Debug.cs`, `src/TheST.Machine/Channels.cs:80`,
  `tests/golden/{mfp-scripted.txt,boot-mfp-wakes.txt}`.
- Harness: `tools/validation-harness/TimersInterruptsChecks.cs` (lines 208–275 live read, 405–432 modes,
  280–390 stop/armed, 976–1000 CPU D), `CheckMfp.cs` (`RunCorners`, `ArmedWrite`, `TheLatch`),
  `ChipTrace.cs` (522 TDDR write, 796–810 trace lines), `MfpBench.cs` (register addresses), `scripts/validate.sh:888`
  (`check-timers-interrupts`), `:837` (`check-mfp-trace`), `:857` (`check-mfp-corners`).
- `docs/handoffs/the-st-735-stx-track-image-size.md` §0 for the worktree/ROM conventions, and
  `docs/handoffs/the-st-mfp-cpu-fixes.md` for the timer-model traps of #362–#369.

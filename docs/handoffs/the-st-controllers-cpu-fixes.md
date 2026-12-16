# #378–#385 — the Controllers subsystem as the CPU sees it: ACIA pacing/frames, IKBD status family, guards, pause, clock, memory door, zero threshold

**`302d13d`** on branch **`controllers-cpu-suite`** (`test(controllers): CPU-visible conformance suite against Steem, Hatari and the 6301 ROM`), based on **`5e5f180`** (latest `origin/main` when the branch was rebased) and pushed as `origin/controllers-cpu-suite`. **No product code changed.** A clean `git cherry-pick 302d13d` onto `5e5f180` was verified in a throwaway worktree on 2026-12-16; if `main` moved, resolve only the `Program.cs` case/usage insertion and `ControllersCpuChecks.cs` is a new file.

What the suite commit carries:

- `tools/validation-harness/ControllersCpuChecks.cs` — Debug-only command **`check-controllers-cpu`** (`Program.cs` dispatch + usage line). 86 assertions in 15 sections: ACIA registers/lanes/timing, IKBD reset, command parser, guards, status family, absolute/pause, pointer/stick records, clock, memory commands, keyboard make/break, button-only records, port block.
- Baseline on `302d13d`: **`controllers-cpu FAIL — 29 difference(s) from the reference, 57 assertion(s) ok, 22 oracle divergence note(s)`**. The 29 DIFF rows are grouped below into 8 root causes (#378–#385); the 57 ok rows include deliberate documented simplifications and rows where ours matches the datasheet/ROM better than an oracle.
- Reference files: `design/input-path.md` §2, §3, §4, §5.2, §5.4, §6; `research/ikbd-implementation.md` §4–§9; `research/standard-parts-implementation.md` §5.2–§5.3; the 6301 ROM listing (`steemsse-V4.2.0_R10/steem/doc/SSE/Atari ST 6301 Rom disassemby commented.txt`, addresses quoted in the ticket bodies); Hatari `src/acia.c`/`src/ikbd.c`; Steem `acia.cpp`/`ikbd.cpp`.
- **The suite is not in `scripts/validate.sh` yet** (its job here is the witness, and it is red until the fixes land). Add the `check-controllers-cpu` block in the last slice once it is PASS — follow the Debug-only check shape used by `check-controllers` (`scripts/validate.sh:607–612`): count `   ok ` and `   note ` and fail on nonzero exit.

**No product fixes are in this branch.** Each fix session updates the suite's detail/note strings (they print on passing rows too) and the listed existing checks/design sentences in the same commit as the code. The suite must finish **PASS with 0 FAIL**; only the documented simplifications/oracle splits in "Do not change" may remain as `note`s — never delete a row to go green, never leave a detail string asserting the old bug.

## Ticket table

| # | Title | Suite rows | Root cause | Depends on |
|---|---|---|---|---|
| #378 | Keyboard ACIA TX pacing ignores the programmed divisor | 2 | `Controllers.Transmit`/`TransmitOne` use `Controllers.CharacterTicks` (40 960) instead of the ACIA's programmed `Keyboard.CharacterTicks` | — |
| #379 | ACIA frame and transmitter pipeline: TDRE after one bit, TDR overwrite, word-select length | 4 | `Acia6850.CharacterTicks`/`TransmitterEmpty`/`WriteTransmit` assume a fixed 10-bit byte with no pending TDR/TSR transfer | #378 for divisor pacing |
| #380 | IKBD status family replies return zeros and answer the seven undefined opcodes | 13 | `Execute` default arm answers `$F6 00…` for the whole `$87–$9A` range; `Total` accepts ROM-table gaps; no stored `$07/$09/$0A/$0C` parameters | — |
| #381 | IKBD `$16` answers after `$1A` and `$0D` answers outside absolute mode | 2 | `Execute` cases `0x16`/`0x0D` have no joystick-enabled / absolute-mode guards | #380 for the `$09` absolute-mode state/flag |
| #382 | IKBD `$13` PAUSE / `$11` RESUME are ignored | 1 | No pause flag; `Work`/`NextWake` keep transmitting | — |
| #383 | IKBD clock rolls day/month to 0, day limit off by one, tick phase ignores `$1B` | 5 | `Bump` wraps to 0 and compares decimal `< limit`; `DaysInMonth` decimal calendar; `_nextSecond` is launch-grid, not reset by `SetClock` | — |
| #384 | IKBD `$20` memory-load data phase fills the command buffer and desyncs the parser | 2 | `ReceiveByte`'s `_dataLeft` branch writes into `_buffer[_count++]` and leaves `_count` nonzero | — |
| #385 | `$0B` zero mouse threshold makes the record builder loop forever | 0 (note `I-THRESH0`; hangs harness) | `ThresholdReached()` true at zero delta when threshold 0; `SendMouseRecord` loops on `OneByte(0)=0` | — |

All eight are labeled `bug`; each issue body carries the source/oracle citations, exact expected bytes/timings, fix sketch and witness rows.
**Fix order in one session:** **#378 → #379 → #380 → #381 → #382 → #383 → #384 → #385**; build and run `check-controllers-cpu` + the existing checks after each slice. (#385 is a small independent guard and can be taken first if you want the hang gone immediately; the other dependencies are #378→#379's `CharacterTicks` and #380→#381's `$09` state.)

## Do not change — documented simplifications and sustained divergences in the suite

These rows are **not tickets**. They stay in `ControllersCpuChecks.cs` as `ok` rows (ours matches its documented law / the primary source) plus `note`s; do not bend them to an oracle:

- **`$09/$0C–$0E` keep no absolute position; `$0D` in absolute mode answers `$F7 00 00 00 00 00`** (design/input-path.md §5.2/§3; suite note `I-ABSPOS`). ROM `$FB5F`, Hatari and Steem keep X/Y. #380 adds the `$09` max-limits storage for status `$88` and the absolute-mode flag for #381's guard, **not** a stored position or a different `$0D` payload.
- **`$21`/`$22` are silent stubs** (design §3: no 6301 core/RAM; suite note `I-MEMORY`): ROM `$FC16` answers `$F6 $20` + 6 RAM bytes, Hatari zeros, Steem its RAM. #384 fixes only the `$20` data-phase parser bug; do not implement RAM read or code execution (#143's door).
- **The matrix scan** (15 columns × 1 408 ticks, make/break from closed cells, quadrature Gray walk, port block) — owner's instruction; Hatari/Steem deliver host events without the matrix scan. Suite `K-SCAN` note and timing rows stay as they are.
- **ACIA master reset unprograms the divider** until reprogrammed (`A-RESETDIV`): datasheet reset state; Hatari retains old `Clock_Divider`, Steem invents ÷64/÷16 defaults. Ours is right; do not copy the oracles.
- **Power-on status `$02`** (`TDRE` set): ours/Steem; Hatari's `memset` SR=0 is its bug.
- **OVRN visible at loss instant and cleared on the data read** (`A-OVRN`): ours matches the datasheet sentence; Hatari/Steem delay the status bit until RDR is read.
- **Reset window 502 000 CPU clocks** (`I-RESETLEN`): ours/Hatari; Steem's 50 ms is its approximation.
- **Stuck-key breaks precede `$F1`** (`I-BREAKORDER`): ours/ROM `$F0C5–$F0DC`; Steem sends `$F1` first, Hatari omits breaks.
- **Replies produced inside the reset window are dropped** (`I-WINDOWOUT`): ours/Hatari/ROM boot; Steem queues them.
- **`$1B` validation is nibble-BCD only** (`I-CLOCKVAL`): ours/Hatari/ROM; Steem repairs/clamps ranges.
- **`$18` fire monitoring is 8 samples a byte** (`I-18`): ours follows the guide/ROM sampling; Hatari is a stub, Steem writes six bytes per VBL.
- **`$17` rate is exactly 10 ms (`320 000` ticks) for rate `$01`**: ours; Hatari 320 850 ticks, Steem's VBL/ms model.
- **`$94` after `$1A` returns `$15`**: ROM `FCAE` and Hatari; Steem reports `$14` — keep the oracle-split note.
- **Port block `$FF9200/$02` word-only, `$FF9211/13/15/17` neutral `$24`, gaps `$FF`, pen `$0000`** (`P-*` notes): ours follows Hatari/board; Steem maps paddles at even addresses with random idle values and returns `$FBFE` for the pen.
- **Odd ACIA aliases mirror the even registers** (D6 in `io-widths-divergences.tsv`): oracle void; do not remove.
- **Open oracle splits to leave documented, never invent a value to erase:**
  - **TDRE/word-select vs Steem**: after #379 ours matches datasheet/Hatari (TDRE one bit, TDR overwrite, 7E2=11 bits); Steem keeps one-character TDRE and 9-bit frames. Rewrite suite notes `A-TDRE`/`A-WORDSEL` as splits vs Steem, not ours failures.
  - **Clock phase vs Hatari**: after #383 ours matches ROM/Steem (`$1B` resets the next-second phase); Hatari's `Clock_micro` stays free-running. Rewrite `I-CLOCKPHASE` as a split vs Hatari.
  - **Hatari's own bugs not to copy:** missing `$16`/`$0D` guards, MIDI ACIA timers uninitialised, `$18` unimplemented, reset retaining divider, power-on SR `$00`, delayed OVRN, `$94` default responses for modes it lacks.
  - **Steem's own differences not to copy:** 50 ms reset window, default dividers after reset, BCD clamp/repair, `$94` OFF=`$14`, paddle/pen layout, 9-bit byte timing.

## §0 — the block to run first

```bash
git fetch -q origin main
git worktree add -b controllers-cpu-fixes /opt/data/the-st-wt/controllers-cpu-fixes origin/main
cd /opt/data/the-st-wt/controllers-cpu-fixes
git cherry-pick 302d13d          # suite files only; clean on 5e5f180 (if main moved, resolve only Program.cs/usage)

# the fresh-worktree setup (same as every worktree)
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet
export PATH=/opt/data/.dotnet:$PATH
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-controllers-cpu-fixes
mkdir -p "$TMPDIR"

dotnet build TheST.sln -c Debug
dotnet build TheST.sln -c Release

# baseline on the suite commit (expected trailing comments)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-controllers-cpu | tail -1
# controllers-cpu FAIL — 29 difference(s) from the reference, 57 assertion(s) ok, 22 oracle divergence note(s)
tools/validation-harness/bin/Debug/net11.0/validation-harness check-controllers | tail -1   # controllers PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-acia       | tail -1   # acia PASS
tools/validation-harness/bin/Debug/net11.0/validation-harness check-io-widths  | tail -1   # io-widths PASS — 4 named divergence(s), the table and the bus rows agree with the oracles
tools/validation-harness/bin/Debug/net11.0/validation-harness check-io-polls   | tail -1   # io-polls PASS — 15 table rows, 8 devices, 67 assertions: every §4 polled status bit graded through the bus
tools/validation-harness/bin/Debug/net11.0/validation-harness check-input-view | tail -1   # input-view PASS

TMPDIR="$TMPDIR" bash scripts/validate.sh
```

`controllers-cpu-suite` is already pushed; `origin/main` at `5e5f180` may move while you work — keep this branch on its own worktree, re-fetch before landing, and re-take the checks on the merged tip. The shared `/opt/data/the-st` clone is other sessions' territory. `check-controllers-cpu` is Debug-only (the Release binary prints a refusal sentence by design, like the other engine-driven checks).

## §1 — slices, exact asks and traps

### #378 — Keyboard ACIA TX pacing ignores the programmed divisor (2 rows)

Source: `src/TheST.Machine/Chips/Controllers.cs` `Transmit` (`:682`), `TransmitOne` (`:1815–1822`), constant `CharacterTicks` (`:73`), `Acia6850.CharacterTicks` (`Acia6850.cs:164`).

- `Controllers.Transmit`: use the keyboard ACIA's programmed character time (`Keyboard.CharacterTicks`) instead of the fixed `Controllers.CharacterTicks` for the command-log record delay (or pass the character time through `IAciaSignals.Transmit`). Keep the unprogrammed gate in `Acia6850.WriteTransmit` (`!_programmed` drops before signalling) so 0 never enters.
- `Controllers.TransmitOne`: `_transmitAt = Clock + Keyboard.CharacterTicks` so IKBD reply bytes are spaced at the same programmed character (§2 "in both directions").
- Update comments/docs that say "40 960 each way": `Controllers.cs` header/`Transmit` comments, `design/input-path.md` §2/§3 line 199, `tools/validation-harness/CheckControllers.cs:3–12` header; phrase as "programmed divisor: 40 960 at ÷64, 10 240 at ÷16, 640 at ÷1".
- Witness rows: §1 `a word write at $FFFC00 programs the ACIA from its high byte — $15 is ÷16 and the first reply loads at +2×10 240` and §3 `the programmed divisor paces both directions: $F1 loads at charge+window+character…`. Both turn `ok`; rewrite the `A-DIVISOR-TX` note as agreement with Hatari/Steem.
- Trap: the ÷16 reset greeting uses `Controllers.Transmit` for `$01` delivery and the ACIA's receive `CharacterTicks` for the reply; both are ÷16 after this fix. Keep `Acia6850` unprogrammed-drop behavior unchanged — `A-RESETDIV` is ours-right.

### #379 — ACIA frame and transmitter pipeline: TDRE one bit, TDR overwrite, word-select (4 rows)

Source: `src/TheST.Machine/Chips/Acia6850.cs` `CharacterTicks` (`:164`), `Status`/`TransmitterEmpty` (`:251–280`), `WriteTransmit` (`:314–326`), `Run`/`StartCharacter`/`CompleteCharacter` (`:357–445`); design `design/input-path.md` §2 line 97.

- **Frame length**: replace fixed `BitsPerCharacter=10` in `CharacterTicks` with the word-select frame from CR bits 4–2 (`_control`), same table as Hatari `ACIA_Serial_Params` `acia.c:198–207`: WS 0/1/2/3 = 7 data + parity, stop 2/2/1/1; WS 4/5 = 8 data, no parity, stop 2/1; WS 6/7 = 8 data + parity, stop 1. Total bits = 1 start + data + (parity?1:0) + stop; `CharacterTicks = divisor × totalBits × 64`; add `BitTicks = divisor × 64` (one bit). The suite's 7E2 greeting row expects 11 bits (`2 145 168` vs ours `2 136 976`); other tests use 8N1 (unchanged 40 960/10 240/640).
- **TDRE + TDR overwrite**: add a pending-TDR slot instead of firing `_signals.Transmit` on every write. Details in ticket #379: fields `_pending`, `_pendingByte`, `_pendingOrigin`, `_pendingAt = instant + BitTicks`; a write while `_pending` replaces `_pendingByte` in place (do not move the deadline/origin — Hatari's bit timer is free-running); when the Acia coroutine reaches `_pendingAt`, commit the byte with `_signals.Transmit(_pendingByte, _pendingOrigin)` (passing the **original write instant** preserves `CheckAcia`'s peer `Transmits[].Instant == write` contract and all suite arrivals at `write + CharacterTicks`), clear `_pending`, set `UpdateIrq`. `TransmitterEmpty(instant)` is true when never written since master reset, or no pending, or `instant >= _pendingAt`. Master reset clears `_pending`. A write after TDRE returns starts the next character.
- **Docs/checks**: update `design/input-path.md` §2 line 97 (remove "TDRE comes back one character after... shift register not modelled"; state TDRE returns within one bit time at the bit clock, a TDRE-clear write overwrites TDR, and word-select sets 7/8 data/parity/stop frame lengths). Update `CheckAcia.cs`:
  - `TheTransmitter` (`:115–170`): `justBefore`/`exactly` rows now expect clear one tick before `BitTicks` and set at `write + BitTicks` (4 096 at ÷64), not 40 960; add TDR-overwrite and word-select rows; keep peer transmit instant rows;
  - `TheDivisorArithmetic` (`:328–350`): MIDI TDRE now sets at `write + 1 024` (bit) not `10 240`;
  - update header comments (`CheckAcia.cs:16–23`, `:115–120`).
  Update `IoPollChecks.cs` `TheAciaPoll` (`:561–606`): keyboard `tdxEarly` at `tx+40 000` and MIDI `mTxEarly` at `+10 100` were written for one-character TDRE — after the fix they are set; rewrite those rows/timings to sample one-tick-before and just-after the bit clock (keep the RX load rows at 40 960/10 240 unchanged). Update `CheckControllers.cs` `ThePartIsTheMachines` (`:496–528`) description/comments ("one character" → "one bit time") and add the one-bit pin if useful.
- Suite rows: §3 `TDRE returns after one bit time…`, `the MIDI ACIA at ÷16 is expected to return TDRE after one bit too…`, `with 7E2 programmed a character is 11 bits…`, `a data write while TDRE is clear overwrites TDR…` become `ok`. Rewrite `A-TDRE`/`A-WORDSEL` notes: ours now matches datasheet/Hatari; Steem's one-character TDRE and 9-bit frames remain the oracle split.
- Traps: do not split the character wire arrival from `write + CharacterTicks` for 8N1 (the origin convention does this without shifting timings); `State`/status for `TDRE` must stay computed, not latched (existing rule in `Acia6850.Status` comment); word-select also affects RX load because `CharacterTicks` is shared.

### #380 — IKBD status family: payloads and the seven undefined opcodes (13 rows)

Source: `Controllers.cs` `Total` (`:956–1003`), `Execute` status default (`:1111–1114`), `_buffer` setters; ROM `$FC59–$FCD5` padding loop, Hatari `ikbd.c:2548–2785`, Steem status handlers; design §4 table.

- Add stored state for the setters: `_mouseAction` (default 0), `_maxX/_maxY` (default 0), `_keyDeltaX/_keyDeltaY` (default 1,1), `_scaleX/_scaleY` (default 0,0) — defaults from Hatari `IKBD_Boot_ROM` `ikbd.c:557–571`. Handle `Execute` cases `0x07`, `0x09`, `0x0A`, `0x0C` to store them (`0x09` also sets `_absoluteMode` for #381; do not add `$0E` position or change `$0D` payload — documented simplification).
- Restrict `Total` and the status default to the **13 defined** opcodes `{87,88,89,8A,8B,8C,8F,90,92,94,95,99,9A}`; the 7 gaps `{8D,8E,91,93,96,97,98}` have no ROM routine and must `Abandon()` silently (do not leave `Total` matching the whole range).
- Implement replies exactly as in ticket #380 table (all 8 bytes, `F6` header + code + params + zero padding):
  - `$87`: `F6 07 action 00 00 00 00 00`
  - `$88/$89/$8A`: relative `F6 08 0…`; absolute `F6 09 maxXhi maxXlo maxYhi maxYlo 0 0`; keycode `F6 0A keyDX keyDY 0…`
  - `$8B`: `F6 0B thrX thrY 0…`; `$8C`: `F6 0C scaleX scaleY 0…`
  - `$8F/$90`: `F6` + (`_yOrigin < 0 ? 0F : 10`) + zeros
  - `$92`: `F6` + (`_mouseOn ? 00 : 12`) + zeros
  - `$94/$95/$99`: Events→`14`, Interrogation→`15`, Off→`15` (ROM `FCAE`/Hatari; Steem Off=`14` split), other model modes follow ROM encodings
  - `$9A`: `F6` + (`_stickMode == Off ? 1A : 00`) + zeros
- Witness rows: all 13 DIFF rows in §8 become `ok` (the `$88 default`, `$92 default`, `$9A default` rows that passed on zero==zero now genuinely assert `08`/`00`/`00`). The gaps row expects 7/7 silent. Rewrite the `Query` detail strings that print "ours answers all zeros after `$F6`" on passing rows.
- Update `Controllers.cs` `Execute` comment and design §4 status row/§3 table notes (already promises re-sendable state and padded 8 bytes; make gaps-silent explicit).
- Existing checks: none asserts `$F6 00…`; `CheckControllers` has no `$87–$9A` query rows. Watch `CheckInputView` compile only (no API break expected).
- Trap: `$09` now stores limits and sets mode; `$0E` stays consumed-and-dropped (no position); `$0D` payload stays `F7 00 00 00 00 00` (suite `I-ABSPOS`).

### #381 — IKBD `$16` after `$1A`, `$0D` outside absolute mode (2 rows)

Source: `Controllers.cs` `Execute` cases `0x16` (`:1062–1068`), `0x0D` (`:1093–1097`); ROM `$F9CC` (CA bit 5) and `$FB39` (C9 bit 7/bit 5); Steem checks `joy_mode != OFF` / absolute mode; Hatari lacks both guards.

- `$16`: answer only when `_stickMode != StickMode.Off` (`$1A` sets Off; `$15` interrogation stays valid — existing `CheckControllers` `$16` tests rely on `$15` then `$16`); when disabled, silent (no QueueReport). Update the comment "valid in either joystick mode".
- `$0D`: answer only when `_mouseOn && _absoluteMode`; add `_absoluteMode` (set by `$09` from #380; if landing order changes, add field/set here), clear it on relative/off/cursor modes (`$08`, `$0A`, `$12`, `$14` where port 0 becomes a stick / outside the reset window). Keep the `F7 + zeros` payload when allowed; raw `Execute` when guard fails does nothing.
- Witness: §7 rows `$16 after $1A (joysticks disabled) is ignored` and `$0D outside absolute mode is ignored` become `ok`; rewrite their detail tails ("— ours answers `$FD`; Hatari also answers" etc) to the Hatari oracle split.
- Existing checks: `CheckControllers.TheInterrogation`/`TheSecondPort` send `$16` after `$15` (still enabled) — stay green.
- Trap: do not guard `$15` itself or change silence of `$0D` in relative mode from no-bytes to parser consumption (both already consume 1 byte; only the reply is gated).

### #382 — IKBD `$13` PAUSE / `$11` RESUME (1 row)

Source: `Controllers.cs` `Work` transmit block (`:846–850`), `NextWake` transmit date (`:755–760`), `TransmitOne` (`:1815`), `Execute`/`Total`; research `ikbd-implementation.md` §4 lines 117/162/164; ROM `$F9AF`/`$F91B` (CB bit 3), Hatari `PauseOutput`, Steem `send_nothing`.

- Add `_paused`; `Execute case 0x13: _paused = true; case 0x11: _paused = false;` (both counts 1 already). Gate `Work` transmit on `!_paused`; in `NextWake` do not include `_transmitAt` while paused (otherwise the chip wakes on a dead deadline and spins); scanner/PortPass/monitor/fire/clock continue; `QueueReport` still queues with the existing ring-full whole-record drop; `_decoded`/`_pending` accumulate as research §12 says.
- On `$11`, `DrainCommands` runs before the transmit block in `Work`; with `_paused=false` and a queued ring it transmits at that pass (if `Clock >= _transmitAt`) or next deadline; queued records/events drain in order.
- Witness: §9 `$13 pauses output: a stick change during the pause never reaches the ACIA` becomes `ok` (status `$02` at both samples). Add to that board/row a resume step: after the pause window write `$11` and assert the held `$FF $02` bytes arrive (with margins ≥500 ticks); remove the `I-PAUSE` note or rewrite it to "agrees with both oracles".
- Update `design/input-path.md` §4 (`$13`/`$11` NOP table row or command table) to document pause output; no existing harness check drives `$13`/`$11`.
- Trap: pause stops the transmitter, not the receive/command path (`$11` is parsed while paused) and not the scanner; do not change ring drop semantics.

### #383 — IKBD clock rollover and `$1B` tick phase (5 rows)

Source: `Controllers.cs` `TickSecond`/`Increment` (`:1832–1858`), `Bump` (`:1874–1885`), `DaysInMonth` (`:1887–1901`), `SetClock` (`:1904–1911`), `Work` tick (`:800–805`); ROM `$FA5B–$FA94` (`$1B` `$FA88` writes `$03E8` to `$80`), `$FD9D–$FE29` and table `$FED0`; Hatari `ikbd.c:1108–1195`/`:2400–2437`; Steem resets VBL count on `$1B`.

- **Rollover**: replace decimal `Bump`/`DaysInMonth` with the ROM/Hatari BCD algorithm:
  - `val_max = {0xFF, 0x13, 0x00, 0x24, 0x60, 0x60}` for year/month/hour/min/sec; year 99→00 naturally; compare the DAA-incremented BCD byte to the raw limit (the "invalid BCD" limits `0x32`, `0x29`, etc. are intentional wrap markers);
  - day limit from `day_max[18] = {0x32,0x29,0x32,0x31,0x32,0x31,0x32,0x32,0x31,0,0,0,0,0,0,0x32,0x31,0x32}` indexed by raw BCD month−1 (clamp month > `0x12` to 31 days like Hatari); February leap rule from ROM: `if ((year & 0x10) != 0) year += 0x0A; if ((year & 0x03) == 0) max = 0x30`;
  - if incremented value != limit store it and stop; on equality store `1` for month/day, `0` for hour/min/sec, then carry into the next cell; year wraps BCD.
  - Witnesses: the four rollover rows become `ok` with expected `00-01-01`, `99-01-31`, `24-02-29`, `23-03-01`.
- **Tick phase**: change `SetClock(instant)` and set `_nextSecond = instant + SecondTicks` (the command instant; next tick one full second after `$1B` lands). `DrainCommands` runs before the tick check in `Work`; make sure the old deadline behind Clock does not fire in the same pass (set the future deadline before the `if (Clock >= _nextSecond)` block, as DrainCommands already precedes it). The phase row (`set 31 000 000`, query `32 100 000` reads `00`) becomes `ok`; rewrite `I-CLOCKPHASE` as an oracle split vs Hatari's free-running `Clock_micro` (ours now matches ROM/Steem).
- **Docs**: update `design/input-path.md` §5.4 (rollover = ROM/Hatari BCD limit table; day/month wrap to 1; `$1B` anchors the one-second phase; remove "one tick a second off the machine's own clock" global-phase claim) and `design/emulator-limitations.md` clock row (~`:384`, same claim). Update `CheckControllers.TheClock` (`tools/validation-harness/CheckControllers.cs:408–458`): `SendCommand(bench, settle, [0x1B,...])` spaces its 7 bytes one character apart; the old `wake = settle + Second` expectation assumed global grid. Move the run/expectation to the last `$1B` parameter arrival + `Second` + margin (keep the month-0 freeze check unchanged). Recompute the number from a run, don't guess.
- Trap: keep BCD validation nibble-only (`I-CLOCKVAL` ours/Hatari/ROM) and month-0 no-tick (`$FDB6`); do not reorder cells (YY MM DD hh mm ss at `$82–$87`).

### #384 — IKBD `$20` data phase corrupts parser (2 rows)

Source: `Controllers.cs` `Execute case 0x20` (`:1099–1103`), `ReceiveByte` data branch (`:887–902`), `Abandon` (`:1124–1132`); design §3/§4.4; ROM `$FC23`/`$FC0E` stores into RAM.

- In `ReceiveByte` when `_dataLeft > 0`: decrement `_dataLeft` and return **without** touching `_buffer/_count/_inputFull/_drainLeft`; the bytes are consumed and dropped (no core/RAM, #143 stub). `Execute`'s tail already zeroes `_count/_missing`; ensure data bytes leave them zero. `_buffer[3] & 0x7F` count parsing stays.
- Update the Execute comment ("bytes are consumed and dropped" is true; "the buffer still fills" was the bug) and `design/input-path.md` §4.4/§3 `$20` stub wording (data phase swallowed without touching command buffer; parser aligned).
- Witness: both §12 `$20` rows (`2-byte load`, `16-byte load` then `$1C` answers `$FC`) become `ok`; rewrite their detail text that says "ours stores the first 7 bytes in the 7-byte command buffer and desynchronises". `CheckControllers.TheCoreDoorIsSilent` (`:466–487`, count 0) stays green; optionally add a count-2 data phase row to that check using the suite as witness.
- Trap: do not implement `$21`/`$22`; keep their silence (`I-MEMORY`).

### #385 — `$0B` zero threshold infinite loop (0 suite rows, note `I-THRESH0`)

Source: `Controllers.cs` `SetThreshold` (`:1151–1157`), `ThresholdReached` (`:1420–1421`), `SendMouseRecord` (`:1431–1452`), `PortPass` (`:1316–1329`); Hatari `IKBD_SendRelMousePacket` `ikbd.c:1384–1403` requires nonzero delta.

- `ThresholdReached()` must require nonzero motion: `(_decoded[0] != 0 && Math.Abs(_decoded[0]) >= _threshold[0]) || (_decoded[1] != 0 && Math.Abs(_decoded[1]) >= _threshold[1])`.
- `SendMouseRecord()` loop must stop when no progress: `if (!buttonChange && (dx == 0 && dy == 0 || !ThresholdReached())) return;`, and return if a queued record had zero dx/dy and no button change (or structure loop with a progress guard). A threshold-0 + nonzero move still reports; a zero delta never queues a zero-motion packet; button-only press/release still emits exactly one `$FA 00 00` / `$F8 00 00` (suite §14).
- After the fix, add a regression row in `ControllersCpuChecks.cs`: `$0B 00 01`, `Move(1,0)` → one `$F8 01 00` and machine time advances; `$0B 00 00` + no motion → no bytes. **Do not add it before the fix — it hangs the baseline.** Remove/rewrite `I-THRESH0` note.
- Update `design/input-path.md` §5.2 threshold sentence (threshold 0 = any nonzero motion; zero delta never builds a record); existing threshold checks use 127/5 and stay green.

## §2 — final bar and close-out

- `check-controllers-cpu` prints **`controllers-cpu PASS — …`** with **0 FAIL**; all 29 DIFF rows are `ok`; only documented `note`s remain; the suite's detail strings no longer narrate the old bugs; `I-THRESH0` row/note handled per #385; quote the final summary and note count in the close comments.
- Existing checks after their row updates: `check-controllers` PASS, `check-acia` PASS, `check-io-widths` PASS, `check-io-polls` PASS, `check-input-view` PASS; Debug **and** Release builds 0 warnings/0 errors.
- Add the `check-controllers-cpu` block to `scripts/validate.sh` in the last slice once green (follow the `check-controllers` block shape around `:607–612`; count `   ok ` and `   note `, fail on nonzero). Then `TMPDIR=/opt/data/cache/scratch-controllers-cpu-fixes bash scripts/validate.sh` PASS on the clean tree.
- **Boot/fold watch:** #379 (TDRE/TDR timing), #382 (pause gating) and #383 (clock tick phase) touch the ACIA/IKBD path TOS polls during boot. If the boot pair (`run.digest`/`run.stream`, `_frclock`) or the SCU/MFP trace chains move, run both boots (branch and parent on the same host) and ask the owner for the bless; never self-edit `EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_MONO_*` or trace goldens. Run `scripts/cpu-shape-check.sh origin/main` on a quiet tree if the machine path moves.
- Commit per ticket or coherent pair (ACIA #378/#379; status/guards #380/#381; pause #382; clock #383; memory #384; threshold #385) on one worktree, with the suite TSV-equivalent detail updates and the design/limitations sentences in the same commits. Every commit must leave `check-controllers-cpu` PASS with zero FAIL. Do not mix the other CPU-visible batches (#362–#369 MFP, #370–#377 sound) into this branch; note their status only if a merge touches shared docs/Program.cs.

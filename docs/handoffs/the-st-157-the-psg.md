> **EXECUTED — #157 is CLOSED**
>
> Landed on `157-psg` by `0aff216` (the part, `check-sound`, its registration in `Program.cs` and
> `scripts/validate.sh`) and `c81fefd` (the System Control Unit's boot chain re-blessed); the design's
> dated note, the two limitations rows and this stamp follow. **`Sound` is the YM2149** — sixteen
> registers at `$FF8800`/`$FF8802` with the select held, the three tone counters, the noise register,
> the envelope's four shape bits, the `R14`/`R15` latches and a declared reset — `Chips/Stubs.cs` is
> gone (the machine has no stub left), and `check-sound` holds **39 assertions**, every one the
> datasheet's arithmetic recomputed in the harness. Six deliberate defects were run against it and each
> turned a row red.
>
> Gate: the first run (`runs/20261203T232133Z`, on the pre-rebase tree) read **12.51 ms of the 11.00
> budget**; the owner's rule then went to **12 ms** in `ef795c4` (*"raise G8 to 12 ms for now"*), which
> landed after that stamp, and the re-run on the pushed tip (`runs/20261203T234130Z`) reads **every row
> green except G8 — 12.33 ms of 12.00** (`n 936`, 39 077.2 pops a frame, 2.49 a bus cycle), on a host
> whose own baseline is above the budget tonight. Seven interleaved Release pairs, the load sampled
> beside each: at 800 frames parent `eddd82e` 12.10 / 11.70 / 11.36 / 12.64 / 12.00 ms against this tree
> 12.09 / 11.29 / 11.17 / 12.30 / 11.84; at 1 400 frames (the gate's own shape) parent 12.43 / 13.46
> against 12.28 / 13.31 — **the child is never the slower of a pair**, so the red row is the host, and
> three 800-frame runs on the quiet host read 11.73 / 11.86 / 11.71 (green). A peer's code then landed
> (`8e81c8d`, #152's input views, after that run); the pair re-measured on the merged tip is byte
> identical — `78e5823b…` / `040b1316…`, every count unchanged — which is why the run above still
> describes the tip.
>
> **The boot pair moved, and the owner blessed it the same evening** (*"bless the folds"*,
> 2026-12-03): `9b86fff` carries the pair in `scripts/cpu-shape-check.sh`. This tree `78e5823b…` /
> `040b1316…`, parent `eddd82e` `6aa71a0e…` / `d3e853f3…`, **every count identical** (instructions
> 6 203 510, bus cycles 14 730 748, pops 39 077.2 a frame, desktop 787): EmuTOS's port-A shadow reads
> `$FF8800` back and the answer changed from the stub's select byte (`$0E`) to the register's content
> (`$87`) — one record's payload, not the guest's path.
> The witness moved with it inside the instrument's own authority: wakes 4 035 452 → 4 035 452, the
> ladder first moved at frame 25, the same frame as the boot's own first differing record.
>
> **A fact the build corrected in the design**: a read at `$FF8800` answers the selected register
> (EmuTOS's `Giaccess` and its port-A shadow read the control address back, `bios/sound.c:101-106`,
> `bios/floppy.c:1411-1412`); the model first answered the released bus and the boot's trace said no.
>
> Record: the closure comment on #157. Successors: **#158** (the requester) and **#159** (the
> Microwire/LMC) in parallel, then **#160** (the block) — `docs/handoffs/the-st-158-159-the-sound-frontier.md`.


**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at writing
**2026-12-03**, `origin/main` = **`f8b36eb`** (the sound design #26, the LMC study #155, the build map
#156, and this handoff's own `IOA6` and LFSR corrections).
**Ticket handed over**: **#157** — *"Sound: the PSG — the register file, the counters, the ports and
the readback"*, `wayfinder:task`, on map **#156**, 0 blockers. It is the first stage of the sound
build; **#158** (requester) and **#159** (Microwire/LMC) are the other frontier tickets and can run in
parallel — do not take their code into this one.
**Session type**: a build (autonomous), one sitting.

## 0. Paste-ready kickoff prompt

```
Work the-st's sound build, stage 1: the PSG, ticket
https://github.com/laurentprudhon/the-st/issues/157 ("Sound: the PSG — the register file, the
counters, the ports and the readback"), on map #156.

cd /opt/data/the-st && export GH_TOKEN=$(git remote get-url origin | sed -n 's#.*x-access-token:\([^@]*\)@.*#\1#p')
gh issue edit 157 --add-assignee @me
git worktree add /opt/data/the-st-wt/157-psg -b 157-psg origin/main
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1

Read first: design/sound-path.md §3 (the PSG), §6 (the run grain and the logs), §7 (the registers) and
§8 (the gate); research/standard-parts-implementation.md §6 (the PSG study — §6.1 the clock and pins,
§6.2 the formulas and bus, §6.3 the numbers, §6.4 the model table); src/TheST.Machine/Chips/Stubs.cs's
`Sound` class and src/TheST.Machine/Chips/Disk.cs's `_psg.PortA` reads; this handoff's §3 (facts) and
§4 (stale premises).

Skills: the-st-virtual-chips (the engine seams; a bus write cannot wake a chip that awaits a date),
the-st-68000-core (the worktree, one commit per green gate, the pair's discipline) and
the-st-perf-measurement (G8, if the run grain moves).

Deliverable: `Sound` is the YM2149 — the 16-byte register file at `$FF8800`/`$FF8802`, the three tone
counters, the noise LFSR, the envelope, the ports R14/R15 (with R7's directions) and the reset — with a
new `check-sound` command whose rows are the datasheet's arithmetic, green in Debug and Release, and
`scripts/validate.sh` PASS. No requester, no Microwire/LMC, no block (those are #158/#159/#160). Record:
the check's lines from runs/<stamp>/ on #157; the pair's ask if the boot moves, with both shas and the
counts; close #157; one line on #156; stamp this handoff.
```

## 1. State of the work — what is finished and must not be rewritten

- **The design is settled** (#26, closed): `design/sound-path.md` is the shape; **ADR 0018** is the
  block decision; `research/lmc1992-implementation.md` (#155, closed) is the LMC study. Do not
  re-derive the block, the FIFO, the run grain or the LMC tables in this session.
- **The build map is #156**, with #157 (PSG), #158 (requester), #159 (Microwire/LMC), #160 (block;
  needs #157–#159) and #161 (wiring + gate; needs #160).
- **What exists in code today**: `Sound` is a stub in `src/TheST.Machine/Chips/Stubs.cs` (line ~70):
  a 16-byte register file, the select at offset `0x00`, the data at `0x02`, `SelectedRegister`,
  `Psg(index)` and `PortA` (R7 bit 7 = output; an input reads `$FF`). `Machine.cs` constructs
  `new Sound()`; `Disk` reads `Sound.PortA` for the side/drive selects. `SystemControlUnit.Sound.cs`
  is the **SCU's** sound channel (#135) and is not this ticket.
- **`check-sound-boundary`** is the SCU's check (#135, `SoundChecks.cs`). #157 adds a **new**
  `check-sound` command for the PSG; do not grow `check-sound-boundary` into it.
- **The boot pair is the owner's**: `scripts/cpu-shape-check.sh`'s `EXPECT_DIGEST`/`EXPECT_STREAM`
  carry the blessed pair. Measure any movement, post both shas and the counts, and do not edit the
  expectations yourself.

## 2. Where the evidence is

| what | path | section |
|---|---|---|
| the PSG study (the source of the numbers) | `research/standard-parts-implementation.md` | §6.1 clock/pins, §6.2 formulas/bus, §6.3 arithmetic, §6.4 the model table |
| the design | `design/sound-path.md` | §3 the PSG, §6 the run grain/logs, §7 the register map, §8 the gate |
| the block decision | `docs/adr/0018-sound-commits-a-stereo-block.md` | — |
| the LMC study (not this ticket) | `research/lmc1992-implementation.md` | §5/§7 |
| the stub | `src/TheST.Machine/Chips/Stubs.cs` | the `Sound` class |
| the disk's port A read | `src/TheST.Machine/Chips/Disk.cs` | `_psg.PortA` |
| the machine wiring | `src/TheST.Machine/Machine.cs` | `Sound`, `Disk` |
| the check style | `tools/validation-harness/SoundChecks.cs` | `check-sound-boundary`, the `Bench` pattern |
| the gate's rows | `scripts/validate.sh` | `check-sound-boundary`'s step, the witness rows |
| the harness dispatch | `tools/validation-harness/Program.cs` | the case list and the usage block |

The PSG study's numbers are `documented` from the YM2149 datasheet and Atari's diagnostics; the model
table's "difference" rows are a snapshot of the stub and are **not** all current (see §4).

## 3. The facts the implementation must match (the latest research)

Every row below is the latest word; the citation is the study section.

| fact | value | source |
|---|---|---|
| clock | **2 MHz**, the GSTMCU's `CLK2` on pin 22 — **not** `SCLK/4`; `SEL` open (pull-up) so no divide by two; 2 MHz is the part's maximum with `SEL` high | §6.1 |
| bus control | `BC1` = `SNDCS`, `BDIR` = `SNDIR`, `BC2` tied `VCC`; the register select is held until the next address | §6.1–6.2 |
| bus timing | write `tDW` ≥ 300 ns; read `tDA` = 400 ns; release ≤ 100 ns — all inside the 500 ns CPU cycle | §6.2 |
| register file | 16 bytes: R0/R1, R2/R3, R4/R5 tone; R6 noise; R7 mixer + port directions; R8–RA levels; RB/RC envelope period; RD shape; RE/RF ports | §6.2 |
| tone | `fT = 2 MHz ÷ (16 × TP)`, `TP` 12 bits (8 fine + 4 coarse); the counter is clocked at 125 kHz | §6.2–6.3 |
| noise | `fN = 2 MHz ÷ (16 × NP)`, `NP` 5 bits; 125 kHz at `NP` = 1 | §6.2–6.3 |
| envelope | `fE = 2 MHz ÷ (256 × EP)`, `EP` 16 bits; the counter runs at **32 × fE**; a step is `EP ÷ 250 000` s (4 µs at EP = 1); shapes CONT/ATT/ALT/HOLD | §6.2–6.3 |
| levels | `M` = 0: fixed 4-bit; `M` = 1: the envelope's 5-bit output | §6.2 |
| numbers | `TP` 284 → **440.1 Hz** (A4); `TP` 254 → 492.1 Hz; `TP` 1 → 125 kHz; `NP` 1 → 125 kHz | §6.3 |
| ports | R14/R15 latches with pull-ups; unwritten input reads `$FF`; port A: `IOA0` side select, `IOA1`/`IOA2` drive 0/1, `IOA3`/`IOA4` RTS/DTR, `IOA5` STROBE, `IOA6` GPO, `IOA7` n/c; port B is the printer's data bus `D0`–`D7` | §6.1–6.2 |
| clock provenance | the board's net is `CLK2`; the old "from `SCLK/4`" provenance is stale — `SCLK/4` is 2.0027 MHz, a third of a percent sharp | §6.1 |
| LFSR | **not in the study**: the study records the noise period formula, not the polynomial. The standard 17-stage, taps 17/14 is the working implementations' choice (`hatari/src/sound.c:971`) — mark it `inferred` | §6.4 / Hatari |
| reset | the datasheet has a `RESET` pin; the exact cleared state (registers, ports, counters) is **not** in the study — a seed, not a fact | §6.1/§6.2 |

Two corrections to the study's own §6.4 table, because they would mislead the build:

1. **`$FF9200` is not Sound's.** The table's "Microwire at `$FF9200`" is the pre-2026-11-11 label;
   the Microwire registers are **`$FF8922`/`$FF8924`** (`design/sound-path.md` §7, #27's ruling), and
   `$FF9200`–`$FF9217` is **Controllers'** port block (`#147`). Do not implement `$FF9200` here.
2. **The data port's read.** The table says "the data port never answers the selected register"; the
   current stub (`Stubs.cs:88–98`) **does** return `_psg[_selected]` on a read, and the design's §3.4
   says a read answers the selected register. The study's row is a snapshot of an earlier stub. Keep
   the design's shape; the check proves it.

And one design correction this session lands before the handoff: **`IOA6` is the GPO bit** — the
port A table in `design/sound-path.md` §3.3 now carries it (it was missing from the first cut).

## 4. Stale premises this handoff corrects

- "The PSG is one `Sound` object over three ranges (`$FF8800`, `$FF8900`, `$FF9200`)" — the current
  stub owns `$FF8800`/`$FF8802`; `$FF8900`–`$FF8913` is the **SCU's**; `$FF9200` is **Controllers'**.
  The PSG ticket is `$FF8800`/`$FF8802` only.
- "Controllers' side of the same pins" for the ports — #26's Q6 ruling: **Sound owns the latches**
  (`R14`/`R15` and R7's direction bits); Controllers owns the *functions* (drive selects, printer,
  RTS/DTR). Do not move the latches to `Controllers`.
- "The clock is derived from `SCLK/4`" — the board's net is `CLK2` at 2 MHz; the design and the study
  both say so. The `design/virtual-chips.md` §4 provenance is already corrected.
- "The PSG's read is a separate data byte" — the hardware's read mode answers the selected register;
  the stub's separate store is the difference the study records, not the target.
- The design's port A table's first cut omitted `IOA6`; it is fixed. Do not re-cut it.
- The `Sound` stub's comment already says it does not own `$FF9200` (#147's correction). Trust the
  comment over the study's old table.

## 5. How to slice #157

One commit per instrument, all on the `157-psg` worktree:

1. **The register file** — `Sound` becomes the 16-register PSG: select held, data read/write, the
   `Register(offset, value, isWrite)` seam the decode already calls; keep `SelectedRegister`, `Psg`
   and `PortA` (Disk depends on `PortA`). The stub's data-byte store goes.
2. **The counters** — the three tone counters (12-bit `TP`), the noise LFSR (5-bit `NP`), the envelope
   (16-bit `EP`, 32 × fE, 5-bit level, four shapes), advanced **arithmetically** to the observed
   instant; no per-edge records, no `nextDeadline` for the PSG (the block is #160).
3. **The ports** — R14/R15 latches, R7 directions, pull-ups (`$FF` on an input), `PortA` for `Disk`
   (`IOA0` side, `IOA1`/`IOA2` drive selects, active low). `Controllers` is untouched.
4. **The reset** — registers cleared, ports input, counters at zero; mark the exact state as the
   datasheet's seed (§6).
5. **`check-sound`** — the new command, the PSG rows of §6, registered in `Program.cs` and
   `scripts/validate.sh`; Debug and Release builds excluded from the check (the harness's chip rows
   convention).
6. **The record** — `scripts/validate.sh` PASS; the boot pair measured; #157 comment, close; one line
   on #156; this handoff stamped.

Do not start the requester, the LMC or the block. If a row needs the DMA sample clock, it is #158's;
the PSG's counters alone are enough for #157.

## 6. `check-sound` — the rows #157 owns

A new Debug-only command (`check-sound`), a `Bench` that constructs a `Machine`, drives the bus with
`WorkloadDriver`, and reads `Machine.Sound`'s state. Every expectation is the datasheet's, recomputed
in the check — never read from the chip's own helper.

| row | assertion |
|---|---|
| the register file | `$FF8800` selects; `$FF8802` writes and reads the selected register; the select is held across accesses; a select of `$0F` reaches R15 |
| tone A/B/C | `TP` 284 → 440.1 Hz, `TP` 254 → 492.1 Hz, `TP` 1 → 125 kHz; the counter's toggles at the right instants; the three channels independent |
| noise | `NP` 1 → 125 kHz; the LFSR's first 32 bits and its period (17-stage, taps 17/14 — mark `inferred`) |
| envelope | `EP` 1 → 4 µs per step; the four shapes' step sequences; the 5-bit level at the channel |
| the ports | unwritten inputs read `$FF`; R7 direction bits; `PortA`'s `IOA0`/`IOA1`/`IOA2` levels; `Disk` sees them |
| reset | the cleared register file and the input ports; the counters start at zero |
| the readback | a data read after a write answers the written byte; the select is not disturbed |

The check prints `ok`/`FAIL` per assertion and ends `sound PASS` / `sound FAIL`; `validate.sh`'s step
takes the count from `grep -c '   ok '` and reports `sound: N assertions`. The row is the gate's only
PSG evidence until #161's witness.

## 7. What must stay `unknown`

| question | state | the experiment that settles it |
|---|---|---|
| the noise LFSR's polynomial | 17-stage, taps 17/14 is the working implementations' choice, `inferred` | a real-STE noise capture, or a die study; the check asserts the standard sequence and labels it |
| the exact reset state | the datasheet's `RESET` pin, but the study does not say which latches clear | a board test: reset, then read R0–R15 and the ports; the check's reset row is our declared state, not the hardware's |
| the data port's read value | the design says the selected register; the study's §6.4 row is a snapshot | the datasheet's read-mode wording; if the part answers something else, the check's row moves |
| the port pull-up value | `$FF` is the digital read; the resistor is analog | a meter on the pin; not modelled |
| `IOA6`'s GPO function | unused on this board | the board's net; not modelled |
| the PSG's analog output | out of scope: the block/mix is #160/#161 | — |

Do not turn any of these into a plausible constant. The check may assert our declared value; the
handoff and the ticket must say it is declared.

## 8. Pitfalls that cost the last sessions time

- **Never build or commit in `/opt/data/the-st`** — another session writes there. Worktree only:
  `git worktree add /opt/data/the-st-wt/157-psg -b 157-psg origin/main`.
- **`$FF9200` is Controllers'.** The old Microwire label is a trap; the PSG ticket is
  `$FF8800`/`$FF8802` only.
- **`$FF8900`–`$FF8913` is the SCU's** sound channel (`SystemControlUnit.Sound.cs`, #135). Do not read
  or write it from the PSG; the `SREQ`/`SLOAD` path is #158's.
- **`Disk` reads `Sound.PortA`** (`Disk.cs:~326`). Keep the accessor and its semantics: R7 bit 7 is
  the output direction, an input reads `$FF`, `IOA0` is the side select, `IOA1`/`IOA2` the drive
  selects, **active low**.
- **`Controllers` is not yours.** Do not touch `Chips/Controllers*`, the IKBD or the resolver; the
  port *functions* are its side of the pins.
- **The run grain**: the PSG's counters are arithmetic; do not add a wake per tone/noise/envelope
  edge. The block (#160) will consume the state; G8 is 11 ms and the boot is measured.
- **The boot pair is the owner's**: if the PSG build moves the boot (EmuTOS reads the PSG), measure
  `boot --frames 1400`, post both shas and the counts; do not edit `EXPECT_DIGEST`/`EXPECT_STREAM`.
- **`set -u` makes `$FF8800` an unbound variable** in a `validate.sh` step string; escape it.
- **`TreatWarningsAsErrors`**; Debug and Release both build 0 warnings; the check is Debug-only.
- **The `Sound` class is constructed in `Machine.cs`** and `Disk` takes it by name; keep the
  constructor and the public surface (`PortA`, `SelectedRegister`, `Psg`) or update every caller.
- **The check's bench must not sample the chip through a bus access it is timing**; the
  `check-sound-boundary` `Bench` is the pattern — drive `WorkloadDriver`, read the chip's state after
  `Engine.Run(instant)`.

## 9. Definition of done

1. `Sound` is the PSG: the register file, the three tone counters, the noise LFSR, the envelope, the
   ports and the reset; `PortA` still feeds `Disk`; no requester/LMC/block.
2. `check-sound` is green in Debug, with the rows of §6; it is registered in `Program.cs`'s case list
   and usage, and `scripts/validate.sh` runs it and prints `sound: N assertions`.
3. `scripts/validate.sh` PASS, exit 0; the stamp directory's logs are quoted on #157.
4. Debug and Release build 0 warnings; the Release assemblies have no `Digest`/`ASSERTION` literals.
5. If the boot moved: both shas, the counts and `frames_to_desktop` are posted on #157, and the owner's
   blessing is asked; the pair's expectations are untouched.
6. G8 within 11 ms on the unmodified boot (quote the parent series if another session is running).
7. Record order: the check's lines from `runs/<stamp>/`; the comment on #157; close; one line on
   #156's *Decisions so far*; stamp this handoff; the successor pointer to **#158** and **#159**
   (parallel) and **#160** (blocked by all three).

## 10. Suggested skills

- **`the-st-virtual-chips`** — the engine seams, the run-ahead rule, the internal-log/anchor rule.
- **`the-st-68000-core`** — the worktree, one commit per green gate, the pair's discipline.
- **`the-st-perf-measurement`** — G8 if the run grain or the boot's work moves.
- **`systematic-debugging`** — if a counter or a bus read disagrees with the datasheet.
- **`hardware-reference-docs`** — only if the PSG study needs a dated correction.

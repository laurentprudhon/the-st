# `the-st` — `#88` the pins and the bus state machine: `S0`–`S7`, the strobes and the access class

**Take `#72`'s residue first.** The gate is red on `main` at 818 records (`the-st-72-the-an-residue.md`,
FINDINGS 97) and every campaign ticket's acceptance is 317 500 / 317 500, so this ticket's corpus row
cannot hold until that lands. If the two are worked in one session, that first and this second; there is no
overlap in the files.

**Numbers** re-taken 2026-12-10 on `origin/main` `dc80a80` (`#195`'s merge + the briefs), Debug, from the
worktree root:

```
--corpus mame                    316,682 / 317,500  (818 failed — #72's six families), exact-clock 317,500 (100.0 %)
--corpus clk --dir tests/680x0/full  863,265 / 1,000,060, exact-clock 819,372 (81.9 %)
decode-golden                    65,536 / 65,536
boot --frames 800                ab733cbd… / 4b87d979…, desktop 786, 38 071.4 pops
folds --frames 1400 colour       5d3389ce… / 05ff0dc3…, desktop 786, 37 650.5
folds --frames 1400 mono         e0b21e33… / dc2c47a1…, desktop 776, 40 302.8
cpu-surface                      0 divergences
comment-states --check           0 findings in 14 files
```

**Re-take every number below on the tree you branch from; `main` moves often.**

**Read first**: #88's body (its verification block's boot pair predates `#87` — the blessed pair is the one
above, desktop 786); `design/cpu-silicon.md` §1's row for `M68000.Bus.cs` and the dependency bands;
`M68000.Pins.cs`'s header (it names exactly what `#88` owns); `BeginCycle`/`EndCycle` in `M68000.cs` and
their comments; `M68000.Arbitration.cs`'s header (the S0/S1 hold is *its* rule, ADR 0019 §4); tutorial
§8.1–§8.4.

## 0. The worktree

```bash
git worktree add -b 88-the-pins-and-the-bus /opt/data/the-st-wt/88-the-pins-and-the-bus origin/main
cd /opt/data/the-st-wt/88-the-pins-and-the-bus
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
scripts/fetch-m68000-microcode.sh
git status --short                        # empty
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug           # Build succeeded
dotnet build TheST.sln -c Release         # the shape check runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H cpu-tests --corpus mame                # 316,682 / 317,500 — #72's residue, green after it
```

**Do not work in `/opt/data/the-st`** — it is shared with other sessions. **Never `git add -A`**: stage the
files you mean, by name.

## 1. What the tree hands you

Measured on `dc80a80`:

| the body's bullet | the tree today |
|---|---|
| the named pins get their *semantics* | **half**: all 60 levels exist in `M68000.Pins.cs` — `A1`–`A23`, `D0`–`D15`, `AS`, `UDS`, `LDS`, `RW`, `DTACK`, `BERR`, `HALT`, `RESET`, `CLK`, `FC0`–`FC2`, `IPL0`–`IPL2`, `BR`/`BG`/`BGACK`, `E`/`VPA`/`VMA` (the last three read false and nothing drives them, ADR 0015 §1). The file's header says what it decodes today — the strobes and the control word — and names what it does **not** own: *"the byte lane's exact drive (UDS/LDS as a lane, the mid-word cases), the `S0`…`S7` window a handshake belongs to, and `DTACK`/`BERR` sampling as the state machine sees them. #88 turns them into the bus state machine's own levels."* `UDS`/`LDS` derive from the record's lane today, `FC0`–`FC2` from `AccessClass`, `AS` from the cycle's record. Missing: `AS`'s assertion named at S2, and `DTACK`/`BERR`'s sampling rule (S3–S5) in the code |
| `S0`–`S7` as named states of one method | **not started**: `Instruments.BusState` is one line — `BusState => _cpu.Pads.AS ? "S2" : "S0"` (`M68000.Emulator.cs`) — and `S0`/`S1`/`S7` appear in `BeginCycle`/`EndCycle`'s comments only. The leaf is 15 `BeginCycle` + 15 `EndCycle` call sites in `M68000.cs` |
| the microcycle discipline (two clocks a word, four an access) | **landed by `#94`**: `Microcycle.Phase`/`PhaseAt` in `M68000.Clock.cs`, `Pins.CLK` reads it |
| the access class becomes a value | **half**: `AccessClass` = `Data`/`Program`/`CpuSpace` (MAME's `SSW_DATA`/`SSW_PROGRAM`/`SSW_CPU`), chosen by the caller, read by `FunctionCode` (FC 6/2, 5/1, 7) and the SSW's composition. The manual's four classes (`i`/`f`/`n`/`t`) and read/write × byte/word are still arguments, not one value: the control word packs `RW`=0x0100, size=0x10, odd=0x01, `FC`=bits 12–14 |
| the pins are their own block, `E` has no logic | **done**: `M68000.Pins.cs` is the file, with the buffers that connect it to `AOB`/`DOB`/`DBIN` |
| the bus state is displayable, `S0`…`S7` | **not started** (the stub above); `cpu-surface` already names `BusState`, so the member exists and only its answer is missing |
| a test asserts the byte-lane rule | **not started**: `check-bus` (`#163`) grades the wire set, the relay, the owner and the disk's burst — nothing asserts an odd byte writing `LDS` with `A1`=1 |

**The one thing that is green and is not this ticket's**: `check-bus`, `check-arbitration` and the SCU's
wake ladder read the same record stream. A change to what the CPU puts on `Wires.Bus` moves them, so run
the gate's rows before believing a bus step is behaviour-neutral.

**The map's file does not exist.** `design/cpu-silicon.md` §1 gives `M68000.Bus.cs` the block — *"the eight
states and the wait rule, the strobes and the byte lane, the access class, `DTACK`/`BERR` sampling,
`FC0–FC2` from the class, the `IPL` sampling, and `Instruments.BusState`"* — and the dependency bands put
`Bus` in band 2 beside the decode, *"driven by the class, reports `DTACK`/`BERR`"*. Today the two cycle
methods live in `M68000.cs` and the pads in `M68000.Pins.cs`. Creating the map's file is part of the
ticket; the **arbitration machine stays in `M68000.Arbitration.cs`** (`#162` owns it, seven states,
seventeen transitions), and `BeginCycle`/`EndCycle` are its two callers (`CycleBegins`/`StrobesAsserted`,
`CycleEnds`/`PublishGrant`).

## 2. The asks, in order, with the witness for each

1. **The class is one value.** `AccessClass` + read/write + byte/word become the script's statement
   (`i`/`f`/`n`/`t` × `r`/`w` × `b`/`w`, `m68000-silicon-implementation.md` §8), and `BeginCycle` reads it
   instead of three arguments; `FC0–FC2` derive from it and never the other way round. **Witness**: the
   corpus both columns, `--trace 4` on a `MOVE.W D0,(A1)` (the lane and the FC in the record), and
   `check-bus`'s rows unmoved.
2. **`S0`–`S7` named in the leaf.** One method whose branches read like tutorial §8.2's table, with the
   wait-state rule (*"every clock `DTACK` is late adds a whole clock"*) visible in the code and the
   **read-modify-write variant** (AS held across two handshakes) named — not a second state machine: the
   S0/S1 hold is `M68000.Arbitration.cs`'s rule and the bus states are where it shows. **Witness**:
   `--clocks` and `--reads` unchanged on all 317 500 records, and the fold pair unmoved — the states are a
   *reading* of what the leaf already does, so a number that moves is a step that changed the machine.
3. **The strobes get their instants.** `AS` asserted at S2, `UDS`/`LDS` from the lane, `R/W`,
   `DTACK`/`BERR` sampled in S3–S5 — each named where the leaf makes it. **Witness**: `check-bus`'s
   exchange rows, and one `--trace` on a byte write to an odd address (`A1`=1, `LDS` asserted, `UDS`
   negated).
4. **The display.** `Instruments.BusState` reads `"S0"` … `"S7"`, `"S0"` whenever no cycle is in progress,
   composed **on read**, never per cycle (G8). **Witness**: the strings themselves, and the same
   `--trace`'s order: `S0→S1→S2→S3/S4/S5→S6→S7` on the worked case, the RMW pair holding `AS` named as
   such.
5. **The byte-lane test.** A harness row (`check-bus`'s own file) asserting the rule on one worked case
   each way. **Witness**: the row itself, and its absence in the parent's `check-bus`.
6. **The map's file.** `M68000.Bus.cs` created for the block's own members, the two cycle methods and the
   pads' state machine moved into it, `M68000.cs` keeping the chip's loop and the boundary. **Witness**:
   `cpu-surface` unchanged (the surface is the ADR's, not the file's), the corpus, the folds, and
   `design/cpu-silicon.md` §1's "occupied, then empty" row updated if the move changes it.

## 3. The bar

`--corpus mame` **317 500 / 317 500 state and exact-clock** (after `#72`) · `--corpus clk --dir
tests/680x0/full` 863,265 / 1,000,060 with its red-file set identical record for record and exact-clock
819,372 · `decode-golden` 65 536/65 536 · `boot --frames 800` `ab733cbd…`/`4b87d979…`, desktop 786,
38 071.4 pops · folds (`--frames 1400`) `5d3389ce…`/`05ff0dc3…` (786, 37 650.5) and
`e0b21e33…`/`dc2c47a1…` (776, 40 302.8) · `cpu-surface` PASS · `comment-states.py --check` 0 in 14 files ·
G8 median `parent + 0.3 ms` and never above **7.00 ms** (`G8_BUDGET`, the owner's word of 2026-12-09) from
three interleaved Release pairs at the same `frame_n` · `scripts/validate.sh` PASS, including `check-bus`,
`check-arbitration` and `check-scu-trace`: **a bus change moves those**, so a red row there is not the host.

## 4. Traps

1. **Three gates read the same records** (the corpus, `check-bus`, the SCU's wake ladder). A `Wires.Bus`
   record added or moved is legitimate only when it is the *pin*, and the wake ladder's first differing
   frame is the evidence to quote — re-bless `boot-scu-wakes` in the same PR when it moves.
2. **The S0/S1 hold is the arbitration machine's.** `BeginCycle`'s comment already names it ("the manual's
   S0/S1 window, where the arbitration machine may not change state"); the bus states show it, they do not
   re-implement it, and `check-arbitration`'s rows are not a work queue (the unit is inert without a
   requester).
3. **A timing charge is a wait, not an `Advance`** (`WaitFor(Clock + n × TicksPerCpuClock, …)`) or the CPU
   runs ahead of the beam and the boot loses its counts.
4. **`--trace` prints the core's bus cycles only** — the `n` rows are the corpus's — so a state that spends
   clocks and touches nothing cannot be placed from a trace; the boot pair is that witness
   (`references/comments-pass.md` §6).
5. **BERR is a fault the CPU reports, not a protocol**: `HALT`+`BERR` rerun mode is out of scope and the
   double fault is `#93`'s documented gap.
6. **`E`/`VPA`/`VMA` are levels with no logic** — the owner's ruling; a ticket that gives them a divider is
   the 6800 group coming back.
7. **`RESET`'s three numbers are not this ticket's to settle** (124 clocks on the pin, 128 as the charge
   row, 132 as the manual's derived total) — the body says so and the corpus is exact today.
8. **The comments guard counts a bare blank line**, and the bus leaf's comments are dense: a reformat that
   adds one inside a `#if DEBUG` block is the guard's business.
9. **G8 is the host's number.** `#195` measured the parent at 7.42–7.54 ms on `727b29d` where it had read
   6.63–6.71 when `#87` landed it: quote the series and the parent's own absolute, sample
   `ps -eo pcpu,args` for a foreign `validation-harness`, and never re-roll for a green.
10. **`#191` will rewrite every member's opening in these files.** If it lands first, rebase; if this lands
    first, leave the new members with their quotation + § (the rule is not this ticket's to defer).

## 5. After it

- `#191` (the quotation rule outside the scripts) — independent, comments only, landable any time.
- `B2` (`AUH`/`AUL`) — after the pins, per the campaign's plan.
- The map's next row after F is M (`#101`, the peripherals' `/RESET` input) — a different block; take it
  when the campaign's route says so, not by proximity.

## 6. Reading list

- #88's body; `design/cpu-silicon.md` §1 (the top band's row for `M68000.Bus.cs`, the dependency bands) and
  §3 (the latch table).
- `M68000.Pins.cs` (the header, `Current()`, `UDS`/`LDS`, `FC0`–`FC2`), `BeginCycle`/`EndCycle` in
  `M68000.cs`.
- `M68000.Arbitration.cs` (the header's rules list and the S0/S1 hold), `M68000.Clock.cs`
  (`Microcycle.Phase`/`PhaseAt`).
- `references/silicon-shape.md` §6–§7; `references/prefetch-read-placement.md`; the skill's
  `references/bus-arbitration.md`.
- `tools/validation-harness/CheckBus.cs`'s header (the rows `check-bus` grades today) and `#163`'s record;
  ADR 0015 §1 (the surface's freezes) and ADR 0019 §4.1 (the arbitration table).

# `the-st` — `#88` the pins and the bus state machine: `S0`–`S7`, the strobes and the access class

**Numbers** re-taken 2026-12-09 on the tree `#87` left (`7ae4420`, off `origin/main` = `2966113`), Debug:
`--corpus mame` 317 500 / 317 500 state and exact-clock 100.0 % over 127 files, `decode-golden`
65 536 / 65 536, `boot --frames 800` `ab733cbd…`/`4b87d979…` desktop 786, folds (`--frames 1400`)
`5d3389ce…`/`05ff0dc3…` desktop 786 and mono `e0b21e33…`/`dc2c47a1…` desktop 776, `cpu-surface` 0
divergences, `comment-states.py --check` 0 findings in 13 files. **Re-take every number below on the tree
you branch from; `main` moves often.**

**Read first**: #88's body; `design/cpu-silicon.md` §1's row for `M68000.Bus.cs` and §3 (the latch table);
`M68000.Pins.cs`'s header (what the file owns and what it does not); `BeginCycle`/`EndCycle` and their
comments in `M68000.cs`; tutorial §8.1–§8.4 (`research/` holds the mirror); #163's `check-bus` rows.

**Branch**: `88-the-pins-and-the-bus`, in its own worktree off `main`:

```bash
git worktree add -b 88-the-pins-and-the-bus /opt/data/the-st-wt/88-the-pins-and-the-bus origin/main
cd /opt/data/the-st-wt/88-the-pins-and-the-bus
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
cp -a /opt/data/the-st/roms/. roms/
ls research/vendor/m68000 >/dev/null || (rm research/vendor && scripts/fetch-m68000-microcode.sh)
git status --short                        # empty
```

**Do not work in `/opt/data/the-st`** — it is shared with another session. **Never `git add -A`**:
`research/vendor` is tracked as an absolute symlink by mistake (open as #190) — stage the files you mean,
by name.

## 0. Preconditions — green before you touch it

```bash
cd /opt/data/the-st-wt/88-the-pins-and-the-bus
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug                 # Build succeeded
dotnet build TheST.sln -c Release               # the shape check runs the Release apphost and never builds it
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H decode-golden                                # 65,536 / 65,536
$H cpu-tests --corpus mame                      # 317,500 / 317,500, exact-clock 100.0 %, 127 files
$H boot --frames 800                            # ab733cbd… / 4b87d979…, desktop 786
$H cpu-surface                                  # 0 divergences
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 0 findings in 13 files
```

The bus is a *behaviour-neutral* block: nothing on the bus's timing may move the corpus, so a red record
after any step is the step's bug and not a rule to re-measure.

## 1. What the tree hands you

The body was written before #85 and #163 landed. Measured on `7ae4420`:

| the body's bullet | the tree today |
|---|---|
| the named pins of #85 get their semantics | **half**: all 60 levels exist in `M68000.Pins.cs` — `A1`–`A23`, `D0`–`D15`, `AS`, `UDS`, `LDS`, `RW`, `DTACK`, `BERR`, `HALT`, `RESET`, `CLK`, `FC0`–`FC2`, `IPL0`–`IPL2`, `BR`/`BG`/`BGACK`, `E`/`VPA`/`VMA` (the last three read false and nothing drives them, ADR 0015 §1). `UDS`/`LDS` already derive from the byte lane (`Current().Asserted && (Word \|\| !OddLane)`), `FC0`–`FC2` from `AccessClass` via `FunctionCode`, `AS` from the cycle's record. Missing: `AS`'s assertion named at S2, and `DTACK`/`BERR`'s sampling rule (S3–S5) visible in the code |
| `S0`–`S7` as named states of one method | **not started**: `Instruments.BusState` is one line — `BusState => _cpu.Pads.AS ? "S2" : "S0"` (`M68000.Emulator.cs`) — and `S0`/`S1`/`S7` appear in `BeginCycle`/`EndCycle`'s comments only. The leaf is 15 `BeginCycle` and 15 `EndCycle` call sites in `M68000.cs` |
| the microcycle discipline (two clocks a word, four an access) | **landed by #94**: `Microcycle.Phase`/`PhaseAt` in `M68000.Clock.cs`, `Pins.CLK` reads it |
| the access class becomes a value | **half**: `AccessClass` = `Data`/`Program`/`CpuSpace` (MAME's `SSW_DATA`/`SSW_PROGRAM`/`SSW_CPU`), chosen by the caller and read by `FunctionCode` and the SSW composition. The manual's four classes (`i`/`f`/`n`/`t` = instruction / data / none / interrupt acknowledge) and read/write × byte/word are still arguments, not one value |
| the pins are their own block, `E` has no logic | **done**: `M68000.Pins.cs` is the file, with the buffers that connect it to `AOB`/`DOB`/`DBIN` |
| the bus state is displayable, `S0`…`S7` | **not started** (the stub above); `SurfaceCommand` already names `BusState` in the ADR transcription, so the member exists and only its answer is missing |
| a test asserts the byte-lane rule | **not started**: `check-bus` (#163) grades the wire set, the relay, the owner and the disk's burst — nothing asserts an odd byte writing `LDS` with `A1`=1 |

**The one thing that is green and is not this ticket's**: `check-bus`, `check-arbitration` and the SCU's
wake ladder all read the same record stream. A change to what the CPU puts on `Wires.Bus` moves them, so run
them (`scripts/validate.sh`'s rows) before believing a bus step is behaviour-neutral.

## 2. The asks, in order, with the witness for each

1. **The class is one value.** `AccessClass` + read/write + byte/word become the script's statement
   (`i`/`f`/`n`/`t` × `r`/`w` × `b`/`w`, `m68000-silicon-implementation.md` §8), and `BeginCycle` reads it
   instead of three arguments. **Witness**: the corpus both columns, `--trace 4` on a `MOVE.W D0,(A1)` (the
   byte lane and FC in the record), and `check-bus`'s rows unmoved.
2. **`S0`–`S7` named in the leaf.** One method whose branches read like tutorial §8.2's table, with the
   wait-state rule ("every clock `DTACK` is late adds a whole clock") in the code and the read-modify-write
   variant (AS held across two handshakes) named. **Witness**: `--clocks` and `--reads` unchanged on all
   317 500 records, and the fold pair unmoved — the states are a *reading* of what the leaf already does, so
   a number that moves is a step that changed the machine.
3. **The strobes get their instants.** `AS` asserted at S2, `UDS`/`LDS` from the lane, `R/W`, `DTACK`/`BERR`
   sampled in S3–S5 — each named where the leaf makes it. **Witness**: `check-bus`'s exchange rows, and one
   `--trace` on a byte write to an odd address (`A1`=1, `LDS` asserted, `UDS` negated).
4. **The byte-lane test.** A harness row (`check-bus`'s own file) that asserts the rule on one worked case
   each way. **Witness**: the row itself, plus its absence in the parent's `check-bus`.

## 3. The bar

`--corpus mame` **317 500 / 317 500 state and exact-clock** · `decode-golden` 65 536/65 536 ·
`boot --frames 800` `ab733cbd…`/`4b87d979…`, desktop 786 · folds (`--frames 1400`)
`5d3389ce…`/`05ff0dc3…` (786) and `e0b21e33…`/`dc2c47a1…` (776) · `cpu-surface` PASS ·
`comment-states.py --check` 0 · G8 median `parent + 0.3 ms` on the desktop window, from three interleaved
Release pairs at the same `frame_n` · `scripts/validate.sh` PASS, including `check-bus`,
`check-arbitration` and `check-scu-trace`: **a bus change moves those,** so a red row there is not the host.

## 4. Traps

1. **This block has three gates that read the same records** (the corpus, `check-bus`, the SCU's wake
   ladder). A `Wires.Bus` record added or moved is legitimate only when it is the *pin*, and the wake
   ladder's first differing frame is the evidence to quote — re-bless `boot-scu-wakes` in the same PR when
   it moves.
2. **The absolute G8 budget is the host's** (#176): quote the delta's median and the parent's own absolute,
   and never quote a pre-#140 parent (the desktop frame moved from 602 to 786; the shape check says "not a
   comparison" and that is the instrument).
3. **A timing charge is a wait, not an `Advance`** (`WaitFor(Clock + n × TicksPerCpuClock, …)`) or the CPU
   runs ahead of the beam and the boot loses its counts.
4. **`E`/`VPA`/`VMA` are levels with no logic** — the owner's ruling. A ticket that gives them a divider is
   the 6800 group returning, which ADR 0015 §1 refuses.
5. **`RESET`'s three numbers are not this ticket's to settle** (124 clocks on the pin, 128 as the charge
   row, 132 as the manual's derived total) — the body says so and the corpus is exact today.
6. **The comments guard counts a bare blank line**, and the bus leaf's comments are dense: a reformat that
   adds one inside a `#if DEBUG` block is the guard's business.

## 5. Reading list

- #88's body; `design/cpu-silicon.md` §1 (the top band) and §3; `design/cpu-core.md`'s bus section.
- `M68000.Pins.cs` (the header, `Current()`, `UDS`/`LDS`, `FC0`–`FC2`), `BeginCycle`/`EndCycle`.
- `M68000.Clock.cs` (`Microcycle.Phase`/`PhaseAt`, #94's landing).
- `references/silicon-shape.md` §6–§7; `the-st-68000-core`'s `references/bus-arbitration.md`.
- `tools/validation-harness/CheckBus.cs`'s header (the rows `check-bus` grades today) and `#163`'s record.

# `the-st` — `#88` after: the pins and the bus, and the file the map asked for

**Landed**: `M68000.Bus.cs` — the map's `µP CONTROL LOGIC` / `BUS CONTROL` / `INT LOGIC` / `FC LOGIC`
block (`design/cpu-silicon.md` §1), created out of `M68000.cs` — with the access class as one value, the
eight states of tutorial §8.2 read off the cycle's own two instants, and three new `check-bus` rows
(the class, the byte lane, the state sequence). **The gate is green on every row but G8's absolute
sub-row**: the corpus both columns 317 500 / 317 500, the folds at `main`'s blessed pair, `validate.sh`
PASS — and the G8 red is the host's, with the parent over the same budget on all three of its runs (§5).

**Tree**: branch `88-the-pins-and-the-bus` off `origin/main` `6743549`. The brief's numbers were taken on
`4dae36f`, and `main` moved between the two: the CLK column reads **864 218** here where the brief says
863 265, and the `boot --frames 800` pair is `89804647… / 18dfb5fc…` where the brief says
`ab733cbd… / 4b87d979…`. Both are the parent's own readings on the same host, not this ticket's — the
A/B below is parent against branch, command for command.

## 1. The commits

| commit | the words it was allowed | what moved |
|---|---|---|
| `87f1c1d` | `bus(#88): the bus gets its block — the class is one value, the states are a reading` | `M68000.Bus.cs` created; the class, the two cycle methods, the answer's sampling moved out of `M68000.cs`; `Instruments.BusState` delegates |
| (harness) | `bus(#88): check-bus grades the class, the byte lane and §8.2's states` | `CheckBus.cs` +250 lines: three rows, one minimal bench |

## 2. The witnesses, parent against branch

Every row is the same command on the same host, minutes apart. Parent = `6743549` (a detached worktree
with the two corpus symlinks and the ROMs), branch = the two commits above.

| witness | parent `6743549` | branch |
|---|---|---|
| `cpu-tests --corpus mame` | 317 500 / 317 500, exact-clock 317 500 (100.0 %), T2 corrections 4 445 | identical |
| `cpu-tests --corpus clk --dir tests/680x0/full` | 864 218 / 1 000 060, exact-clock 819 372 (81.9 %) | identical |
| `cpu-tests --corpus mame --clocks FILE` | 317 501 lines | byte-identical (`cmp`) |
| `cpu-tests --corpus mame --reads FILE` | 2 500 lines | byte-identical (`cmp`) |
| `decode-golden` | 65 536 / 65 536 | identical |
| `boot --frames 800` | `89804647…` / `18dfb5fc…`, desktop 786, 38 071.4 pops | identical |
| folds, colour (`boot --frames 1400`) | `4c060260…` / `59ceddae…`, desktop 786 (the script's constants) | identical — and equal to `EXPECT_DIGEST`/`EXPECT_STREAM` |
| folds, mono (`boot --frames 1400 --monitor mono`) | `b60344df…` / `b475e68b…`, desktop 776 | identical — and equal to `EXPECT_MONO_DIGEST`/`EXPECT_MONO_STREAM` |
| `cpu-surface` | 0 divergences | 0 divergences (the surface is the ADR's, not the file's) |
| `comment-states.py --check` | 0 findings in 13 files | 0 in 14 (the new file adds none) |
| `check-bus` | 17 `ok`, PASS | 24 `ok`, PASS |
| `scripts/validate.sh` | — | PASS (see §5) |

**The sharpest proof is not the parent comparison — it is the constants.** The branch's two folds equal
`EXPECT_*` in `scripts/cpu-shape-check.sh`, i.e. they are `main`'s own blessed pair to the byte, and the
`--clocks`/`--reads` dumps are `cmp`-identical per record: the states are a *reading* of the leaf, so a
number that had moved would have been a step that changed the machine.

## 3. What the block now owns, in the map's own words

| `design/cpu-silicon.md` §1's clause | where it is |
|---|---|
| the eight states and the wait rule | `BusState`, `BusPhase`, `BusPhaseAt` — one state per half-clock, the stretch in `S5` |
| the strobes and the byte lane | `BeginCycle`'s `S1`/`S2` records and `Pins.UDS`/`LDS` off the control word's lane |
| the access class | `AccessClass`, `BusAccess`, `FunctionCode` — the class decides `FC0–FC2`, never the reverse |
| `DTACK`/`BERR` sampling | `EndCycle`'s one read of the answer's lane (`S3–S5`), named in place |
| `FC0–FC2` from the class | `FunctionCode`, read at the one site that composes the control word |
| `IPL` sampling | unchanged: `Pins.IPL0–2` read the net, `M68000.cs`'s boundary samples — not this ticket's |
| `Instruments.BusState` | `"S0"`…`"S7"` through `BusPhase`, `"S0"` with no cycle in progress |

## 4. The traps that were real

1. **`size == 1` means word, and a refactor can read it backwards.** The leaf spells byte/word as
   `size == 0` / `size == 1`, and the address-error test was `size == 1 && (address & 1) != 0`. Turning
   that into the value's `Size == 0` (byte) inverted the rule — a *byte* at an odd address faulted and a
   word did not — and the first `check-bus` run after the refactor said so through `#163`'s own burst row
   (`BR`/`BG`/`BGACK` empty: the disk program's `move.b #0,$FF860D` is a byte write to an odd register
   address, so it took an address error and never reached the FDC). `access.IsWord` is the test, and the
   burst row is the instrument that caught it, not the corpus (a MAME record is one instruction and the
   exception was the corpus's own).
2. **A live reader cannot see S6 or S7.** The release record *is* the answer's record, so a reader inside
   the wait has no instant to place the last clock on — and `Engine.MachineTime` only visits instants, of
   which a suspended cycle has few. The instrument's reading is honest (`S0`…`S5` live, and `S6`/`S7` when
   the cycle's answer has been written); the *sequence* is walked after the fact by `BusPhaseAt`, which
   is what `check-bus`'s row does. A future display that prints the state per frame will therefore see
   `S1` or `S5` most of the time, and that is the machine, not a gap.
3. **The release and the next assertion share an instant** on back-to-back cycles, so `Pins.AS` never
   reads false through a run of prefetches and the display steps `S7` → `S1`, never through `S0`. The
   read-modify-write pair's held `AS` is the manual's own variant and is named in the file's header as
   the script's (ADR 0015 §1.1 refuses it a member); this core issues two cycles with a release between
   them, so the display cannot tell a pair from any two adjacent cycles.

## 5. The bar as it stands

`--corpus mame` **317 500 / 317 500 state and exact-clock** · `--corpus clk --dir tests/680x0/full`
**864 218 / 1 000 060** with exact-clock **819 372** · `decode-golden` **65 536 / 65 536** ·
`boot --frames 800` **`89804647…` / `18dfb5fc…`**, desktop **786**, **38 071.4** pops · folds
(`--frames 1400`) colour **`4c060260…` / `59ceddae…`** (786) and mono **`b60344df…` / `b475e68b…`**
(776) — both the script's constants · `cpu-surface` **0 divergences** · `comment-states.py --check`
**0 in 14 files** · `check-bus` **PASS, 24 assertions** · `scripts/validate.sh` **PASS on every row but
G8's absolute sub-row**.

**The shape check's stamp** — `child f3daec1 (working tree clean)`, `parent 6743549`, run
`runs/20261211T004801Z/shape`:

| verdict | measured | status |
|---|---|---|
| corpus mame | 317 500 / 317 500 state, 317 500 exact-clock, 127 files | PASS |
| folds | `4c060260…` / `59ceddae…`, desktop 786 (779, sampled 788), 37 646.5 pops | PASS |
| mono fold | `b60344df…` / `b475e68b…`, desktop 776, 7 161 153 instructions, 40 301.3 pops | PASS |
| G8 | parent 7.61 / 7.38 / 7.63 vs child 7.68 / 7.56 / 7.65 ms; deltas **+0.09 / +0.32 / +0.11**, median **+0.11 ms**; 390 frames a side; **37 646.5 pops a frame both sides** | **FAIL — the absolute, not the delta** |
| interface | `cpu-surface` PASS (frozen), `comment-states` 0 findings, `gen.py` Sync+Folded + Release build ok | PASS |

**The G8 red is the host, named with its numbers.** The delta's median is +0.11 ms against the 0.3 ms bar
(one pair at +0.32, the row the record must not explain away as a win), the workload is identical to the
pops, and **the parent reads above the 7.00 ms absolute on all three of its runs too** (7.61 / 7.38 /
7.63). The cause is sampled, not guessed: a sibling session's
`./tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 1400` was running at
**111 % CPU** out of `/opt/data/the-st-wt/191-the-reading` when `ps -eo pcpu,args` was read at 00:47, and
`loadavg` was 1.02. This ticket adds no work to the boot path — `BusPhase` is read only by the
instrument — so the reading is `#195`'s situation again (the parent at 7.42–7.54 ms where it had read
6.63–6.71 when `#87` landed it). A quiet-host re-take is a question for the owner, not a re-roll.

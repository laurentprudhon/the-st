# `the-st` — `#88` the pins and the bus state machine — **closed**

**The ticket is done**: `M68000.Bus.cs` exists (the map's block, created out of `M68000.cs`), the access
class is one value, `S0`…`S7` are read off the cycle's two instants, and `check-bus` grades the class,
the byte lane and the state sequence. The after-record is
`docs/handoffs/the-st-88-after-the-pins-and-the-bus.md` — the commits, the parent-against-branch table,
the traps that were real, and the bar as it stands.

**Numbers** re-taken 2026-12-11 on `origin/main` `6743549` and on the ticket's own commits, Debug, from
the worktree root:

```
--corpus mame                    317,500 / 317,500, exact-clock 317,500 (100.0 %), T2 corrections 4,445
--corpus clk --dir tests/680x0/full  864,218 / 1,000,060, exact-clock 819,372 (81.9 %)   [parent identical]
decode-golden                    65,536 / 65,536
boot --frames 800                89804647… / 18dfb5fc…, desktop 786, 38 071.4 pops        [parent identical]
folds --frames 1400 colour       4c060260… / 59ceddae…, desktop 786   (EXPECT_DIGEST / EXPECT_STREAM)
folds --frames 1400 mono         b60344df… / b475e68b…, desktop 776   (EXPECT_MONO_DIGEST / EXPECT_MONO_STREAM)
cpu-surface                      0 divergences
comment-states --check           0 findings in 14 files
check-bus                        PASS, 24 assertions (17 before)
G8 (shape check, 3 pairs)        child median 7.65 ms vs parent 7.62 — delta +0.11 ms inside the bar;
                                 both sides over the 7.00 absolute, a sibling's harness at 111 % CPU
```

**The brief's own figures were stale on two rows and both were re-taken**: it quoted 863 265 for the CLK
column and `ab733cbd…` / `4b87d979…` for the boot pair, which were `4dae36f`'s. `main` moved (`#201` and
siblings), and the same commands read **864 218** and **`89804647…` / `18dfb5fc…`** on `6743549` before
this ticket's first commit. The parent comparison in the after-record is what says this ticket moved
neither.

## 1. What the tree hands you

| the block's clause (`design/cpu-silicon.md` §1) | where it is now |
|---|---|
| the eight states and the wait rule | `M68000.Bus.cs`: `BusState` (the eight names), `BusPhase` (at the machine's clock), `BusPhaseAt(tick)` (the bench's window) — one state per half-clock, `S5` the stretch |
| the strobes and the byte lane | `BeginCycle`'s `S1` records and `S2` `StrobesAsserted`; `Pins.UDS`/`LDS` off the control word's lane, `Pins.A1` the word's — there is no `A0` |
| the access class | `AccessClass` (`Instruction`/`Data`/`InterruptAcknowledge`/`None`), `BusAccess` (class × direction × size), `FunctionCode` |
| `DTACK`/`BERR` sampling | `EndCycle`'s one read of the answer's lane, named `S3–S5` in place |
| `FC0–FC2` from the class | `FunctionCode`, called at the one site that composes the control word |
| `IPL` sampling | **not this ticket's and unchanged**: `Pins.IPL0–2` read the `Wires.Ipl` net; the boundary samples it in `M68000.cs` |
| `Instruments.BusState` | `"S0"`…`"S7"` through `BusPhase`, `"S0"` when no cycle is in progress, composed on read (G8) |

Two facts about the display that the next session should not re-derive:

- **A live reader sees `S0`…`S5`.** The release record *is* the answer's record, so `S6`/`S7` exist only
  once the slave has answered; `Engine.MachineTime` visits instants, and a suspended cycle has few. The
  *sequence* is walked after the fact (`BusPhaseAt`), which is what `check-bus`'s row does.
- **`S1` and `S2` are one instant in this leaf** (the four records, then `StrobesAsserted`) and the
  display gives them that clock's two halves — the reading, documented at `BusPhaseAt`.

## 2. The residue that is not this ticket's

| residue | whose ticket |
|---|---|
| the quotation rule on every member outside the scripts — comments only, independent of this ticket | `#191` (its brief is `the-st-191-the-reading-on-every-member.md`, re-taken for this tree's 14-file count) |
| `AUH`/`AUL`: the 32-bit adder as two halves, and `AU` as the counter | `B2` in the campaign's route (`design/cpu-bottom-up.md`) |
| the peripherals' `/RESET` input — the map's next row after F, a different block | `#101`, when the campaign's route says so, not by proximity |
| `HALT`+`BERR` rerun mode and the double fault | `#93`'s documented gap (unchanged; `BERR` stays a fault the CPU reports) |
| the read-modify-write pairing as a state — the manual holds `AS` across the pair, this core issues two cycles | refused a member by ADR 0015 §1.1; it is the script's (`TAS`, the ALU's memory forms) |
| `E`/`VPA`/`VMA` having any logic | the owner's ruling: levels, nothing else, never a ticket |

## 3. The next sitting

`#191` (`the-st-191-the-reading-on-every-member.md`) is the comments-only alternative and lands any time;
its `comment-states.py --check` count is **14** files now (`#201` removed `M68000.Instructions.cs`, `#88`
added `M68000.Bus.cs`). `B2` is blocked on nothing this ticket held. The map's next block after F is M
(`#101`, and its brief is written: `the-st-101-the-reset-input.md`) and is taken when the campaign's route
names it — the bus now answers for it: `FC0–FC2` and the access class are the levels a `/RESET` decode
reads, and `Instruments.BusState` is the position a peripheral's input can be placed against.

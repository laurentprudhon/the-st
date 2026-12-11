# `the-st` — `#213` the FDC's reset input: `FDC_Reset(false)`'s content, and the entry point the tree lacks

**Written 2026-12-11 on `origin/main` `0bd14fe`, numbers re-taken there, Debug from the tree root.** `#101`
closed the reference's receiver list (`customreset`, `hatari src/cpu/hatari-glue.c:48`) and left three rows
without a receiver: the FDC and the disk DMA (this one), the IKBD (**#214**), and the blitter's `XRESET` — the
last is a `read` and needs a crop, not code. This ticket is the only one of the three that is a **build**: the
content is `documented` and the model has no entry point.

**The shape of the work is `#101`'s, one package over.** That ticket built the edge rule (the asserting edge
clears, the release clears nothing, a store inside the hold survives), the vocabulary (`Chip.WaitFor` takes five
event inputs) and the instrument's receiver section; this one copies the shape onto `Floppy` and `Disk`, and the
only new question is *whose* registers the instruction may clear when only one of the two packages has the pin.

## 0. The worktree, and the readings that make every number below valid

```bash
git -C /opt/data/the-st worktree add /opt/data/the-st-wt/213-the-fdcs-reset-input -b 213-the-fdcs-reset-input origin/main
cd /opt/data/the-st-wt/213-the-fdcs-reset-input
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh          # the vendor tree is fetched, not tracked
cp -a /opt/data/the-st/roms/. roms/
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
git log --oneline -1                       # 0bd14fe
dotnet build TheST.sln -c Debug && dotnet build TheST.sln -c Release
H=./tools/validation-harness/bin/Debug/net11.0/validation-harness
$H cpu-tests --corpus mame --dir tests/680x0/mame --quiet     # 317 500 / 317 500, exact-clock 317 500 (100.0 %)
$H decode-golden                                              # 65 536 / 65 536 words match
$H check-bus                                                  # bus PASS, 24 ok
$H check-reset                                                # reset PASS, 13 ok
$H check-fdc && $H check-disk && $H check-drive && $H check-write   # PASS (the rows this ticket must not move)
$H boot --frames 800 --out /tmp/base                          # digest 363fad88…, stream bc6bc2cc…, desktop 786
python3 scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs   # 0 findings in 14 file(s)
```

A stale binary reads an older `check-bus` count (17 where the tree reads 24) — build before the rows, and if a
row disagrees with this file, re-build before believing it.

## 1. What the tree hands you

| the ticket's clause | the tree today |
|---|---|
| the pin: the board's net reaches U301's `MR` (pin 13) — `design/board-inventory.md` §3.7 and §4.7's fan-out | no receiver: nothing in `Floppy` or `Disk` reads `Wires.Reset` |
| U300 (the DMA controller) has **no reset pin** — `research/dma-controller-implementation.md` §3.1 | and the reference resets its *transfer* state anyway, inside `FDC_Reset`, because Hatari's FDC module owns the transfer |
| `FDC_Reset(false)` (`src/fdc.c:1189`): CR 0, STR 0, SR 1 (type I), step direction 1, the command state null, the interrupt cleared, the index pulses lost, DMA status 1 and mode 0; **TR and DR are kept on a warm reset** | `Floppy` keeps `_register[4]` (`CommandRegister` 0, `TrackRegisterIndex` 1, `SectorRegisterIndex` 2, `DataRegister` 3) behind `Register(register, value, isWrite, instant)`, and reads of register 0 answer `CommandStatus(instant)` and *then* clear the interrupt — so "clear the interrupt" exists, but only as a status read's side effect |
| the command state | `_busy`, `_typeOneImage`, `_result`, `_aborted`, `_forceInterruptAt`, `_pending`/`_pendingAt`/`_pendingReady`, `_transferStart`/`_transferBytes`/`_transferOffset`/`_served`, `_writing`, `_readValidFrom`, `_selected`, `_density`, plus the counters `Commands`/`IgnoredCommands`/`UnsupportedCommands` (reported, never gated) |
| the DMA side: status 1 (no error), mode 0 | `Disk`: `_mode`, `_modeArmed`, `_sectorCount`, `_bytesInSector`, `_dmaError` (`Status(instant)` sets `StatusNoError` when it is false), `_lastWindow` |
| both packages run their own coroutine | `Floppy.Launch()` (`Floppy.cs:290`) and `Disk.Launch()` (`Disk.cs:205`) — **two chips, so two live wakes**, and the pin's receiver belongs to `Floppy` |
| `#101`'s vocabulary | `Chip.WaitFor(instant, wire1, seq1, …, wire5, seq5)`; the edge rule; `check-reset`'s receiver section; and the price rule: an extra wire on a hot wait is paid per wake (U400 measured **+1.32 ms a frame**) — `Floppy` wakes per command and per byte clock, not 38 002 times a frame, so this wire is cheap, and the gate still decides |
| the census row | `design/emulator-limitations.md` §5.1, `documented`; **#213** |

## 2. The asks, in the order to take them

**2.1 `Floppy.ResetRegisters()`** — the warm reset's content, in `#101`'s shape:
`_register[CommandRegister]` back to 0, the command state null (`_busy` false, `_pending*` cleared, `_transfer*`
0, `_aborted`/`_result` back to the type-I image), the interrupt cleared **without** a status read, the index
pulses dropped (`_forceInterruptAt`? — say which field the model's index pulse lives in, and whether it exists at
all), the step direction at 1. `_register[TrackRegisterIndex]`/`_register[DataRegister]` are **kept** — that is
the row that proves the reset is warm. Witness: three rows in `check-reset` (a command before the edge is gone;
TR and DR before it survive; a command inside the hold survives).

**2.2 the DMA side, and the authority question.** `FDC_Reset(false)` also writes the DMA's status and mode —
but U300 has no pin. Decide the reading and put it in §5.1's U300 row: either the transfer's state clears
because the reference's FDC module owns the transfer (**reference-only**, no wire), or it does not clear
because the pin cannot reach it (**silicon-only**, and the reference is wrong). The default this brief
recommends is *reference-only, modelled*: the machine's guest-visible behaviour after a `RESET` mid-transfer is
the reference's, and the row says which authority it follows. Witness: `check-disk` and `check-drive` unmoved;
one `check-reset` row if it lands, and the sentence in §5.1 that says it is the reference's and not the pin's.

**2.3 the subscription.** On `Floppy`'s own wait (the fifth input, as the MFP took it), with the drain at the
top of its loop. If 2.2 lands, the call into `Disk` is a seam like the MFP's `_scu.SetMfpInterrupt` — name it in
the code comment, because a chip writing another's register is a decision and not an accident. Witness: the
wake chains (`check-scu-trace`/`check-mfp-trace`) move by *at most* the edges the boot's one `RESET` makes, and
if either chain moves the bless commit quotes both the count and the scripted leg.

**2.4 the docs.** §5.1's FDC and U300 rows (state → `documented`, modelled, with the warm/cold distinction),
`the-st-101-the-reset-input.md`'s residue list (this ticket leaves it), and the after-record's row.

## 3. The bar to reproduce

- the seven cheap rows of §0, re-taken on the ticket's own tree before the first line of code;
- `scripts/cpu-shape-check.sh 0bd14fe` — corpus 317 500 on both columns; folds **`719611a3…` / `17fb76c0…`**
  (colour, desktop 786, 37 646.5 pops) and **`d24dd09b…` / `01d7c9de…`** (mono, desktop 776) — those are
  **#205's re-cut** (`b1f8530`, the owner's word), not `#101`'s; G8 inside `parent + 0.3 ms` and never above
  7.00 ms median; interface PASS;
- `boot --frames 800` on the parent: `363fad88…` / `bc6bc2cc…`, desktop 786. A moved pair is the ticket's
  **finding** before it is a bless: the boot executes `RESET` once at tick 1416 and EmuTOS probes the floppy
  early, so a clear that a later read sees is exactly the class of change this ticket exists to measure.

## 4. Traps

1. **One live wake per chip** (`#101`): a second coroutine beside `Run()` never fires — the resume stales the
   other subscription and the row just fails. Take the wire on the wait that already exists.
2. **`Floppy.Register(...)` takes the bus cycle's instant, never the chip's clock** (its own comment): a receiver
   that stamps `Clock` backdates the store, and the "write inside the hold survives" row then passes or fails by
   accident.
3. **The hold is a level, not an edge**: a command written inside the 496 ticks survives; only the asserting
   record clears. The instrument's rows are the check.
4. **The interrupt is cleared today only as a status read's side effect** (`ReadRegister` case 0): the reset must
   clear it directly, and a check row should read `Status` *twice* to show the difference.
5. **`FDC_Reset(true)` is not the instruction.** The cold variant clears TR/DR; `false` keeps them. A model that
   clears them anyway passes every row that does not write a track register.
6. **A subscription is paid per wake** — measure it even when it looks cheap: `scripts/cpu-shape-check.sh` is
   the only row that can say, and `#101`'s U400 attempt is the precedent for a wire that had to come out.
7. **The `.sym` and `roms/` are not in a fresh worktree** and every `boot` needs both; a run that fails with a
   missing TOS image is §0's `cp`, not a bug.

## 5. Reading list

`#213` (this ticket) and `#101` (the vocabulary, the instrument, the price rule); `design/emulator-limitations.md`
§5.1's FDC and U300 rows; `design/board-inventory.md` §3.7 (`MR` pin 13) and §4.7 (the fan-out);
`research/dma-controller-implementation.md` §3.1 (no reset pin); `hatari src/fdc.c:1189` (`FDC_Reset`) with
`src/cpu/hatari-glue.c:48` beside it; `src/TheST.Machine/Chips/Floppy.cs` (`Register`, `CommandStatus`,
`Accept`) and `Chips/Disk.cs` (`Status`, `_mode`); `tools/validation-harness/CheckReset.cs` (the shape to copy)
and `CheckFdc.cs`/`CheckDisk.cs` (the rows that must stay green); the closing brief
`the-st-101-the-reset-input.md` for what the machine now says at the edge.

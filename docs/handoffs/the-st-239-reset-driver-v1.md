# #239 — the host's reset: a driver that is not the CPU's instruction

**Readings in this file were taken on `12eb22e`** (the merge of #231, 2026-12-11, this WSL host, a fresh worktree,
Debug) **and re-read on `8e5147e`** (the merge of #214 and its bless — the IKBD is the pin's fourth receiver, so
`check-reset` reads 17 and the register's residue is three parts, not four). Read the sha from
`git log --oneline -1` rather than from this line: the brief lands in the commit after it. Already in the tree:
the whole host layer (#231 — `MachineHost`, the seam, `TheST.Host`, `ui/`) and `#101`'s `/RESET` net with its
four receivers.

**Next ticket: this one.** The parallel alternative is **#232** (the keyboard, the pointer and the ports — its
brief is `docs/handoffs/the-st-232-input-v1.md` and it needs no reset), then #233 (sound) and #234 (disks);
#235 (M1) is the owner's look. **The owner picks.**

## §0 — the one thing first

```bash
git -C /opt/data/the-st worktree add -b 239-reset /opt/data/the-st-wt-239 origin/main
cd /opt/data/the-st-wt-239
ln -s /opt/data/the-st/tests/680x0/mame tests/680x0/mame
ln -s /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                 # the vendor tree is fetched, not tracked
cp -a /opt/data/the-st/roms/. roms/               # the boot image is not in a fresh worktree

export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Debug -v q              # 0 errors (warnings are errors)
dotnet build TheST.sln -c Release -v q            # 0 errors (the gate runs the Release apphost)

H=tools/validation-harness/bin/Debug/net11.0/validation-harness
bash scripts/check-layers.sh                      # layers PASS — 16 ok
$H check-reset                                    # reset PASS — 17 ok
$H check-view                                     # view PASS — 90 ok   (must not move)
$H check-input-view                               # input-view PASS — 45 ok (must not move)
```

If the four numbers are not 16 / 17 / 90 / 45, stop: they are `8e5147e`'s and the tree in front of you is not it.

## §1 — what the tree hands you (`8e5147e`)

| the ticket's clause | the tree today |
|---|---|
| the wire | `Wires.Reset` (`src/TheST.Machine/Wires.cs:50`) — "the CPU's own drive, asserted for the 124 clocks a `RESET` instruction holds it … One record per edge … the power-on side is still the host's (the reset network is not a chip, `design/crossings.md`)" |
| its one writer | `M68000.ControlStores.cs:584` — `void DriveReset(bool asserted) => Write(Clock, Wires.Reset, 0x1, (ushort)(asserted ? 1 : 0))`, called twice from the instruction's script (`M68000.Scripts.cs:8223` `rset2`, `:8234` `rset5`); `Engine.Write` is `internal` and takes a `Chip` (`Engine.cs:470`) |
| the catalogue's own account | `design/crossings.md:144`: "**two drivers, one level; 1 = asserted** … 2 per `RESET` instruction, 1 per boot". The two are "the CPU (`RESET`'s `rset2`/`rset5`) and the reset network (power-on)". **The second is unimplemented**: a plain boot writes no record (`check-reset`: "both edges are the CPU's — the wire has one writer, and the power-on pull writes none", `CheckReset.cs:96`) |
| the hold | 124 clocks = **496 master ticks** (`CheckReset.cs:49` `HoldTicks`); `Pins.RESET` reads the level (`M68000.Pins.cs:244`) and the instruction's states wait 2 clocks each so a peripheral can be woken inside it |
| its receivers | four, all reading the **level** (`ValueAt`), never the record's carried value: Sound (`Sound.cs:474`, and `WaitFor(… Wires.Reset …)` at `:1337`), Timers and events (`TimersAndEvents.cs:261`, `WaitFor` at `:235`), the System Control Unit (`SystemControlUnit.cs:280`, `_resetLog`), and since #214 the IKBD (`Controllers.cs`, `_resetLog` and `ApplyReset()`, the fifth input of its own wait; the boot state is `BootRom`, shared with the `$80 $01` command). The CPU's own `RESET` pin reads it too, and **nothing in the CPU acts on it** — `ResetSequenceAsync` (`M68000.cs:1343`) is called once, from `Run()`'s first line (`:1477`) |
| the CPU's reset entry | `ResetSequenceAsync` exists and is the pin's sequence: `SR = $2700`, `SSP` from `$000000`, `PC` from `$000004`, then Cwik's two prefetch reads — six bus cycles, on the record stream like any other. It is a coroutine body, not a verb: the loop's only entry is `Run()`'s start |
| the shell's `reset` | `Commands.cs:73`: refuses when the machine is off, otherwise `_host.Restart(_image.Span)` and answers `{"reset":"restart"}`. `MachineHost.Restart` is `PowerOn` (`MachineHost.cs:124`): a new `Machine`, a cleared mailbox, the deadline at zero |
| the two-driver net's shape, already written | `BusGrant.WiredOr` (`BusGrant.cs:48-130`): declared drivers, one `bool` each, `Drive(Chip driver, long instant, bool asserted)`, a level, `Pullers`, and ADR 0007's conflict (two asserted writers on an exclusive net is *reported*, and **an undeclared driver id is a conflict that changes no level**). `/RESET` is exactly this shape — "two drivers, one level" |
| what a warm reset must keep | `Machine`'s `Ram` is created with the machine (`Machine.cs:40`), so a `Restart` is a **cold** start: RAM gone, machine time zero. A warm reset keeps RAM — that is the difference the page's button is asking for, and the register already expects the second kind: `Sound.Reset` is "the host's power-on path rather than a warm one" (`design/emulator-limitations.md:245`, P9), and "a warm reset that kept them is one line when this machine grows a second reset kind" |
| the register's residue | `design/emulator-limitations.md:164` (M3): per the reference's `customreset`, the receivers are the IKBD, the GLUE/Shifter, the PSG, the MFP and the FDC — **no** blitter, DMA controller or System Control Unit; "the MFP, the PSG and the Shifter are subscribed and move neither the boot's pair nor its two folds, the IKBD is subscribed since #214 (it moves the digest's bookkeeping and not the stream), and the FDC, the ACIA and the blitter are the residue, each with its own line" |
| the doc rows that are stale | `crossings.md:144`'s last clause, "no peripheral subscribes yet (`#101`)", is false since #101: four parts read the level. And `design/host-layer.md:140` cites "register row **M9**'s switch, `design/input-path.md` **§6**" — M9 is the addresses-0/4 row and §6 is the resolver; the citation is wrong and the sentence is #231's dated hedge that this ticket un-dates |

## §2 — the asks, in the order to take them, each with its witness

**2.1 The second driver's identity — settle it before writing a line.** `Record.Driver` is "the id of the chip that
drove it. **One driver per wire in the catalogue**" (`Record.cs:15`), and it is folded into `run.digest`. Three
candidates, in the order recommended:

  (a) **a `ResetNetwork : Chip` at id 9** — `Machine.ResetId` beside the ten-to-seventeen block (id 0 is the synthetic fixture's; 1–9 are free), no coroutine, added
      to the engine's chip list, its only method `Drive(long instant, bool asserted)` calling the wire's resolver.
      It is the model's honest carrier: `Engine.Write` and `WiredOr.Drive` both want a `Chip`, and a part with no
      behaviour is what the board's network is. The catalogue's row says "two drivers" and names it.
  (b) an id-only overload on `Engine`/`WiredOr` — the network stays outside the chip list and the record carries 9.
      Less code, but `Engine` gains a driver with no author, and every `Drive` caller keeps two shapes.
  (c) reuse `CpuId` — **refuse it**: the CPU is not driving, and `check-reset`'s row (b) becomes a lie.

*Witness*: a plain boot's fold unchanged — the pair `a61f107a…`/`17fb76c0…` and `pops_per_frame` 37 646.5 — because
a driver id that never fires can never reach the stream. If the pair moves without a reset in the run, (a) has
touched the initial level or the add order.

**2.2 The CPU's entry on the pin.** `Pins.RESET` is readable and inert. The 68000 samples it at a boundary; the
model can do the same: a `ResetRequested` flag the loop checks at the instruction boundary, running
`ResetSequenceAsync` there and continuing (never returning out of `Run()`), the flag cleared by the entry itself.
The entry must clear `_halted`/`_stopped`/`_busFaulted`/`_exception` — `ResetSequenceAsync` already does all five.
*Witness*: a `check-host-reset` row that asserts `SR == $2700`, `SSP`/`PC` equal to the two longs at `$000000`/`$000004`
right after the release, and that the first instruction fetched afterwards is the one at that `PC` — read through
`machine.Cpu.PC`/`SSP`, not inferred from the picture.

**2.3 The verb and the hold, at the machine's instants.** One machine verb (proposed `Machine.AssertReset(long
instant)` and its release, or one `ResetNetwork.Drive` the Emulator calls twice): assert now by appending the
record at `instant`, and **enqueue the release at `instant + 496`** (`Engine.Write` dates a future write into the
queue — `Engine.cs:481`), so the machine's time decides the hold and no host millisecond enters it. The CPU's
entry runs at the release (the pin's rising edge), as the board does.
*Witness*: the two new records are 496 ticks apart, the first carries the network's id, the second the same; and the
machine's `MachineTime` after a reset equals its own tick count, not the host's.

**2.4 The shell half.** `MachineHost.Reset()` (warm: keeps `_machine`, the deadline and its mailbox), `Commands.cs`'s
`reset` case calls it and answers `{"reset":"warm"}`, and `design/host-layer.md` §4's dated hedge is replaced by the
present tense — with its wrong citation fixed (`design/crossings.md`'s RESET row and the register's M3 row, not
`input-path.md` §6).
*Witness*: the page's reset button re-boots the picture to the GEM desktop **without the socket reopening** and the
status bar's frame count restarting at the machine's own origin; a `warm` answer on the wire.

**2.5 The rows.** `check-reset`'s row (b) splits in two — "a `RESET` instruction's edges carry `CpuId`" and "a host
reset's carry the network's id, and the two never mix" — and a new `check-host-reset` carries 2.2's, 2.3's and the
RAM row: a byte written to `Machine.Ram` before the assert is still there after the release (the warm/cold
distinction, and the one thing `Restart` cannot do).
*Witness*: `check-reset` 17 → 19+, `check-host-reset` green, and both in `scripts/validate.sh`'s reset step.

## §3 — the bar

- **A plain boot must not move**, and this is the ticket's sharpest witness: `boot --frames 1400` reads
  `a61f107a…` / `17fb76c0…` and desktop 786 **exactly** (the #214 bless), `pops_per_frame` 37 646.5 — the boundary check costs no
  pop, the second driver writes nothing unless the host asks, and the initial level is unchanged. Quote the pair;
  it is the one number that says a machine change stayed out of the machine's own path.
- `scripts/validate.sh` green with the new row; `check-reset` at its new count; `check-view` 90 and
  `check-input-view` 45 unmoved; `check-layers.sh` 16.
- A run that **does** reset moves `run.stream` from the release on — by design. Never compare a post-reset run to
  `EXPECT_*`; the reset's own rows are the witness, and the folds belong to runs without a reset.
- Release compiles with 0 errors, and the page's reset reaches the desktop with the same socket.

## §4 — traps

1. **`Engine.Write` wants a `Chip`, and an undeclared id on a `WiredOr` is a *conflict that changes no level***
   (`BusGrant.cs:116`). Whether the reset network is a `Chip`, an id-only overload or the CPU's id decides
   every call site — settle it in 2.1 and write it into the catalogue's row.
2. **`Record.Driver` is folded into the digest**, so a second driver id is a catalogue change: `crossings.md:144`
   already says "two drivers", so the work is to make the sentence true and to name the id, not to widen the model.
3. **The boundary check must cost nothing.** A pop added per instruction moves `pops_per_frame` and the pair; the
   check reads a flag the host sets, at the boundary that already exists (`Run()`'s loop head, `M68000.cs:1483`).
4. **`ResetSequenceAsync` reads through the bus** — `SSP` at `$000000` and `PC` at `$000004` are six cycles with
   `FC=6`, and they land on the record stream at the release instant. A warm reset therefore changes the stream
   from that instant on; the rows must read state (`SR`/`SSP`/`PC`) and the *new* records, never a digest.
5. **The hold is the machine's clock.** 496 master ticks = 124 clocks (`CheckReset.cs:49`); a host holding 1 ms of
   its own clock makes the machine's time depend on the shell — the one thing `check-host-loop` exists to prevent.
6. **Two pullers at once is a case, not a bug.** The guest executing `RESET` inside the host's hold is two declared
   drivers on one net: the resolver's law (ADR 0007) says report it. Decide whether `/RESET` is `_exclusive`, and
   assert the answer; the blitter's `BR`/`BGACK` pair are the two precedents (`BusGrant.cs:1-26`).
7. **Do not clear RAM.** A warm reset keeps it — that is what the page's button means, what TOS's own magic in RAM
   detects, and the only row that separates this verb from `Restart`.
8. **A reset inside a `Pause()` must not run.** The deadline is stopped, so a queued release would fire at a time
   the machine never reached: require `!IsPaused` (or run the machine to the release before pausing).
9. **`PowerOff` mid-hold** must leave nothing queued into a dead machine — the queue belongs to the `Engine`, and a
   new `Machine` has a new one; assert the old machine's log stops at the assert.

## §5 — reading list

- `docs/adr/0019-*` §1–§3 and `docs/adr/0007-*` (the resolver law: wired-OR, conflict reported, one driver per wire),
  `docs/adr/0004-*` (a wire's records and its drivers).
- `design/crossings.md:144` — the `RESET` row, its two drivers and its per-boot entry.
- `design/emulator-limitations.md` M3 (`:164`, the receivers and their residue) and M9 (`:170`, what addresses 0 and
  4 answer).
- `design/host-layer.md` §4 (the reset bullet, `:140-145`) and §6 (the page's command bar).
- `src/TheST.Machine/Wires.cs:50`, `BusGrant.cs:48-130`, `Engine.cs:470-500`, `Chip.cs:135`, `Record.cs:15`,
  `Machine.cs:19-60`, `Cpu/M68000.cs:1343` and `:1475`, `Cpu/M68000.Pins.cs:244`, `Cpu/M68000.ControlStores.cs:578-586`,
  `Cpu/M68000.Scripts.cs:8188-8240`.
- `tools/validation-harness/CheckReset.cs` (its own header states the two halves), `src/TheST.Emulator/Host/MachineHost.cs:124`,
  `src/TheST.Emulator/Seam/Commands.cs:73`.
- Issue `#101` (the net's landing) and `#92` (the 124-clock ruling).

## §6 — done, and what is not

**Done** is a host reset that asserts and releases the wire under its own declared driver, holds for 496 ticks at the
machine's own instants, re-enters the CPU at the vector on the release, keeps RAM, and reaches the desktop again on
the same socket — with the plain boot's pair, `pops_per_frame`, `check-view` and `check-input-view` all unmoved.

**Not here**: M3's residue — the FDC, the IKBD, the ACIA and the blitter as `/RESET` receivers (the register's own
lines, "each with its own line"); the blitter's `XRESET` crop; V2's debugger reset and step-by-step control; the
page's button styling; and the cold-start path, which is `PowerOn` and already works.

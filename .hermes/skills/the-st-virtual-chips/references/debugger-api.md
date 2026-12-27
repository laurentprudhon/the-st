# The debugger's live interfaces and the history audit (`the-st`)

The owner's design rule for machine/chip debug surfaces (design `analysis-toolchain.md` §3.1–§3.4, landed
in the `TheST.Machine` layer):

> the machine, all the chips, signals and buses each implement a public interface aimed for the debugger,
> exposing only what it needs; the debugger receives a reference to the machine object, but typed as this
> interface; the machine interface only exposes the chips interfaces, and so on.

## What that means in code

- **The machine implements `MachineView` itself.** `Machine.View` returns `this` typed as the interface; the
  engine holds that reference (`AttachView`) and passes it to each `BreakCondition`. There is no separate
  view object, no copy at a batch boundary, no snapshot. A `ReferenceEquals(view, machine)` row proves it.
- **Each part implements its own read-only interface over its live state**: `ICpuView` (M68000),
  `IScuView` + `IMemoryView` (SystemControlUnit), `IVideoView` (Video), `ITimersView`
  (TimersAndEvents), `ISoundView` (Sound), `IDiskView` + `IFloppyView` + `IDriveView`
  (Disk/Floppy/DiskDrive), `IControllersView` + `IAciaView` (Controllers/Acia6850), `IBlitterView`
  (Blitter), `IBusView` (BusGrant), `IWireLog` (ValueLog). One `*.Debug.cs` beside each chip holds the
  explicit members (the owner's ruling: debugger-only fields and methods on chip classes live in a
  partial `Chip.Debug.cs`); `Chip.Debug.cs` holds the base chip's `EngineIndex`, `Machine.Debug.cs` the
  machine's `ReadByte`/`ReadWord`; `MachineView.cs` and `ChipView.cs` hold the interfaces. The main
  `Chip.cs` keeps only `partial` on the class declaration — never put a debugger-only member there.
- **No setters, no `Sample(now)` record structs**: a member reads the chip's trait/field at the instant, so
  state cannot drift and a condition that reads nothing allocates nothing. Add a reflection row that every
  interface property is read-only and every part implements its interface.
- **The machine interface exposes only the parts' interfaces**, and each part exposes its sub-parts
  (`IDiskView.Fdc`, `IDiskView.Drive0/1`, `IControllersView.Keyboard/Midi`). `IMemoryView` is implemented by
  the SCU, whose `TranslateRam`/`CellOf` mapping is the one the bus already uses; `IWireLog` is `ValueLog`.
- **A pause boundary costs one null test** when no condition is set: `if (BreakWhen is { } c && c(t, new
  ChipRuns(_runs, _chips, _chips.Count), _view!))`. `ChipRuns` is a readonly struct over the engine's
  `long[]` (index by `Engine.Chips` order, not sparse chip ids); `BreakWhen` is one-shot (cleared by the
  firing run) and `Engine.RunUntil(condition, endInstant = long.MaxValue)` is the one-line wrapper.

## C# collisions when a live class implements its interface

- **A nested class and a member cannot share a name.** Adding `Engine.Resume()` when the queued-entry
  class was `Resume` is CS0102 — rename the internal entry class (`QueuedResume`), not the public verb the
  design names.
- **Explicit implementation when the public member differs in return type**: `Disk.Fdc` returns `Floppy`,
  `Controllers.Keyboard` returns `Acia6850`; write `IFloppyView IDiskView.Fdc => _fdc;` and
  `IAciaView IControllersView.Keyboard => Keyboard;` so the existing public surface is untouched.
- **An interface property cannot share a name with a static method**: `Video.PixelTicks(VideoMode)` already
  exists, so the interface property is `IVideoView.TicksPerPixel => PixelTicks(Mode)`.
- **Match existing public names where the types match** (`D0`–`D7`, `A0`–`A7`, `PC`, `SR`, `Mode`,
  `Palette(int)`, `Psg(int)`, `Backup`…) and use explicit members for the rest (`Ird`, `Ir`, `Irc`, `Cycle`,
  buffer counts, mode flags); interface names live in `ChipView.cs`.

## The history-coverage audit and `Channels.cs`

- Audit every interface member and every changing field of each part against the only three history
  mechanisms: a wire (`Wires.*` ring), a chip-internal channel (256-record ring, anchored with `Anchor`),
  or RAM cell history (`SetAt`/`Previous`/`PreviousSetAt`). Mark output-only fields (the Tube's painted face)
  as output; anything else uncovered is a finding, not an oversight.
- A field with no history gets a named channel registered in `Channels.cs` at the next free internal slot
  (`0x47+` after the existing 0x40–0x46). **Registering a channel appends no record, so the boot pair stays
  byte-identical**; writing anchors into it folds records and moves both folds, which needs the owner's
  bless. Record the new channels in the design doc's dated "as landed" block and the after-record, and state
  which writers are deferred.
- `MachineView.Wire(channel)` reads `Log(channel).ValueAt(Instant)`; `view.Log(channel)` is the ring as
  `IWireLog`. `CpuState.Cycle` reads the bus/answer wires at the chip's `Clock` (not `MachineTime`) — the
  same way `Pads.Current()` does, avoiding assertion 8 when the chip's clock is ahead of the drained instant.

## Debugger views and the BasePage/InstructionText traps

- **The debugger's five views sit in `TheST.Emulator.Debugger` over `MachineView`**: `CpuView`
  (registers, PC/SR, `InstructionAddress` — the instruction's own address — `NextInstruction` at it,
  stack), `MemoryView` (dump, search, cell history, base page,
  screen), `DiskView` (FDC/drive state, sector-read ledger, sector facts), `InputView` (ACIA bytes with
  reading PCs, vector installs), `VideoView` (palette latches, planar decode). `MachineDebugger` owns them
  and the observation loop: `RunTo(endInstant)` installs its own `BreakCondition`, drains the ledgers at
  each boundary and resumes, restoring the caller's `BreakWhen` in `finally`; `StopWhen` stops with
  `Engine.Paused` true so the caller can read live views, `Resume()` and run on. One row is
  `SectorReadRow(Instant, Track, Side, Sector, DmaAddress, Pc, Drive, Command, Multiple)`; the phase map
  groups consecutive rows by issuing PC and contiguous DMA range.
- **`MemoryView.BasePage` reads the GEMDOS PD offsets, not the field list's guessed order**:
  `p_lowtpa` 0, `p_hitpa` 4, `p_tbase` 8, `p_tlen` 12, `p_dbase` 16, `p_dlen` 20, `p_bbase` 24,
  `p_blen` 28, `p_xdta` 32, `p_parent` 36, `p_flags` 40, `p_env` 44. `p_xdta` starts at `p_cmdlin`
  (`base + $80`); a desktop OS base page has `p_tbase = _ui_start` (ROM) and `p_xdta` may later move to
  the desktop's own DTA, so compare the stable fields (lowtpa/hitpa/tbase) on live re-reads and keep the
  breakpoint snapshot for the dump. A base page witness breaks on `MemoryChanges(_run, 4)` and validates
  each candidate: a 32-bit write lands as two word writes, so the first pause can read a half-updated
  pointer.
- **`InstructionText`'s reader starts after the opcode word**: initialize its index to 1 and seed its
  word list with the opcode, or an immediate operand reads the opcode word back (`move.w #$3F3C,-(sp)`
  for `3F 3C 00 00`).

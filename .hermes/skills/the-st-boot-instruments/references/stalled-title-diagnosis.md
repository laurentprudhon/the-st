# A stalled or crashed title: the observer probe, and self-decrypting loaders

Depth for a title that boots to a picture and then stops (`--floppy`, never reaches the desktop, CPU
halted or spinning). The harness's `--ring` gives only the last forty instructions; the probe below
gives every instruction, register and memory word you ask for.

## 1. The probe: a scratch console program against `TheST.Machine`

`--probe-every` samples the frame boundary, which is fine for a boot milestone and useless for a
crash mid-frame. A twenty-line scratch project referencing `TheST.Machine` + `TheST.Emulator` is the
instrument:

```csharp
var machine = new Machine(Monitor.Colour);
machine.LoadRom(File.ReadAllBytes(romPath));
var img = DiskImageLoader.Open(floppyPath);
machine.Disk.Drive(0).Insert(img.Media, 0);
machine.Start();
for (int f = 1; f <= frames; f++)
{
    machine.Engine.Run(f * 641_024);            // Ticks.Frame = 313 lines × 2 048
    if (machine.Cpu.Emulator.Halted) { /* dump */ break; }
}
```

- **Build it Release.** A Release frame is ~9–10 ms (10 000 frames ≈ 95 s); Debug is several times
  slower. `Emulator.Observer` works in Release; `CycleObserver` / `ClockObserver` are `#if DEBUG` only.
- **`Emulator.Observer = (instant, opcode, pc) => …` is the instruction hook**: `pc` is the
  instruction's own address, `opcode` its first word, called at the instruction's start with `instant`
  in machine ticks. `Emulator.Instructions`, `.Exceptions`, `.InterruptsTaken`, `.Halted`,
  `.HaltReason` are readable in Release.
- **Keep a bounded ring, not a log**: enqueue one formatted line per instruction into a small queue
  and print it when `Halted` or when a chosen condition fires — millions of `Console.WriteLine` calls
  make the probe slower than the machine.
- **`Machine.PeekByte/PeekWord/PeekLong` read RAM only** (`Ram.MachineBytes[address & 0xFFFFF]`): an
  absolute address wraps into the RAM image, so a ROM byte or a boot vector read must come from
  `machine.Rom.Bytes` (`address - 0xE00000`). Vectors at `0x0..0x3FF` *are* RAM and read fine.
- **Never read `machine.Cpu.PC` as the instruction pointer.** It returns the address unit's output
  (`_au`): at the loop boundary it is the next prefetch address, but mid-instruction it is whatever
  operand or vector address the microcode is driving, so per-frame sampling prints plausible-looking
  low-RAM values that look like code addresses and are not. Every `pc` a probe quotes comes from the
  Observer callback (`pc` parameter), never from `Cpu.PC`. (Same for `Cpu.SR`/registers printed inside
  the callback: they are the state at the instruction's start, which is what you want.)
- For bus-level writes to one address range without a Debug build, checksum the watched range in the
  Observer each instruction and print the change with `lastPc`/`lastOp` — an Observer call fires at
  the *next* instruction, which may be an exception handler, so keep the previous instruction's pc
  and ignore writes made by the handler itself.

## 2. Reading a halt

- `HALTED at pc=… sp=ffffffee` is the 68000's **double bus fault** halt state: a fault occurred while
  the fault frame was being written (an invalid stack pointer). `Halted`'s `HaltReason` prints the
  `_au` and `_ssp` at the halt.
- **A 14-byte repeating pattern in low RAM is a group-0 exception frame storm, not code.** The
  68000 bus-error / address-error frame is seven words (instruction word's high bits | SSW, SR, PC
  long, access address long, a trailing word). A tight fault loop pushes the same frame over and over:
  the stack marches down through RAM and can overwrite the vector table itself (0x0–0x400), after
  which the next fault vectors into garbage and the CPU halts. Recognise the pattern by its 7-word
  period and do not decode it as instructions.
- Before anything else quote `exceptions` vs `interrupts` and `bus_faults` from `run.state`: in normal
  boots exceptions ≈ interrupts; thousands of exceptions above them (one per instruction is the trace
  bit, see below) or `bus_faults > 0` name the mechanism.
- Print the vector table (`PeekLong` 0x0..0x100) — a vector that points into ordinary-looking RAM data
  is usually the guest's own state or protection trick, not a corrupt table.

## 3. Trace-mode self-decrypting loaders (ST copy protection)

Some commercial ST titles run their loader with the **trace bit set** (SR `0xA700`/`0xA710`: T=1, S=1,
interrupt mask 7 or 1) so every instruction raises the trace exception (vector 9, offset `0x24`).
Signature to look for in a stalled/"hung" title:

- The trace handler XORs bytes around the saved PC. A real one read the exception vectors as key
  state — e.g. `MOVEA.L (0x000C).L,A0` / `MOVE.L (-4,A0),D0` / `ADD.L (0x0008).L,D0` / `EOR.L D0,(A0)+`
  / `EOR.L D0,(A0)`, then rewrote `(0x000C)` with the saved PC, checked the plaintext word against a
  magic (`CMPI.W #$CF47,(-4,A0)`, `JSR (A2)` on match) and returned with `RTE`. Its `027C FBFF`
  (`ANDI #$FBFF,SR`) drops the mask 7→3 so VBL/MFP interrupts execute inside the handler.
- **The bytes in RAM at the live PC are ciphertext.** Each trace exception re-encrypts the instruction
  just executed and decrypts the next 8 bytes at the saved PC, so a memory dump of the code region is
  meaningless without applying the handler's own XOR. The handler assumes the stock 68000 trace frame
  layout `[SR][PC hi][PC lo]` with SP at the SR (after its own `MOVEM.L D0/A0,-(A7)` the saved PC is the
  long at `10(A7)`); if the chain runs for thousands of exceptions before failing, the frame layout and
  trace semantics are right.
- A stage often generates the ciphertext stream with a small LCG (`MULU.W #imm,D0; ADDQ.L #1,D0;
  MOVE.W D0,(A0)+; DBF D1`). Check the arithmetic in Python (`x → x·k + 1 mod 2¹⁶`) against the
  observed D0 sequence.
- **Consistency test before blaming the CPU:** for each traced instruction the Observer's
  `(pc, opcode)` must equal the plaintext you get by applying the handler's algorithm to the
  ciphertext snapshot. If they match for thousands of instructions, trace exception entry, the saved
  PC and the XOR are working; what is left is state that differs from hardware (LCG seed, disk bytes,
  timer/VBL counts, flag bits) or a protection check that legitimately fails and branches into
  garbage. A faulting instruction that still decodes to a sane opcode (`MOVE.L (A3),(A0)`) with odd or
  invalid registers (`A3=0x00023C17`, `A0=0xD046D48C`) points at a wrong seed/branch, not at the
  decoder.
- What the probe gives you that `--ring` does not: the entry registers of the handler (`MOVEM` save
  area), the decryptor's loop parameters (seed D0, count D1, output range A0), and the exact instant
  the handler's key changes. Dump a short window of every instruction (handler and game code both)
  around the transition — a 400-entry ring and a filtered log like that is usually enough to see which
  instruction set the wrong register.

## 4. Disposition

A stalled commercial title whose trace is internally consistent but whose protection faults is a
**ticket with evidence**, not a guessed chip change: the halt frame, the frame number and instant, the
PC and vector words, the handler's disassembly, and the sentence that says what was ruled out (CPU
arithmetic vs guest state). Say in the ticket that the emulator's execution of the chain is consistent
so the next session does not re-derive the XOR; name the candidates left (seed source, fuzzy/protected
sector bytes, timer/VBL timing, flag semantics) and the reference to compare against (Hatari + pasti).

## 5. Reading the machine's own phase: raster line, timer B, and a halt that is a phase

- **Never derive a raster line from the frame counter.** A 50 Hz field is 313 lines × 2 048 ticks and
  one CPU clock is 4 ticks (`Ticks.Frame` = 641 024), but the harness/probe frame boundary (`f × 641 024`)
  is an arbitrary phase of the raster — in one title it sat at line 206, cycle 128 of every field. At
  any instant read `machine.SystemControlUnit.LineGeometryAt(instant)` → `(line, lineStart, lineTicks)`
  and `cycle = (instant - lineStart) / 4`; log it on the hit line beside
  `machine.Timers.TimerBExpiries`, `machine.Timers.DeCounts` and
  `machine.SystemControlUnit.DeRecords` (all public). One call-hit list then gives the exact line/cycle
  of every handler entry, its expiry rate per field, and whether a `DE` edge or expiry is lost or
  doubled.
- **`--call-lo/--call-hi/--call-from/--call-max/--ring` gives the caller, not just the hit.** A ring of
  3–4 entries reaches the `bsr`/`jsr` that called the routine; count the hits per frame to learn when a
  regime starts (one display-list loop was live only for the last ~80 fields while earlier fields drew
  by another path — no hits before that is not a bug).
- **Decode a stack dump two bytes at a time.** The 68000 interrupt frame is six bytes (SR word, long
  PC), so after any interrupt the stack is 2-mod-4 and a dump read as longs is half-swapped. Read words;
  an interrupt frame is `[SR][PC long]`, and a group-0 address-error frame (seven words) carries the
  faulting instruction word and the **fault address long** — search the crashed RAM dump for the fault
  address to find the frame, then read the words above it for the nested call chain (repeated
  `interpreter / loop-return / handler` triples are one interrupt's signature).
- **A crash inside a guest's own threaded VM can be a timing phase, not a model bug.** A guest that runs
  a bytecode VM (dispatch `jmp (a6)`, `rts` as EXIT) on the *CPU* stack, with an interrupt handler that
  runs the same VM routines, is re-entrancy-fragile: when main's `rts` pops the handler's return address,
  or the handler's run clobbers the VM's globals (a loop count word in low RAM, a next-record pointer),
  the crash lands inside the guest's own code as a clean address error. Where the guest's vectors 2–25
  all point at one `stop`/blank stub, an "intended halt" looks identical to a fault — the tell is the
  fault frame and fault address in the dump. Before changing the model or blaming the guest, run the
  same disks on the reference emulator (the `the-st-handoffs` skill's own `reference-emulator-oracle.md`
  reference); if the reference passes the frame where the guest faults,
  the model's timing phase is the suspect and the fix is machine-side.
- **A raw `.st` decode from a throwaway script can be half a disk.** An `.msa` is
  `tracks × sides × sectors × 512` (82×2×10 = 839 680 bytes); a 419 840-byte `.st` is single-sided and
  silently drops a side. Boot the store `.msa` directly (`boot --floppy` reads it) or re-decode both
  sides under a new name before trusting a raw image.

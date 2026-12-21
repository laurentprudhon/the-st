# Diagnosing a stuck `TheST.Host`: the dump recipe

A page that stops changing while the server process is alive has four different shapes, and the first
reading that separates them is whether the seam's **text** answers and whether its numbers move.

## The signature table

| you read | it means |
|---|---|
| `status` / `drive-views` answer, but `frames`, `instructions` and `machineTime` are **identical across two polls 4 s apart**, `power: "on"`, `paused: false` | the machine loop is stuck inside `MachineHost.Tick()` **holding `_gate`**: `_machine.Engine.Run(_deadline)` never returned. Every verb that takes the gate (`power off`, `reset`, `disk-insert`/`disk-eject`, `run-ticks`, `step-instruction`) blocks for ever — that is why the buttons "do nothing". Projections and `pause`/`resume` do not take the gate and still answer. |
| the same status answers but `frames` / `instructions` climb (with `cpu: running`) while the picture never changes | the guest is busy-waiting (a chip defect), not a stuck host — see the `--ring`/`--probe-every` note in SKILL.md. |
| the shell answers nothing at all and `frames` are 0 | the loop task died (unobserved exception) — the dead-loop bullet in SKILL.md; CPU is 0 there, not 100 %. |
| the loop ticks normally (`frames` climb, `LastFrameMs` a few ms, no thread on `_gate`) but `instructions` stops and the picture is frozen, and `reset` does nothing | the **CPU is halted** (`_halted=true`), not the host: `Run()` returned on a halt and the reset latch has no reader. See "When the loop ticks and the CPU is halted"; power off/on recovers the page. |
| the loop ticks, `frames` and `instructions` climb, the CPU is running (`_halted=false`, `_stopped=false`, `_busFaulted=false`) and the screen is blank/frozen | the **guest parked itself** — typically a `BRA.S *` in a low-RAM stub that first blanked the palette. Read `_sr`/`_at`/`_ird` and the guest RAM (section below): `$2700` + a low-RAM self-branch is a deliberate halt loop in software, not a CPU HALT and not the emulator. Reset recovers it when `$0000/$0004` still hold the boot vectors. |

Confirm the CPU side before dumping: `/proc/<pid>/stat`'s `utime+stime` grows by ~100 jiffies a second (one core on a
stuck engine loop; a dead loop wakes nothing). Do **not** parse `/proc/<pid>/task/<tid>/stat` by fixed column index:
`.NET` comm strings carry a space (`(.NET BGC)`, `.NET Server GC`) and shift every numeric field — split on the last
`)` first (`s[s.rfind(")")+2:].split()`), or a snapshot shows every thread at zero growth while the process grows.

## Take the dump (before killing anything)

The stack is the only evidence; a restart throws it away.

```bash
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
mkdir -p <scratch>/tools
dotnet tool install --tool-path <scratch>/tools dotnet-dump
<scratch>/tools/dotnet-dump collect -p <pid> -o <scratch>/live.dmp --type Heap    # Heap: the objects come with it (~350 MB)
<scratch>/tools/dotnet-dump analyze <scratch>/live.dmp -c "clrstack -all -a" -c "exit"
```

`--tool-path` into scratch, not a global tool dir — the harness's `DOTNET_ROOT` (`/opt/data/.dotnet`) has no `tools/`. The
collect pauses the process briefly; it is stuck anyway.

## What the analysis gives you

- `clrstack -all -a` lists every thread with its **managed object addresses** under `PARAMETERS` / `LOCALS`
  (`this (<CLR reg>) = 0x…`). The stuck thread is the one whose bottom frame is a chip's `<Run>d__N.MoveNext()`
  under `Engine.DrainInstant` ← `Engine.Run` ← `MachineHost.Tick` ← `Program+<MachineLoopAsync>.MoveNext`; the
  `PowerOff` / `Insert` stacks above it are the verbs sitting on `lock (_gate)`.
- `dumpobj <address>` prints **every field's value**, private included. That is how you read the engine's and the
  chip's latches: `Clock`, `MachineTime`, `_immCount`, `_datedChips`, `_minDateInstant`, a chip's `_rdySeq` / `_grantSeq` /
  `_busSeenSeq` / `_sreqSeq`, `_burstFifo`, `_soundAddress`.
- **Wire logs:** `Engine._wireLogs` is a `ValueLog?[]` indexed by `Channel.Id` — `dumparray <addr>` prints the
  elements; the ids are the `Make("…")` declaration order in `src/TheST.Machine/Wires.cs` (the first `Make` is id 1, and an
  always-null slot is a wire nobody has written). For each `ValueLog`, `dumpobj` gives `_head`, `_count`, `_mask` and
  `_records`; the newest record sits at `(head + count − 1) & mask`.
- **Struct rings:** `Record[]` is a value-type array. `dumparray` prints one interior pointer per element; the stride is
  the printed address spacing (`0x28` for `Record`), *not* the `Size` field (which includes header overhead). Read an
  element with `dumpvc <ElementMethodTable> <interior pointer>` — `Instant`, `Seq`, `Driver`, `Mask`, `Value` come out
  as numbers you can compare with the cursor you dumped from the chip.

## Turn the dump into a verdict

The engine's `WaitForAwaiter.IsCompleted` is

```
_instant <= _chip.Clock || Log(w1).HasRecordAfter(seq1) || Log(w2).HasRecordAfter(seq2) || …
```

and `HasRecordAfter(seq)` is true when **any** record in the ring bears a greater `Seq` — whatever its `Instant`. Compute
that OR from the dumped fields against the newest `Seq` in each wire's ring:

- if it is **true** while the stack is inside a chip's `MoveNext()` called from `DrainInstant`, the `await WaitFor(...)`
  completes synchronously: the coroutine loops `while (true)` on the stack at one instant, `Clock` never moves, the
  engine never returns. The cause is a wire in the wait whose cursor is stale — typically because the method that owns
  that cursor returns early when its enabling state is absent (a burst's `ConsumeGrantChain` returns on its first line
  when `_burstFifo is null`). The fix is the design's own subscription-guard rule: name the wire in the wait only while
  the state that can drive it is present, and advance the cursor when it is withdrawn.
- if every term is **false** and `wakeAt <= Clock`, the loop is spinning through its `while (due <= Clock)` drain instead
  (the SCU throws `"scu spin"` after 2 000 passes for exactly that); if every term is false and `wakeAt > Clock`, a
  single chip resume is looping inside its own body (a microcode loop) — read the PC/registers from the same dump.

## When the loop ticks and the CPU is halted

*(Historical shape: the three faults this section names have been fixed — a current shell's `Run()` waits on
`Wires.Reset` while halted and re-enters the reset vectors on release. If a dump shows them again, that shell
predates the fix; the field readings below remain the way to identify the state.)*

Read the object graph from the `clrstack -all -a` address of `MachineHost` (the `this` in `Tick`):
`MachineHost._machine` → `Machine` → `Cpu` (`M68000`), `Engine`, `SystemControlUnit`, `Timers`, then `dumpobj`
each. The host-side fields first: `MachineHost.FramesRun` / `TicksRun` / `LastFrameMs` / `instructionsAtTickStart`
and `Engine.MachineTime` — frames and time climbing with a small `LastFrameMs` and no thread waiting on `_gate`
says the loop is healthy and the fault is inside the machine.

- `_halted=true`, `_stopped=false`, `_resetPending=true`, host loop alive: `M68000.Run()` left its `while (!_halted)`
  and returned; `ResetNetwork.Release` calls `LatchResetPin()` which only sets `_resetPending`, so the host reset
  never reaches `ResetSequenceAsync` (the only thing that clears `_halted`) — reset cannot revive a halted CPU.
  Tell the owner: **power off → power on** in the page makes a fresh machine (the host needs no restart); only
  reset is dead.
- `_busFaulted=true` with `_acknowledge=Spurious` and `_faultAddress` in the `0xFFFFFFF0…0xFFFFFFFE` range (the
  interrupt-acknowledge CPU-space address `0xFFFFFFF0 | level << 1`; `0xFFFFFFFC` is level 6): the acknowledge cycle
  faulted (the SCU answers BERR for a stale level — no MFP source selected), the CPU folded it into spurious
  vector 24, but the bus-fault flag stayed true and `EnterExceptionAsync`'s post-frame `if (_busFaulted)` read it as
  a double fault and set `_halted`. A spurious interrupt is a recoverable vector on a 68000, never a halt.
- `_sr`, `_ssp`, `_frameFetchPc`, `_at`, `_au`, `_opcode` locate the instruction the guest was at — print the
  addresses and the opcode word in hex (`0x46FC` is `MOVE.W #imm,SR`).
- `SystemControlUnit._mfpLevel` / `_resolvedLevel` nonzero while `TimersAndEvents._pending`, `_enabled`,
  `_masked`, `_inService` are zero and `_irqAsserted=false`: a stale IPL is being driven with no source. A reset
  path that clears the MFP's `_irqAsserted` inside `ResetRegisters()` before calling `UpdateIrq()` makes
  `UpdateIrq` early-return on its first line and never call `_scu.SetMfpInterrupt(false, …)`; the stale level is
  what produces the next stale acknowledge.

## When no thread is in Tick: read the objects and the guest RAM from the heap

A healthy loop spends most of its 20 ms frame outside `Tick`, so `clrstack` may show no `MachineHost` at all while the
page is stopped. Find the graph from the heap instead of a stack local:

```
dumpheap -type MachineHost        # one address; dumpobj it -> _machine
# -> Machine: Cpu (M68000), Engine, Ram, SystemControlUnit, Timers
```

- `MachineHost` fields (`FramesRun`, `TicksRun`, `LastFrameMs`, `instructionsAtTickStart`, `IsPaused`) say whether the
  loop ticks; `Engine.MachineTime` and the counts say how far the guest got.
- On `M68000`, read `_halted`, `_stopped`, `_busFaulted`, `_resetPending`, `_sr`, `_at`, `_ird`/`_opcode`, `_au`,
  `_exception` (a `Nullable<ExceptionRequest>`: `dumpvc <MT> <addr>` shows `hasValue`; `0` means no pending request).
  `_at` is the address of the opcode word in `_ird` (`_au` is the address past it), so `_at`+`_ird` is the guest's
  current instruction. `_halted=false`, `_stopped=false`, `_sr=0x2700` and `_at` in low RAM with `_ird=0x60FE`
  (`BRA.S *`) is the guest spinning in supervisor mode with interrupts masked — not a CPU HALT.
- **Guest RAM is a managed `byte[]`** (`dumpobj` `Ram` -> `_bytes`). `dumparray` prints the elements' interior addresses,
  not their values, and `dumpmem` is not a SOS command; the byte data begins 16 bytes after the array object address
  (confirm from `dumparray -start 0 -length 8`: its element-0 address is the data address), so `db <data+offset>` (128
  bytes; no length argument) or `dq` reads it. Guest words are big-endian. Read `$0000/$0004` first (reset vectors), then
  the code at the failing PC and the palette/screen pointers it touches.
- **Identify the code**: a routine at RAM `$300` that is absent from the ROM is guest-loaded. Its `moveq #14,d0` /
  `move.w (a0)+,(a0)` loop over `$FF8240` folds every palette entry into entry 0 (**blank screen**), then `bra.s *`
  parks the CPU. Locate the source bytes in the mounted image: an `.msa` disk is a small header plus per-track raw
  (10×512) or `0xE0`-RLE-compressed tracks; decode it to a raw `.st` in scratch and search for the code bytes. Code
  at RAM `$300` matched the `braindamage_a.msa` boot track at disk offset `$200` (a boot sector / loader's own halt
  routine), so the guest deliberately took its blank-and-halt path — the report is "the demo stopped", not "the
  emulator hung".
- **Report what recovers it**: with the CPU merely looping, `Reset` is live; it works if `$0000/$0004` still hold
  the boot vectors (they do unless the guest overwrote them). Say whether the cause is guest-side and ask what the
  screen showed just before it went blank; the dump still holds RAM/PC if the guest-side cause needs tracing later.
- Delete the heap dump (~300 MB) once the field table and RAM reads are recorded; keep the field table in the issue. When the brief hands open questions on to a fresh session (a caller to find, a flicker to localise), move the dump and its decoded artifacts to a stable directory outside scratch (`/opt/data/cache/<slug>/` — scratch is pruned after a day) and cite that path in the brief; delete them only when no later session will read them.

## Re-creation and cleanup

- A harness `boot` runs frames back-to-back and takes a different wall-clock path than the paced shell; a probe Host on a
  second port (`--port 8081 --store <copy of the store>`) driven over `/seam` with a small `websockets` script
  (`hello` → `power off` → `disk-insert 0:<handle>` → `power on` → poll the `status` projection with a timeout) is the
  closest instrument. A probe that does not freeze does not refute the dump — the settled state is the evidence; the
  defect ticket asks for the deterministic harness row.
- A game that swaps disks mid-run cannot be reproduced by `boot --floppy`: it takes one image and has no swap
  verb. Drive a probe Host over the seam (`disk-eject` then `disk-insert`) or add a test-only mid-run swap
  instrument; record that gap as the ticket's first deliverable rather than reporting "not reproduced".
- Delete the dump (`~350 MB`) once its readings are recorded — or moved out of scratch when a brief keeps
  it alive for the next session; killing a host can print a `createdump` block from the runtime, not from the shell. File the defect ticket with the dump's field table and the suggested fix **before**
  restarting the owner's shell, and tell him the same guest path will wedge it again until the fix lands.

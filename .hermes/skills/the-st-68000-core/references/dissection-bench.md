# The dissection bench: a hand-mirrored world, kept in step by the build

`tools/cpu-dissection` prices the CPU's coroutine by replaying a boot's bus cycles into the real
`M68000` sources under four builds. It is **not** an emulator and it is not part of the machine; its
`Chip`/`Engine` are a hand-written miniature of the engine's, and every one of its failures so far has
been that miniature going stale against the real one.

| variant | what moves |
|---|---|
| A | the CPU's own sources, linked unchanged, suspending every bus cycle |
| B | the same sources, every awaited answer already on the stack (`Mode.Inline`) |
| C | `gen.py`'s `Sync/`: the same instruction set with no `async` at all |
| D | `gen.py`'s `Folded/`: the sources unchanged in their own namespace — a control that must equal A |

## When the bench breaks, it breaks in three layers at once

A coroutine or engine change reaches it as three separate breakages, and fixing the first is not the
ticket (`#172`: "two missing links" was 306 errors of 1 752). **Size the repair by the error census,
split per layer** — build the csproj, group the errors by where the file lives (`Gen/Sync` versus
`src/…/Cpu` versus the bench's own sources), and only then plan: the layers have different causes and
the biggest is usually the generator's.

1. **The link list.** `CpuDissection.csproj` sets `EnableDefaultCompileItems=false` and links by hand
   (`ValueLog.cs`, `Record.cs`, …). Anything the CPU's files reach for that lives *outside* `Cpu/`
   must be added there — `#168`'s `SimTask.cs` and `#162`'s `BusGrant.cs` are the current pair. The
   CPU's own directory is a glob, and must stay one (#84's row exists for a bench that linked a subset).
   A linked file whose field only the machine's engine writes (`ValueLog.Subscribers`) is one silenced
   warning (`NoWarn CS0649`, with the reason in the csproj) — prefer that to a stub, and do not link
   `ValueLog.Debug.cs` to quiet it: it is `#if DEBUG` and assigns nothing.
2. **The chip's contract.** The CPU's awaits are the seam: the bench's awaiters must implement
   `ISimAwaiter`, suspend on `ISimContinuation`, and offer exactly the shapes a CPU file calls
   (`WaitFor` one wire and four, `WaitUntil`, `Write`, `Clock`). Mirroring this is not cosmetic — a bench
   that suspends on an `Action` prices a coroutine the machine no longer runs, and variant A's number is
   then a historical artefact. Do **not** link the machine's `Chip.cs` instead: `Mode.Inline` lives in
   the awaiter's `IsCompleted`, and that is the experiment.
3. **The generator.** `gen.py` deletes `await` and the types (`SimTask<T>` → `T`, `SimTask` → `void`) and
   rewrites the two wait shapes to the bench's sync verbs (`WaitForSync`/`WaitUntilSync`) **before** the
   `await` deletion: a discarded awaiter never moves the clock, and the trace's assertion check then
   fails on the first cycle with no hint why.

## The rule that follows: a task may not be an expression

C# has no void-valued expression, and in C every method is void. So the code of record may not
`return` a task, `switch` over tasks, or choose one in a ternary — the generator's `void_returns` pass
rewrites `return E;` into `{ E; return; }` inside the methods it stripped, and nothing more. Write
`Claim(path); return Script(op);` (the dispatch's idiom since #172), a statement `switch`, and a block
body; an expression-shaped task is a generator bug the build catches, not a style choice.

`void_returns` runs **after** the types are stripped, so it keys on a 4-space `void` header and stops at
the next `    }` line. When a body survives unwrapped (`CS0127: a return keyword must not be followed by
an object expression`), the header it looked for was not the one the stripper wrote — fix the header
match, not the method.

## Verifying it

```bash
python3 tools/cpu-dissection/gen.py
cd tools/cpu-dissection && dotnet build CpuDissection.csproj -c Release     # 0 errors, 0 warnings
```

A clean build is the ticket's bar (`scripts/cpu-shape-check.sh`'s interface row runs exactly this). It
is **not** proof the bench works: `check` replays the trace and throws at the first cycle whose
asserted instant or answer differs, so it is the only witness for a ported chip or a changed
generator.

## The trace (`ST_DISSECT_DIR`)

`cycles.bin` (32 bytes a cycle) + `ipl.txt`, captured from a real boot, replayed forever. It is a
**workload, not a golden**: any change to the CPU's cycle stream makes a stale trace fail at the first
divergent instant, and the message names the cycle. Take one again with a rented instrument:

- `src/TheST.Machine/Cpu/DissectCapture.cs` — a static class writing `Trace.cs`'s own layout, gated on
  `ST_DISSECT`;
- one line in `M68000.BeginCycle` (the assertion), one in `EndCycle` (the answer), one in
  `Engine.Debug.cs`'s `AfterRecordAppended` (the IPL records — hence a **Debug** harness build);
- `ST_DISSECT=<dir> validation-harness boot --frames 120 --out <dir>/boot`, then `git checkout --` the
  two files and delete the class. 120 frames is 2 064 384 cycles, ~66 MB, and enough for a `check`.

**Do not put the capture in the scratch TMPDIR** if the session may outlive an hour: that tree is
pruned, and a `DirectoryNotFoundException` at `check` is what is left of it.

## A new root vocabulary file breaks the bench before the gate says so

`tools/cpu-dissection/CpuDissection.csproj` links the machine's root files **by hand** (`Channel`,
`Channels`, `Wires`, `Record`, `ValueLog`, `SimTask`, `BusGrant` — each with the reason it is there) and
globs only `Cpu/*.cs`. So a type added at `src/TheST.Machine/<Name>.cs` and named from any CPU source
compiles for the machine and not for the bench: `check-geometry`/`validate.sh` stay green while the shape
check's **interface** row reds with `CS0246` in `Gen/Sync` and `Gen/Folded` (gen.py copies the CPU files
it is given). Link the file in the same commit and re-run `python3 gen.py` — and prove it in the bench's
own directory (`dotnet build -c Release`), because the gate's row is the last one to run.

**And when a linked machine source implements a debugger view interface, the interface must be linked too
— but the view files are not linkable as they stand.** `M68000 : ICpuView`, `BusGrant : IBusView` and
`ValueLog : IWireLog` make the bench fail on the *interfaces* (`CS0246` for `ICpuView`, `IBusView`,
`IWireLog`, `CpuBusCycle`), not on a type the CPU calls: `ChipView.cs`'s video, disk and controllers views
name `Chips.*` types (`VideoMode`, `VideoRaster`, `DriveSnapshot`, `DriveView`, `TrackMap`, `StickMode`) and
`MachineView.cs` names `ChipRuns`, so linking either drags the chips in. Keep the chip-free view contracts
in a root file of their own (`CoreView.cs`: `ICpuView`, `CpuBusCycle`, `IBusView`, `IWireLog`) and link that
beside the CPU's glob, leaving `ChipView.cs` and `MachineView.cs` as the chip and machine surfaces. Linked
code that names constants of the real `Machine` class (`BusGrant`'s explicit `IBusView` members read
`Machine.ScuId`/`Machine.BlitterId`) needs the bench's `Chip.cs` to carry that stand-in (`ScuId = 11`,
`BlitterId = 17`): the build is the census, and the bench never reads the values. Prove the repair with
`gen.py` plus the bench's own Release build, never with the machine's solution build, which does not
compile the bench.

## Reading the numbers
The pre-`#168` table (A−B 421 ns a bus cycle, B−C 42.7) does **not** reproduce and is kept in
`tests/performance/FINDINGS.md` §15 as `#47`'s record of `29a849d`. On the ported bench (2026-12-06,
120-frame capture): A−B **104.5** ns/cycle, B−C **19.6**, A−C **124.2**, A−D inside the noise. Quote
§15's second half, and never a per-frame figure from the first.

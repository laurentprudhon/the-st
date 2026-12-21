## Pricing the continuations themselves (a study): the trace-replay bench (#47)

When a ticket asks "what does a suspension cost, and out of what", do not profile — **remove** the thing and
measure the difference, over the machine's own workload. `tools/cpu-dissection` is that bench and it is
committed; copy its shape rather than inventing one.

- **Capture the workload, then replay it.** A temporary `M68000.Cycle` hook (plus `Engine.AppendRecord` for
  the `IPL` timeline) dumps each bus cycle — address, size, flags, **control word**, data, asserted instant,
  answered instant, answer, `MD` — and a boot supplies it. The bench then replays the trace into the CPU's own
  sources, checking at **every** cycle that the same four lanes were asserted at the same instant, and ends
  when the trace does. That check is what makes "same work" a fact instead of a hope: all four variants
  replay to the same final `pc`/`sr`/`d0`/`a7`.
- **A replay must start at cycle 0.** The state at cycle n depends on 0..n−1; a window of a trace is a
  different machine, and the bench throws on the first mismatch. Cut a run by stopping earlier.
- **Capture the control word.** Without it the cycle's `FC` nibble and size bits cannot be verified and the
  self-check is half blind.
- **Variants: A real, B awaits-inline, C no async, D folded.** A/B are the linked `src/` sources with a
  runtime `Mode` flag in the awaiter (`IsCompleted => true`, and the device answers on that stack); C and D
  are **generated** from the same files by `gen.py` (`await` deleted; the bus helpers folded into one leaf).
  Never hand-edit a generated variant — regenerate, or it drifts from what it prices.
- **Everything in one process.** Host drift across processes is larger than the deltas; with all variants in
  one assembly and alternating passes, the deltas were 6/6 unanimous and the noise was ~2 %.
- **The denominator is bus cycles and instructions, never frames**: C never waits, so it executes a different
  number of frames a second.
- **The allocation bracket is the trap that produces a false 48 B.** `GC.GetAllocatedBytesForCurrentThread`
  read *inside* the awaiter sees only what the engine allocates: the state machine box and the continuation
  `Action` are allocated **before** `UnsafeOnCompleted`. Bracket from the *previous* suspension instead, and
  read the histogram, not the mean.
- **What a suspension really allocates (measured, .NET 11):** the machine's `Resume`/`Wake` **48 B**, a
  continuation `Action` **56 B**, a state machine box 40–128 B, and **one box per suspended frame** — 4–6 a
  resume on the CPU, because `Cycle`/`ReadWordAsync` are invoked once a bus cycle. `Run`'s box is once per
  chip; nothing else is. So "pool the `Resume`" reaches ~8 % of the allocation line.
- **The result this bought** (2026-11-15, laptop host, 300-frame boot trace, 5 564 478 cycles): a resume is
  ~420 ns and **84 % of a bus cycle's cost**; the state machine is 42.7 ns (8.5 %); the CPU's own work ~7 %;
  folding the bus *wrapper* frames is 80.3 ns a cycle (16 %, landed as #62 at 101 ns a cycle measured); a coroutine-free CPU
  would save 460 ns a cycle (~6.55 ms a frame, ~37 % of a then-18.07 ms frame) — the ceiling for the
  memory leaf. **75.7 % of suspensions are instruction fetches**, so the CPU's cost is a fetch chain's cost.
- **A landed variant can break the tool that generated it, and it breaks the same way every time: the
  generator mirrors a *type*, so a change to the coroutine type is a change to `gen.py`.** `strip_async`
  rewrote only `async ValueTask<T>`: a fold that left non-`async` forwarders stopped variant C inside
  `Gen/Sync/` (40 errors), and the move to the custom `SimTask` builder broke it far wider — 1 678 of 1 752
  errors were in `Gen/Sync/` (1 152 `CS4014` unawaited `SimTask`, 450 `CS0029`). Teach `strip_async` the new
  type in the *same slice* as the landing, regenerate, `dotnet build` the tool **and** run `check`, or variant
  C silently stops being a variant while the other three still build.
- **Census a broken bench in layers, in a scratch worktree, before editing anything.** The failures stack and
  the top one hides the rest, so probe in `git worktree add -f /opt/data/cache/scratch/<name> main` (the shared
  clone is a live session's tree) and re-census at every layer:
  1. **the link list** — `dotnet build tools/cpu-dissection/CpuDissection.csproj -c Release` reports `CS0246`
     for whatever moved to the project root (`SimTask.cs`, `BusGrant.cs`): add the links;
  2. **`Gen/`** — it is git-ignored, so a fresh worktree reports `CS0234 … TheST.Machine.Cpu.Sync` until
     `python3 tools/cpu-dissection/gen.py` runs;
  3. **the grouping** — `dotnet build … 2>&1 | grep 'error ' | sed 's/(.*//' | sort | uniq -c | sort -rn`
     (and the same over `error CSxxxx`). Errors confined to `Gen/Sync/` are the generator's; errors in the
     linked `src/` files are the bench's stub; a couple of `CS0649` is link-list noise.
  The stub is the seam that drifts, and it fails at the *CPU's* call sites, not its own: a bench `WaitFor`
  without the four-wire overload reads `CS1501`, and a `WaitForAwaiter` that does not implement `ISimAwaiter`
  reads `CS0315` in every `await` in `M68000.cs`. Fix the stub against the machine's `Chip.cs` surface — but
  keep its inline `IsCompleted` hook, because that hook *is* variant B; linking the machine's `Chip.cs` whole
  buys a green build and deletes the experiment.
- **The bench's red row grades the bench, not the machine.** `scripts/cpu-shape-check.sh`'s interface verdict
  is the only row that builds `tools/cpu-dissection`; it says nothing about the frame (G8) or the answer
  (corpus, folds). Read the four verdict lines, quote the three that grade the tree, and file the bench's
  repair separately — a session that "fixes" the bench to get a green shape check has changed the instrument,
  not the evidence.
- **A stale bench binary lies convincingly.** With the build failed, `dotnet bin/.../cpu-dissection.dll
  check` still printed `same_work yes` — it ran the previous build. Read the build's exit status, not the
  next command's output.
- **The landed fold reads *more* than the bench projected (1.44 vs 1.14 ms a frame).** An engine frame also
  carries a `Resume`, its queue entry, the wake-token check and the debug hooks, so removing a frame there
  saves more than in the bench's one-chip machine. Expect the pair to beat the projection in whichever
  direction the missing engine cost points; never assume the sign.
- **After a fold lands, its A − D row is spent** (A *is* D) and the bench keeps earning its keep only as a
  witness: `check` still replays the boot's 5 564 478 cycles to the same `pc`/`sr`/`d0`/`a7`, a per-cycle
  check of the real CPU against recorded wire traffic, independent of the digest. Run it and quote it.

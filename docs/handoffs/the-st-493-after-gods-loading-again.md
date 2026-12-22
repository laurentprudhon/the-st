# the-st — #493 after: Gods disk 1 — the FDC's published DRQ level falls on a cancel from inside a byte window

**Repo**: branch `493-gods-loading-again`, worktree `/opt/data/the-st-wt/493-gods-loading-again`;
code commit `a82ad7e1` on `73dc7ebd`, docs-only inbound (#498) merged as `6bfac83b` — sources
byte-identical to the graded commit (`git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` =
`19149aa69dc486e9f9ef7158e804e75cbf2bb9fc1591ed39cac471e1389775a3` on `6bfac83b` and on the docs
tip). `git status --short` empty. Ticket **#493** (regression of #417), owner's round-3 sitting
(#412). Owner's sentence, verbatim: *"the Gods disk 1 still doesn't execute until it asks for disk
2 : it stays stuck on a "Loading game" screen, then reset doesn't work"*.

## 1. Root cause and what landed

One mechanism in the WD1772 model, exposed by the faster bus timing of #452/#467; the answer rule
itself is correct.

- `Floppy.CancelTransfer` (#417) withdrew the published DRQ level only when `DataRequest(at)` was
  true. `DataRequest` is the **byte handshake** ("is a byte waiting to be taken":
  `TransferIndex(now) > _served`), and it reads false in the gap after a block was taken and before
  the next byte is due. The wire, however, is a **level** over the data field (one
  `Request(true, dataStart)`, one `Request(false, dataEnd)`).
- Gods' loader aborts its Read Track ($E0 at `$021c8e`, `$D0` Force Interrupt at `$021cca`) when its
  DMA-address poll (`$021c98`, comparing `$FF8609/0B/0D` with `A1 = $45760`) reaches its target. At
  the CPU's own clock (#452/#467) the `$D0` write lands **328 ticks after a 16-byte block was
  served**, inside the byte window: `DataRequest(at)` is false, so `CancelTransfer` never wrote the
  falling record. The Disk's `Serve()` coroutine (which, unlike `Supply()`, does not re-check the
  transfer per block) woke only on `flushAt` timestamps, kept running its 395-block loop, and
  drained the dead Read Track's remaining **2 914 words (5 828 B) of `$0505`** (the data register's
  stale byte) into `$4576e..$46e2c` at bus speed — over the stage the trace handler was about to
  decrypt. At `$0457a2` the handler decrypted `2092` instead of `4def`, the CPU ran through the
  `$0505` fill and faulted into HALT at frame 9 971 (`pc=046e38`). The old, slower timing (#417's
  pass on `f06be866`) landed `$D0` where `DataRequest` was true, so the level did fall (#417 was a
  real fix, incompletely guarded).

Landed in `a82ad7e1` (the one code commit):

| file | change |
|---|---|
| `src/TheST.Machine/Chips/Floppy.cs` | `_requestEnd` tracks the published level's falling instant beside each of the four `Request(true)` publish sites; `RequestPublished(at)` states the level's span (`transfer live && _transferStart <= at < _requestEnd`); `CancelTransfer` and `ApplyReset` (the same guard) withdraw the request on that predicate, never on `DataRequest` |
| `tools/validation-harness/CheckFdc.cs` | `#493` rows (3 assertions): a `SignalRecorder` on the `IFdcSignals` seam, a byte taken at its own instant so the handshake is idle in the gap, then `$D0` inside the gap must drop the level |

## 2. Witnesses before / after

| witness | base (`73dc7ebd`) | branch (`a82ad7e1` / `6bfac83b`) |
|---|---|---|
| `check-fdc` | **82 ok, 1 FAIL** — "Force Interrupt drops the request level from inside a byte window", level at the abort instant True, 2 requests | **83 ok** (80 + 3 `#493` rows), PASS |
| replay `boot --frames 15000 --floppy store/b5a61f03c83e504c.stx` (Release) | `probes.log`: `frame 9971 HALTED halted at pc=046e38 sp=ffffffee`; `frames_run=9971`, `bus_faults=29`, `disk_commands=927`, `disk_dropouts=0` | `frames_run=15000`, `cpu_state=running`, `bus_faults=16`, `disk_commands=1034`, `disk_dropouts=0`, `pc=0072c6`; frame-out is the **"PLEASE INSERT DISK 2"** prompt (`/opt/data/cache/scratch-493/godsfix.png`) |
| instrumented FDC/DMA log (scratch worktree) | on base timing: after `$D0` at tick 6 369 624 432 **2 914 further words** (`$0505`) written `$4576e..$46e2c` over 74 376 ticks | same model with `f06be866`'s `AckStrobe`: `$D0` lands where `DataRequest` is true, **0 extra words**; disk data identical in both (Read Track 232 words; Read Sector 5 256 zero words; Read Sector 6 256 words `"Rob Northen Comp…"`) |
| decrypted stage at `$0457a2` | `2092` (garbage; `$4579e..$46e31` = `0505` fill at frame 9966) | `4def` (the real epilogue; `$4579e..` intact as on the pre-#452 tree) |
| folds (Debug `boot --frames 1400`) | colour `90dd15a9… / d9c67e7d…`, desktop 1 121, 68 221.3 pops; mono `f51dbedf… / fd8dcfd0…`, desktop 891 | **unchanged on both tubes** — no bless owed; `check-scu-trace` and `check-mfp-trace` PASS (wake chains unmoved) |

**The sharpest proof** is the two runs of the same model: the only difference between the passing
and failing tree is `AckStrobe`, the disk data delivered is byte-identical, and the difference in
memory is the post-cancel drain (0 vs 2 914 words) — the guard, not the machine's timing.

## 3. Found beside the ticket

- **The same guard lived in `ApplyReset`** (`Floppy.ApplyReset` withdrew DRQ with `DataRequest`): a
  `/RESET` edge inside the byte gap would leave the level up and the dead transfer draining as well.
  Fixed in the same commit (`RequestPublished`), no separate row.
- **The reset symptom** (*"then reset doesn't work"*) does **not survive the halt's fix**: the machine
  no longer halts (no stuck state to reset from), and #440 already made `/RESET` revive a halted
  68000 (`check-reset` 25 ok, `check-host-reset` 23 ok — its `TheHaltedPart` row is that witness).
  No separate reset ticket filed; nothing was measured that reset gets wrong on a live machine.
- **The brief's bisect** ("the answer rule broke it") is half right: #452/#467 are correct; the
  defect they exposed was #417's `DataRequest` guard in the cancel. The brief's suspicion of a
  timing-sensitive loader was right in kind — the loader's `$D0` write moved into a different
  byte-clock phase, not its key material.

## 4. Traps that were real

1. **`DataRequest` is the byte handshake, not the DRQ level.** A cancel keyed on it drops the
   published level only when a byte happens to be waiting; in the ~1 024-tick gap after a block the
   level stays asserted and the Disk serves the dead transfer to the end (395 blocks for a Read
   Track, at bus speed), filling the buffer with `_register[DataRegister]`.
2. **`Serve()` has no per-block transfer re-check** (unlike `Supply()`). The level's falling record
   is the only stop; a fix that only sends the request false late still leaves blocks — the release
   must be dated at the cancel instant.
3. **A cross-tree trace diff must collapse timing-loop iterations and interrupt blocks.** The trace
   handler (`021d20`) runs inside VBL-served gaps (`01e8fc`), and the loader's delay loops (dbra at
   `045594`, `021cb6/ba/bc`) iterate at CPU speed: naive stream diffs report a "divergence" at the
   first loop. The decisive instrument was the per-PC opcode history (first differing instruction
   `$0457a2`), plus the instrumented burst log.
4. **Frame-boundary RAM dumps are not comparable across trees mid-loader**: the game's delay loop is
   instruction-counted, so the loader stage starts at frame 9 934 (new timing) vs 10 187 (old) — 254
   frames apart. Compare after aligning on the stage, or on the instrumented events.
5. **The `#417` loader abort is a single `$D0` a few instructions after the poll exits**: the poll's
   `cmpa` against `A1` sees the DMA counter at burst granularity; nothing in the loader is sensitive
   to the exact phase, only the model's release was.

## 5. The bar, stamped

- **Shape check** on `6bfac83b` (clean tree; parent `73dc7ebd`; `runs/20261222T012316Z/shape`):
  corpus **317 500 / 317 500 state and exact-clock, 127 files — PASS**; colour fold `90dd15a9… /
  d9c67e7d…`, desktop 1 121, 68 221.3 pops — PASS; mono fold `f51dbedf… / fd8dcfd0…`, desktop 891 —
  PASS; G8 **PASS** (parent 11.77 / 10.84 / 11.22 vs child 11.45 / 11.28 / 11.05 ms, deltas +0.21 /
  +0.20 / −0.23, median **+0.20 ms**, desktop 10.18 / 9.73 / 10.02 vs 10.39 / 9.93 / 9.79, 278 frames
  a side, pops 68 221.3 both); interface PASS (cpu-surface frozen, comment-states 0, gen.py
  Sync+Folded Release build ok).
- **`scripts/validate.sh`** on `6bfac83b` (clean tree; stamp `runs/20261222T013141Z`): **PASS —
  3 630 `   ok` rows, 0 FAIL**; G8 10.69 ms of 20.03 (budget 11.50, 9.50 on the desktop), n 1399,
  68 221.3 pops a frame.
- Quick readings on the tip: `check-probe 42`, `check-trace-diff 18`, `check-fdc 83`,
  `check-phases 14`, `check-bus 24`, `check-reset 25`, `check-host-reset 23`.
- The machine diff: `git diff --stat 73dc7ebd a82ad7e1 -- src/TheST.Machine` touches only
  `Chips/Floppy.cs`.

## 6. Closing state and next

- #493 landed (code `a82ad7e1`, docs this commit); **no bless owed** (folds unmoved both tubes).
- Next tickets: **#492** (`docs/handoffs/the-st-492-braindamage-after-3d.md`, already on `main`)
  and the sibling **#494** (PR #502, in flight); **#501** is #494's residue.

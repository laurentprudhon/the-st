# Boot-failure triage: an image that reads then fails to load

Use when a real disk image reads sectors and then black-screens, hangs, panics, or never reaches the
next stage. Work in a worktree off the current branch (the main checkout is shared); keep a scratch
dir for probes, dumps and runs.

## Reproduce and observe with the harness

```bash
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 TMPDIR=/opt/data/cache/scratch-<task>
dotnet build tools/validation-harness -c Release
H=tools/validation-harness/bin/Release/net11.0/validation-harness.dll
dotnet $H boot --floppy <image.stx> --frames 1200 --probe-every 100 \
  --ring --peek 000020:20 --frame-out "$TMPDIR/frame.ppm" --out "$TMPDIR/run"
```

- `boot --floppy` exits 2 when the desktop was never reached; that is the symptom, not an error. Read
  the summary and `probes.log`, not the exit code alone.
- `--frame-out` writes a PPM; convert it to PNG and inspect the picture. A black frame plus a tight PC
  loop means the CPU is stuck polling, not that the machine is off.
- `--ring` records the last instructions (opcode + `sr` + `a7` when enabled); `--peek addr:count`
  returns machine memory at the end. Use frame sweeps (`--frames` around the transition) to find the
  first bad frame and compare `pc`, `panic_lives`/`panic_enum`, `sr`, `frclock`, and `disk_*` counts.
- Probe fields that tell the story: frozen `frclock` with `sr` interrupt mask high = a poll loop with
  interrupts masked; `disk_commands`/`disk_fdc_track`/`disk_drive_track` show how far the loader got;
  `sr` bit 15 (T) and `panic_enum=9` mean the game's own trace decoder is active, not automatically a
  CPU-core bug.

## Disassemble runtime bytes, not the file

Loaders decrypt and rewrite themselves. Dump with `--peek` (or capture RAM), then disassemble the
bytes with capstone (`CS_ARCH_M68K`, `CS_MODE_M68K_000`) in the scratch dir:

```python
import sys; sys.path.insert(0, '<scratch>/pylib')
from capstone import *
md = Cs(CS_ARCH_M68K, CS_MODE_M68K_000)
for i in md.disasm(buf, base):
    print(f'{i.address:06x}: {i.bytes.hex():12} {i.mnemonic:8} {i.op_str}')
```

Map the failing instruction to its wait condition (a byte polling a hardware register, a DBRA timeout,
a disk/status bit) before touching the core. If the loop waits for a value, ask what writes/returns
that value on every line/instruction and verify the whole path.

## Read-only registers and switch fall-through

In System Control Unit `AccessShifterOrDma`, a read address that is declared in `HasReadNet`/`HeldAt`
but missing from the byte-access `switch` falls through to the catch-all `data = NoReadImage` (`0xFF`).
The video counter pair `$FF8207`/`$FF8209` is read-only and answers the running `_videoAddress`
middle/low bytes; it belongs in the same case group as `$FF8201/$FF8203/$FF8205` (writes are no-ops
via `WriteRegister`). Any demo/game raster-split polling `$FF8207` will spin forever otherwise.
Check the pair together: `HasReadNet`/`HeldAt` says what a read should return, the switch says whether
the bus reaches it.

Audit the whole net list, not only the failing address: enumerate every `HasReadNet`/`HasWriteNet`
address (SCU block plus the sound page), drive each through a scripted `BusBench` — RUN/WRITE/RUN and
assert the answer — and assert the write nets that are read-only change nothing. A `HasReadNet` address
absent from the byte switch falls to the idle image exactly like the missing pair. Also verify the
address **roles** against the real machine, the task's reference emulator and the shipped OS source:
the same sheet can be decoded with two byte registers swapped (e.g. base low vs counter high on the
STE: base `$FF8201/03/0D`, counter `$FF8205/07/09`) while the boot still works because both values have
a zero low byte; witness rows that write the wrong mapped address hide the wrong role.

## STX timing is a real input, not only provenance

`.stx` track descriptors carry per-sector `ReadTime` in µs (and fuzzy/ID flags). The FDC read model
must use the declared time where the oracle does:

- Before trusting a design note that says an oracle ignores a field, read the vendored emulator source
  itself. Both vendored oracles apply whole-sector `ReadTime`: Steem SSE sets `SectorTiming` in
  `steem/disk_stx.cpp:124-125` and uses it in `steem/fdc.cpp:1468`; Hatari applies it — and the
  revision-2 per-16-byte table — per data byte in `floppies/stx.c:1645-1684` (`Timing = timing * 32 +
  28`, interpolated per byte). Steem ignores only the revision-2 table. A stale note saying Hatari
  ignores the field hides boot failures.
- If a title's copy protection times two sectors and checks their duration difference, ignoring
  `ReadTime` makes every retry fail until the loader crashes or hangs; applying it fixes the check.
- Honour the declared ticks for the data bytes while keeping CRC/completion cadence: update
  `DataByteInstant` (forward mapping), `TransferIndex` (exact inverse), DRQ fall and command end
  together, and store the value on the Data block (matched by data-mark offset, not file offset).
- Carry the declared time on the Data block matched by its descriptor `bitPosition`, so duplicate sector
  IDs do not collide; a sector write resets only the written sector's declared time (the media write
  path must carry `ReadTicks` for untouched blocks and clear it for written blocks).
- Changing a recorded design ruling (e.g. "record it, do not apply it") needs an owner decision and a
  timing witness; file the ticket with the oracle evidence and leave the ruling change explicit.

## Interface plumbing pitfall

When adding a method to `IDiskDrive` with a default interface implementation, search every implementer
and forwarding wrapper (`Disk.cs` `DriveBank`, synthetic drives). A forwarding wrapper that does not
forward the new method silently calls the default (`0`), even though the concrete `DiskDrive` method
works. Instrument with the actual values before concluding a timing/geometry bug is in the drive:
print the call's inputs and returned ticks at the wrapper boundary.

## File the ticket with evidence

Extract `GH_TOKEN` from the repo origin URL, create with `gh issue create --label bug`, and **use the
number GitHub returns** in cross-references (the next number may already be consumed by another
session). Put symptom, measured root cause, oracle/source evidence, prototype branch/commit and an
explicit "Decision for the owner" when a ruled design point must move; end with testable "Done when"
acceptance criteria. Keep the prototype in a worktree branch so the ticket can cite it.

# #493 — Gods disk 1 — CLOSED: the FDC's published DRQ level falls on a cancel from inside a byte window

> **Closing state written 2026-12-22 on branch `493-gods-loading-again`, code commit `a82ad7e1` on
> `73dc7ebd` (docs-only #498 merged as `6bfac83b`)** — numbers taken on the graded sources, docs
> tip byte-identical: `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` =
> `19149aa69dc486e9f9ef7158e804e75cbf2bb9fc1591ed39cac471e1389775a3`. Ticket #493 is executed; the
> owner's sentence, verbatim: *"the Gods disk 1 still doesn't execute until it asks for disk 2 : it
> stays stuck on a "Loading game" screen, then reset doesn't work"*. The record is
> `docs/handoffs/the-st-493-after-gods-loading-again.md`.

## What the tree hands you (taken on `a82ad7e1` / `6bfac83b`, 2026-12-22)

| fact | value |
|---|---|
| the fix | `Floppy._requestEnd` + `RequestPublished(at)` (`src/TheST.Machine/Chips/Floppy.cs`): the published DRQ level spans `[_transferStart, _requestEnd)`, set beside each of the four `Request(true)` publish sites; `CancelTransfer` and `ApplyReset` withdraw the request on that predicate, not on `DataRequest(at)` (the byte handshake, false in the gap after a block) — a cancel landing in that gap had left the level up and the Disk served the dead Read Track's remaining blocks into the loader's buffer |
| unit witness | `check-fdc` **83 ok** (80 + 3 `#493` rows on a `SignalRecorder` seam; 82 ok + 1 FAIL without the fix) |
| replay witness | `boot --frames 15000 --floppy store/b5a61f03c83e504c.stx` (Release): `frames_run=15000`, `cpu_state=running`, `bus_faults=16`, `disk_commands=1034`, `pc=0072c6`; frame-out the **"PLEASE INSERT DISK 2"** prompt (base: HALTED frame 9 971, `pc=046e38`, `bus_faults=29`, `disk_commands=927`) |
| instrumented witness | base timing: after `$D0` at tick 6 369 624 432 the dead Read Track wrote 2 914 more words (`$0505`) into `$4576e..$46e2c`; `f06be866`'s `AckStrobe`: 0 extra words, same disk bytes (232 / 256 / 256 words) |
| gate | shape check on `6bfac83b` (`runs/20261222T012316Z/shape`, parent `73dc7ebd`): corpus 317 500 / 317 500 both columns, folds colour `90dd15a9… / d9c67e7d…` desktop 1 121 and mono `f51dbedf… / fd8dcfd0…` desktop 891 **unmoved**, G8 PASS (median +0.20 ms), interface PASS. `validate.sh` stamp `runs/20261222T013141Z`: **PASS — 3 630 ok, 0 FAIL** (G8 10.69 ms of 20.03, budget 11.50). **No bless owed** |
| reset symptom | does not survive: #440 revives a halted 68000 (`check-reset` 25, `check-host-reset` 23); the halt is gone, so no reset defect was measured |

## Residue that is not this ticket's

- **#492** braindamage after the 3D part (`the-st-492-braindamage-after-3d.md` on `main`).
- **#494** Xenon II disk 2 (sibling PR #502, in flight) and its residue **#501**.

## Next

- Take **#492**; the loader chain's disks now pass on both tube timings (folds unmoved by this
  landing: the change only affects a cancel landing in the byte gap, which the boot does not hit).

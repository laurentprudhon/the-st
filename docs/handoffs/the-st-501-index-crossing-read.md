# #501 — CLOSED: Floppy read of an index-crossing STX sector starts its data on the ID's own revolution

> **Closing state written 2026-12-22; merged as `df9abb78` on `main`** (branch `501-index-crossing-read`:
> `480d365e` fix + `1342e4d8` record/brief; PR #515). The merge's first parent `19734c74` carries the
> #492 ball-section fix and #505 docs; this ticket's three paths are byte-identical between `480d365e`
> and `df9abb78`, the merged tree re-read `check-stx` 69 ok and `check-write` 71 ok, and
> `boot --frames 1400` on the merge equals the inbound tip alone: colour `90dd15a9… / d9c67e7d…`,
> desktop 1 121, 68 221.3 pops. Ticket #501 is closed; the graded numbers were taken on `480d365e`
> (sources sha256 `c0fbefc9…`); the record is `docs/handoffs/the-st-501-after-index-crossing-read.md`.
>
> **Next tickets**: the owner asked on 2026-12-22 for briefs for **#490** (`the-st-490-input-inject.md`),
> **#485–#487** (`the-st-485-487-asset-decoders.md`), **#479** (`the-st-479-depack.md`) and
> **#450/#451** (`the-st-450-451-sound-records.md`); **#492**'s remaining sections are with its own
> session (`the-st-492-after-the-frame-base.md`).

## What the tree hands you (taken on `480d365e`, 2026-12-22)

| fact | value |
|---|---|
| the fix | `Floppy.Search` (`src/TheST.Machine/Chips/Floppy.cs`): `markGap = (dam − offset + length) % length`, `dataStart = ByteInstant(head + step + markGap + 1, at)`; the rule is in `Search`'s doc comment. `NextByteInstant` untouched (four other callers) |
| the scope, corrected | the early start was never index-crossing-only: any head between the found ID and its data mark hit it (a linear field too). Measured linear arc on `IndexCrossing()`'s sector 2: head 690..733, 44 phases = 0.70 %, same as the 6 295-byte image's two wrapped arcs (0..17, 6 269..6 294). Numbers in the record §1 |
| write path | `WriteSector` shares `Search`; `check-write`'s gate-refusal and landing rows issued the command with the head past sector 3's ID and now issue it at the IDAM's instant (29 bytes ahead of the window). `check-write` **71 ok** both trees; the rows count is unchanged |
| unit witness | `check-stx` **69 ok** (was 67): two rows in `IndexCrossing()` — wrapped read from head byte 0 (expected `+6 268` bytes; base reads `+18`) and linear read of sector 2 from head 690 (expected `+6 294`; base reads `+44`). On `24bbbf44` with the rows and the fix reverted: 2 FAIL, 67 ok |
| quick readings | `check-probe 42`, `check-trace-diff 18`, `check-fdc 83`, `check-phases 14`, `check-bus 24`, `check-reset 25`, `check-host-reset 23` — unchanged; `check-stx 69`; `check-write 71` |
| folds | measured on the branch, both tubes equal `EXPECT_*`: colour `90dd15a9… / d9c67e7d…`, desktop 1 121, 68 221.3 pops; mono `f51dbedf… / fd8dcfd0…`, desktop 891, 66 575.3 pops. **No bless owed** |
| gate | shape check on `480d365e` (clean tree; `runs/20261222T071022Z/shape`; parent `24bbbf44`): corpus 317 500 / 317 500, folds colour + mono PASS, interface PASS; **G8 FAIL as a host reading** — parent `11.42 / 11.53 / 11.46` vs child `11.72 / 11.63 / 11.87` ms over the run, desktop delta median **+0.38 ms** (within +0.6), 278 frames a side, pops 68 221.3 both; child's whole-run median 11.72 > 11.50 while the parent's own is 11.46; parent alone on `24bbbf44` read **11.66 ms of 11.50** (`g8=red`, desktop 10.59, 68 221.3 pops). `validate.sh` stamp `runs/20261222T071920Z`: **3 637 ok, 1 FAIL — G8 only** (11.79 ms of 11.50, desktop 10.61, n 1399, 68 221.3 pops); `write PASS` |
| design | no design doc carries the `Search` rule; none edited (rule in the doc comment) |
| source delta | `Floppy.cs` (+11 −1), `CheckStx.cs` (+21), `CheckWrite.cs` (+23 −13) — nothing else |

## Residue that is not this ticket's

- None from this fix. The ticket's "only shows on an index-crossing field" sentence is corrected in
  the record (§1) and in this brief: the predicate covers the linear arc too, same anchor.

## Next

- **#492** — braindamage after the 3D part (analysis-first); its brief is on `main`. Parallel
  alternatives: **#490**, **#485–#487**.

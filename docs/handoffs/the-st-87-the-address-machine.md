# `the-st` — `#87` the address machine: **closed**

**Merged** as `9537cac` on `main` on 2026-12-09 — the owner's word after reviewing PR #196 — off
`origin/main` = `2966113` (#94's landing), with `776d52e` (#72's conformance landing) inbound and the merge
proved byte-identical against it (`boot --frames 800` ab733cbd… / 4b87d979…, desktop 786, on both). The
numbers below were re-taken on the branch's graded commit, Debug, from the worktree root; the after-record
with the before/after table, the merge proof, the instrument movements and the six traps is
`docs/handoffs/the-st-87-after-the-address-machine.md`.

**Next ticket**: **#88, the pins and the bus state machine** — its brief is
`docs/handoffs/the-st-88-the-pins-and-the-bus.md`, written in this session. The campaign's residue that is
*not* #88's is **#195** (the adder holding the access), filed from this session's measurements, with its own
brief in `docs/handoffs/the-st-195-the-adder-holds-the-access.md`; which of the two comes first is the
owner's call.

## What the ticket asked, and what the tree has

| the ticket's bullet | the tree today |
|---|---|
| `PC` is a view of `AU` at the boundary | **done**: `PC` is not a cell. The architectural counter is `_au`; the fetch position is derived (`FetchPosition`/`BoundaryPosition`); where the die's `m_pc` had to be kept for a frame, the state that names the copy (`m_pc = m_au`) declares it — `CopyAuToPc(position)` *is* `FrameSavesOnFetch(position)` now |
| the primitives carry the silicon's names | **done**, and the declaration joins them: `AuEqualsAt`, `AtEqualsAu`, `AtEqualsConsumed` (the decode's `m_at = m_au`), `AuPlusTwo`, `AuMinusOne`, `LatchAob`, `CopyAuToPc`, `ConstToFtu`/`AuEqualsFtu` |
| the frame rules are derived | **done**: a group-0 frame saves the declared value, else `_au` for a fetch fault and `_at + 2` for a data fault; a group-1/2 frame saves `_at` (the instruction's own address) or `_au`; the two extension-shape classes declare `_at` themselves. `--clocks`' `frame_pc` column is identical on all 317 500 records, so every framed record still saves the same word |
| retire the five overlapping counters | **done**: `_pc`, `_opcodeAddress`, `_streamStart` are gone with the three that went before (`_fetchPointer`, `_irAddress`, `_fetchStateAddress`). `grep -rn '\b_pc\b\|_opcodeAddress\|_streamStart' src/TheST.Machine/Cpu/` reads nothing |

## What the tree hands the next ticket

- **`AT` is the instruction's own address.** The decode declares it (`AtEqualsConsumed`, `m_at = m_au` at the
  boundary), no read moves it any more, and a loop that spends the adder as a counter latches the position
  into it (`AtEqualsAu`) and restores from it (`AuEqualsAt`).
- **`PC` is a declaration, not a register.** `FrameSavesOnFetch(value)` is the single home; a script that
  needs another number says so, and the frame reads it. `_frameFetchPc`/`_frameFetchPcDeclared` are its
  storage.
- **`_au` is still the consumption counter.** The die's `AU` is `FetchPosition`, two or four past it — that
  gap, and `ConsumedAddress` (`_au - 2`) as the PC-relative base, are **#195**'s, with the three numbers that
  bound them (604 / 4 277 / the three-minority frame tabulation).
- **Two Debug instruments read cells they used to read differently**: `--clocks`' `ir_addr` (now `AT`, the
  instruction's own address) and `refetched` (`StreamMoved`, `BoundaryPosition != _at + 4`), reported in the
  after-record §4 with their counts. If the owner wants `refetched`'s old bit exactly, it needs a second
  latch — his call, and the record says so.

## The bar this ticket handed on

`--corpus mame` 317 500 / 317 500 state and exact-clock 100.0 % · `decode-golden` 65 536/65 536 ·
`boot --frames 800` `ab733cbd…`/`4b87d979…`, desktop 786 · folds (`--frames 1400`)
`5d3389ce…`/`05ff0dc3…` (786) and `e0b21e33…`/`dc2c47a1…` (776) · `cpu-surface` 0 divergences ·
`comment-states.py --check` 0 in 13 files · `scripts/cpu-shape-check.sh 2966113`: **PASS** (stamp
`runs/20261209T233155Z/shape`) — G8 parent 6.63 / 6.64 / 6.50 vs child 6.71 / 6.59 / 6.80 ms, median
**+0.15 ms** on the desktop, frames median 6.71 ms. The bar was **6.68 ms** when this ticket's first stamp
was taken and the owner raised it to **7 ms** during the session ("raise the G8 bar to 7 ms", 2026-12-09);
`G8_BUDGET` and `design/validation.md`'s G8 row carry the ruling, and the record's §6.1 keeps all three
series with the load each ran under.

**Re-take every number on the tree you branch from; `main` moves often.** The after-record's §5 lists the
six traps that were real here, and trap 1 — "a frame rule is not a function of the pipeline" — is the one a
later session is most likely to re-invent.

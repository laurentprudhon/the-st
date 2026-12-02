# the-st — #137, the closure: the port's second half is in, and Timer A and the stub contract are what is left

> **EXECUTED — #137 is CLOSED (2026-12-02).** The closure landed the record in `1b5cc7b` (on `origin/main`
> `e80d234`, #145 on #138 on #140): two dated corrections in `design/chips-silicon.md` (§4.2's rows 4, 5 and
> 11; §4.3's pair) and one in `design/timers-and-events.md` (§10.10's overrun sentence). Gate
> `runs/20261202T005635Z` **PASS**, exit 0, 36 steps, G8 10.41 ms at n 799 (load 1.26); the closure comment
> is https://github.com/laurentprudhon/the-st/issues/137#issuecomment-7331239460 and the issue is closed.
> **The pair this file predicts is stale** — the tip's is `6eb496a1…` / `383024f4…`: `#140`'s counts with
> `#138`'s re-bless (every number in §7 unchanged, desktop text still first executed at frame 1 123), and
> #145's ACIA left it byte-identical. Rows: `check-timer-a` 17, `check-gpip-port` 18, `check-mfp-corners` 15,
> all green. Successor: `docs/handoffs/the-st-after-the-chips-map.md`.

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at verification
**2026-12-02 00:20 UTC**. **`origin/main` = `67a5755`**, clean; `#140` merged into it and closed on the
owner's word of 2026-12-01.
**Ticket**: [#137](https://github.com/laurentprudhon/the-st/issues/137), `wayfinder:task`, **open**, its
blocker `#140` now closed. Three blocks: Timer A (landed), the port (landed by `#140`), the closure (owed).
**Session type**: a closure, not a build. Measure what landed, record the rulings, close the ticket. One
commit for the record, plus whatever a gap turns out to need.

---

## 1. The map's frontier

| ticket | state | who |
|---|---|---|
| **#137** | open, unblocked — **this handoff** | — |
| #144–#149 | the input path (the 6850, the IKBD, the resolver, the desktop row) | **another session is on it now**: `main` carries `1535f71`, `011ca7d`, `5bc8b70`, `e21e332` and ADR 0017 |
| #130 | open — the book's eleven chip-level gaps; row 5 is the register lane this ticket also owes | owner's map |
| #131 | open — the map itself; its *Decisions so far* now carries `#140` | — |
| #125, #127 | open — the disk's validation and its remaining rows | — |
| #138, #141 | open — the short frame's write order, and the desktop bar's PC sample | CPU campaign's |
| #143 | DEFER — the 6801 core and the IKBD ROM | — |

**Stay out of the input path while you work**: `src/TheST.Machine/Chips/Controllers*`, the IKBD and the
resolver are another session's tree this week.

## 2. Skills, by name

- `the-st-virtual-chips` — the chip conventions, and the G8 lesson this session paid for: **read
  `pops_per_frame` and `pops_per_bus_cycle` before blaming a landing for a red G8**, and **census the chip
  before believing a red G5** (a slice-boundary sample is not evidence about the machine).
- `the-st-68000-core` — only if something turns out to need the CPU.
- `the-st-perf-measurement` — G8's parent series.
- `systematic-debugging` — if a row that should be green is not.

## 3. What the port's second half now is (`#140`, merged)

`design/timers-and-events.md` §7 and `design/chips-silicon.md` §4.3 are rewritten and are the review test:

- **the read-multiplexer**: `_r[0x01]` is the data register's latch, `_inputs` the input buffers a driver moves,
  `LineLevels()` the mux every read and the edge detector sample — so "a write to the data register does not
  change an input buffer" holds, and the read-modify-write corner survives (`check-gpip-port`, 18 rows);
- **`GPIP5`** is driven by the WD1772's `INTRQ` through the GSTMCU's NOR, armed on the MFP's wait, and its
  falling edge is source 7 (`check-gpip-port`, and `check-disk`'s interrupt rows, 34 rows);
- **the pin now decides the monitor**: EmuTOS's `shifter_get_monitor_type` reads `GPIP` bit 7, which the
  multiplexer answers from the buffers (`0xFB`, colour) where the old register read answered the zeroed latch
  (mono). The desktop is the colour one and the boot pair moved with it — `f5de0491…` / `ed9ba5d1…`, desktop
  text first executed at frame 1 123 (was 602), blessed on the owner's word of 2026-12-01.

## 4. What #137 still owes

**Block 1 — Timer A.** Landed before this handoff; verify and quote, do not rebuild: `check-timer-a` is 17 rows
and green in the gate (the `TAADR` count on `SINT` records, the 128-tick `TAI` delay through the 74LS164, source
13's pending bit and vector, and the documented cross-talk on channel 6). If a row is missing for the ticket's
own falsifier sentence, add it rather than a paragraph.

**Block 2 — the port.** Landed by `#140`; the block's falsifier sentence is `check-gpip-port`'s, and the ticket's
"no driver yet for `FDINT`" is now false — record that in one line when you close, with the pair's movement and
its reason (the port's read stopped being fabricated, and the machine pays its own probe time).

**Block 3 — the closure.** Nothing new to decide; it is a record, and it is the ticket's remaining work:

- the **rulings** already written into `design/timers-and-events.md` §10 and §5 (pulse-width modes not modelled;
  the prescaler's indeterminate first period as a stated model choice; `BINT`'s purpose *not modelled* with its
  negative evidence) — check each is present and citable, and that `check-mfp-corners` (15 rows) carries the
  arms that matter;
- the **register lane** (`#130`'s row 5): `RS1–RS5` are `A1–A5`, every register odd, the even byte of
  `$FFFA00–$FFFA3F` faults (`check-gpip-port`'s two rows), and the mirrored block at `$FFFA30` is a model
  choice stated as one (§7). `#130`'s row 5 also loses **`GPIP5`** from its open half — say so in the closure
  comment, and do not edit the book's rows;
- the **USART as a declared stub with a contract**: §7's table (`TSR` `0x80`, `RSR` `0x00`, `UDR` reads 0 and
  discards a write, `UCR`/`SCR` store) plus the three sentences a future USART inherits — `CLK` selects ÷1 or
  ÷16, a received word transfers only if the previous was read, an overrun overwrites neither buffer nor
  status. `scrutinise`: the model has no overrun path at all because it has no receive path; the record says
  what is deferred, not that it works;
- the **book's ledger**: `#130`'s rows 3, 4 and 5 are re-homed to the tickets that closed them, as a comment,
  never as an edit to the row.

## 5. Order of work

1. `git worktree add /opt/data/the-st-wt/t137 -b 137-closure origin/main` (never build in `/opt/data/the-st`).
2. Read `#137`'s body beside `design/timers-and-events.md` §7 and `design/chips-silicon.md` §4.3, and list the
   block-3 items that are **absent** from the tree. Everything in §4 above is already in the tree; the closure
   is the gap between the ticket's sentences and the files.
3. Fill the gaps as comments in the design documents (the rulings), or as a row in the check that owns the
   behaviour (a falsifier, not a paragraph). No new machine behaviour is in scope — if a gap needs code, it is
   its own ticket.
4. `bash scripts/validate.sh` green (G8 is 11 ms now; the machine reads 10.3-11.0 ms and the row is the host's
   to wobble — quote the series, never "soften the budget"), then post-and-close with the block-by-block
   verdict, and the one line in `#131`'s *Decisions so far*.
5. Optional but cheap: `#130`'s row-5 note and `#137`'s cross-reference in `#131`.

## 6. Traps this week paid for

- **Never build or commit in `/opt/data/the-st`** — another session's `commit -a` sweeps the tree. Worktree
  only, and one commit per gate-green point.
- **`main` moves under a growing repo.** Fetch → rebase → gate → push; if the push is rejected and the new
  commits touch none of your files, re-run the cheap rows (the twenty `check-*` and the boot digest) instead of
  the whole gate, and say which commit the full gate was quoted on.
- **The canonical run is `boot --frames 1400`** (not 800): an honest device answer makes the desktop arrive at
  frame 1 123. `FOLD_FRAMES=1400` in `cpu-shape-check.sh` follows it.
- **A red G5 is not evidence about the machine.** The row now divides by machine-frame time and allows ±0.5 %;
  the model's frame is 313 lines of 2 048 ticks = 20.032 ms, and a census inside the SCU reads 200 windows, 400
  DE records and 4 000 groups every frame. If a rate row goes red, census the chip before believing the row.
- **A red G8 has no culprit until it is sampled**: `pops_per_frame` and `pops_per_bus_cycle` tell the guest's
  bill from the emulator's cost (2.46-2.49 pops a cycle in both trees is the emulator; the count moving is the
  guest), and the parent series with its `loadavg` is the only other evidence.
- **The corpus is git-ignored** and absent from a worktree: quote the closed 317 500 / 317 500 from `main` rather
  than re-running it in your branch.
- **G5's window and the witness**: `scu-scripted` (15 112 lines) and `mfp-scripted` (4 738) are unmoved by this
  campaign; only the boot chains moved (4 153 287 and 82 962 wakes). A re-bless prints its summary and is
  idempotent — run it twice if you doubt it.

## 7. Commands

```bash
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
git worktree add /opt/data/the-st-wt/t137 -b 137-closure origin/main
cd /opt/data/the-st-wt/t137 && dotnet build TheST.sln -v q && dotnet build TheST.sln -c Release -v q

tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --out runs/<stamp>/boot
tools/validation-harness/bin/Debug/net11.0/validation-harness check-timer-a
tools/validation-harness/bin/Debug/net11.0/validation-harness check-gpip-port
tools/validation-harness/bin/Debug/net11.0/validation-harness check-mfp-corners
bash scripts/validate.sh                      # the verdict; exit 0 = pass
```

The pair to expect on `main`'s tip: `f5de0491…` / `ed9ba5d1…`, desktop text first executed at **frame 1 123**,
8 751 322 instructions, 20 921 735 bus cycles, 40 486.2 pops a frame, `EXPECT_DESKTOP=1123`.

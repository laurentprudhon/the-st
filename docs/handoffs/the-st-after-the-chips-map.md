# the-st — after the CHIPS map: both campaigns and both maps closed, and what is left is #130's video gaps

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at the write,
**2026-12-02 UTC**. `origin/main` = `e80d234` at the write, `da3c48d` after its two corrections (`#137`'s
closure `1b5cc7b`, then the #130 handoff).
**This file** is the successor of `docs/handoffs/the-st-137-closing-the-port.md`, which closed `#137`.

## 1. What closed, and how to read it

`#131`'s map has met its destination: the System Control Unit's campaign (`#133`–`#135`), the MFP's
(`#136`–`#137`), the witness (`#132`) and the device answer that unblocked the port (`#140`) are all closed.
`#137`'s closure comment on the ticket is the record: Timer A verified (17 rows), the port's second half
landed by `#140` (18 rows), the rulings written down in `design/timers-and-events.md` §5, §6 and
§10.7–§10.10, and the book's ledger re-homed by comment on `#130`.

**Both maps are closed too (2026-12-02).** `#131` closed on its destination (the two chips are their silicon;
the closing comment on the map is the record) and `#32` closed on its Done (all three stages, G1–G8 green, M1
left to #12; its body gained the missing stage-3 line). The open tracker now has no map whose destination is
met.

**The pair on the tip** is `run.digest` `6eb496a1…` / `run.stream` `383024f4…`, desktop text first executed
at **frame 1 123**, 8 751 322 instructions, 20 921 735 bus cycles, 30 284 013 digest words, 40 486.2 pops a
frame. Those are `#140`'s counts and **`#138`'s re-bless**; `scripts/cpu-shape-check.sh`'s
`EXPECT_DIGEST`/`EXPECT_STREAM` is the authority. `design/cpu-silicon.md`, `design/system-control-unit.md`
and ADR 0015 still quote the pre-`#138` pair (`f5de0491…` / `ed9ba5d1…`) and are `#138`'s to re-date.

## 2. Open, and who owns it

| ticket | state | who |
|---|---|---|
| `#131` | **closed 2026-12-02** — destination met, the closing comment is on the map | — |
| `#130` | the book's chip-level rows — 3, 4 and 5 closed by `#136`/`#137`; 6 landed in `#134`/`#135`'s surface; 10 is `#26`'s, 11 is `#147`'s, 12–13 are `#125`/`#127`; 2 is payload | **five video behaviours** (palette byte duplication, palette rotation, the border on all 284 rows, the 21st group, the pixel counter at the edges), **one register bound** (`Video._shifter` is too short for `$FF8264/65`), and the printing pass over the cells the other tickets earned — see `docs/handoffs/the-st-130-the-video-gaps.md`. Gate = `scripts/validate.sh` + `scripts/verify-book.sh` |
| `#144`–`#149` | the input path — the 6850, the IKBD, the resolver, the desktop row | **another session's tree**: stay out of `Chips/Controllers*`, the IKBD and the resolver |
| `#141` | the desktop bar samples the PC once a frame — a placement port moves it 37 frames with the machine unmoved | the CPU campaign's (`#138`'s frame order landed and closed) |
| `#150` | the bus address is 24 bits — a read through an exception vector used all 32 | filed by the input-path session; the core's |
| `#125`, `#127`, `#120` | the disk path: wiring, validation and the map's remaining rows | — |
| `#143` | **DEFER** — the 6801 core and the IKBD ROM | — |

## 3. What this session measured, so nobody re-measures it

- Gate: `bash scripts/validate.sh` **PASS**, exit 0, `runs/20261202T005635Z` — 36 steps, zero `FAIL` rows;
  G8 **10.41 ms** a frame at n 799 (load 1.26). The row is marginal on this host: four gate runs across
  one shared session read 11.69 / 11.18 / 10.66 / 10.41 against a standalone series of 10.75 / 10.76 /
  10.77 at load 1.04–1.41 — quote the series, never soften the budget.
- The MFP's rows: `check-timer-a` **17**, `check-gpip-port` **18**, `check-mfp-corners` **15**, all
  green (logs in the same run directory).
- `boot --frames 1400` (Debug, the canonical run): 1 273 frames run, settle cut 150 frames on the desk,
  8 751 322 instructions, 20 921 735 bus cycles, 40 486.2 pops a frame (2.46 a bus cycle), 30 284 013
  digest words, 104.7 s of host time.
- The corpus is **closed at 317 500 / 317 500** — quote it from `main`; it is git-ignored and absent from a
  worktree.

## 4. Traps this session confirmed (all still live)

- **Never build or commit in `/opt/data/the-st`** — another session writes there. Worktree only
  (`git worktree add /opt/data/the-st-wt/<slug> -b <n>-<slug> origin/main`), one commit per gate-green point.
- **A handoff's expected pair can predate the tip.** This week's did: it predicted `#140`'s pair and `#138`
  had already re-blessed it with every count identical. Read `scripts/cpu-shape-check.sh` first and say which
  shape of fold it is (a record's *payload*, a *load's answer*, a *schema*, a *placement*, a *machine*) —
  never "the digest moved" without the counts beside it.
- **A red G8 has no culprit until `pops_per_frame` and `pops_per_bus_cycle` are read**: a landing that only
  makes the guest poll harder moves G8 at an unchanged pops/cycle. **A red G5 is not evidence about the
  machine** — census the chip before believing the row.
- **`set -u` makes `$FF8606` an unbound variable** in a `validate.sh` step string; escape it.
- **The book's rows are #130's**, not a chip session's: re-home a row by comment, never by editing it.

## 5. Commands

```bash
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
git -C /opt/data/the-st fetch origin
git worktree add /opt/data/the-st-wt/<slug> -b <n>-<slug> origin/main
cd /opt/data/the-st-wt/<slug> && dotnet build TheST.sln -v q && dotnet build TheST.sln -c Release -v q
tools/validation-harness/bin/Debug/net11.0/validation-harness boot --frames 1400 --out runs/<stamp>/boot
bash scripts/validate.sh                      # the verdict; exit 0 = pass
```

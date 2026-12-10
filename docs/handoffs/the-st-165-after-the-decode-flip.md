# #165 after-record — the flip lands, and the desktop is the same frame

**Tree**: `/opt/data/the-st-wt/165-recheck` (branch `165-recheck`, off `origin/main` `30391fb`, rebased onto
`a79ead5` — #72's CPU commits — before the gate). **2026-12-09/10**, host `870297b033e658`.
**Landed**: three commits; the pair and the SCU chain re-blessed by the owner's word of 2026-12-09
("bless the #165 folds"). **The branch `165-decode` from 2026-12-06 was not merged**: it carried #177's
picture fix (already on `main`), and its own pair is superseded.

## The commits, by slice

| sha | what it was allowed | what moved |
|---|---|---|
| `d59cc23` | **the fix**: an idle U101's `_busSeq` is not a reader behind the window — `Run()` drained `Wires.Bus` before reading its command, so the first blit after an idle period asked a cursor 301 645 records old | nothing on `main` (the path is unreachable there: no boot blit) |
| `4b4c673` | **the flip**: `$FF8A00–$FF8A3F` answers from U101's register file, `RegisterAccesses` counts the door, `check-blitter` 98 → 103, the absence probe moves `$FF8C00` → `$FF9600` | the pair, the picture's route, the SCU chain |
| `f337a54` | **the bless**: `EXPECT_DIGEST/STREAM` and the mono pair re-cut with the dated paragraph; `boot-scu-wakes.txt` re-blessed; `design/blitter.md` §2 and §8 | the bar, the golden |

## The pairs, measured on the pushed tip

| reading | `main` `a79ead5` | this tip |
|---|---|---|
| colour `run.digest` / `run.stream` | `5d3389ce…` / `05ff0dc3…` | **`4c060260…` / `59ceddae…`** |
| mono `run.digest` / `run.stream` | `e0b21e33…` / `dc2c47a1…` | **`b60344df…` / `b475e68b…`** |
| `frames_to_desktop` (colour / mono) | 786 / 776 | **786 / 776** |
| `instructions` (colour) | 7 332 834 | 7 330 486 |
| `bus_cycles` (colour) | 17 815 297 | 17 813 041 |
| `bus_faults` | 16 | 15 |
| `exceptions` | 11 470 | 11 476 |
| blitter (colour) | 0 transfers | **5 transfers / 400 accesses / 10 grants / 5 yields** |
| blitter (mono) | 0 | **2 transfers** |

`#72`'s CPU commits landed between the first measurement and the rebase and **do not move the fold** (main
re-read `5d3389ce…` on `a79ead5`), so the movement above is #165's alone.

## The witness

`boot --frames 1400 --frame-out` on both sides: 840 × 284, sha256 **`0caf2a5b…` on each — 0 of 238 560
pixels differ**. The AES's drawing by U101 is the desktop the CPU drew. That is what the ticket asked for
and the first real evidence for U101's loop, masks and LOP under a guest that is not a harness.

**Why the December session could not see it**: the 35 % difference it measured was #178's paint bug
(`PaintGroup` read the last four records of `MD`, the shared data bus, so the picture moved with the guest's
own bus reads) — fixed on `main` on 2026-12-06 — and a boot only blits at all since #182 (`v_gtext` and
`vrt_cpyfm` drew nothing). Both arrived after the branch was written.

## The SCU chain

`check-scu-trace --re-bless`:

```text
wakes 4,042,404 → 4,042,403
top rung (100 frames): 5d6f8bc2… → 97f24a82…
the ladder agreed to 1 frame(s) and first moved at 3
```

One wake fewer over 100 frames — the exception frame's single bus write, which the faulting detection used
to make. The **scripted** trace did not move at all (`fields that moved: none`), and its sha is unchanged.

## The traps that were real

1. **A defect that only a guest can reach is not dead code — it is untested.** U101's idle cursor had been
   wrong since #164 and no gate row could see it: every bench starts its first command next to its own
   `Start`. The first boot that blits found it in one run.
2. **`git commit` commits the whole index, not the path you just staged.** The landing's first two commits
   had to be rebuilt twice (`git apply --cached` of a single hunk) to keep the fix and the flip apart.
3. **The bless constants must be re-taken on the rebased tip.** `main` moved twice under this session (#72's
   CPU commits); the pair was measured again after the rebase and read the same, which is the proof that
   #72's refactor is behaviour-neutral at the fold.

## What #165 leaves

- **The blitter is live under a guest** — 5 transfers a boot. `#103`'s tests 1, 4, 5, 7 and 8 become
  decidable on a board; `hatari/tests/blitter/blitemu.c` is the harness for the un-enumerated sign/`FXSR`/
  `NFSR` corners at `X COUNT = 1` (B7).
- **The frontier is the owner's**: `#12` (the host layer) and the silicon map's open tickets (`#87` →`#195`
  →`#191` are written), `#95` now modelled (2026-12-09).

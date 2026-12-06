# #165 after-record — the decode flips, and the witness is not what the ticket thought

**Tree**: `/opt/data/the-st-wt/165-decode` (branch `165-decode`, off `906da9b` — `main` has since moved
to `c433f65`, #161's picture work; the branch is **not rebased**). **2026-12-06**, host `870297b033e658`,
load 1.1–3.3 while the runs below were taken.
**Landed**: **nothing on `main`.** Three commits are on the branch; #165's gate says *do not land* and
the session stopped there, on purpose.
**Successor's brief**: `docs/handoffs/the-st-178-the-desktop-witness.md` on `main` (`5677439`) — the
four questions this session could only open, with their instruments.

## The commits, by slice

| sha | what it was allowed | what moved |
|---|---|---|
| `5bcf931` | the instrument: `boot --frame-out PATH` writes the last completed picture as a P6 PPM and quotes its `sha256`, stamp and size; the boot report gains the blitter's counters and that line | nothing (an inert reading: the pair and the rate rows are identical with and without it) |
| `c617450` | the video base's `A16` (`#177`): three latches, three bytes, only `A0` dropped | the boot pair, the picture, and nothing else |
| `b123977` | the decode flip: `$FF8A00–$FF8A3F` answers; `RegisterAccesses`; `check-blitter` 98 → 103 rows; the absence probe moves to `$FF9600` | the boot pair; `check-scu-trace`'s golden **not** (byte-identical) |

## The witnesses, before and after

Boot `--frames 1400`, Debug, this host, each figure from `run.state` of its own stamp:

| tree | pair (`digest` / `stream`) | picture `sha256` | `instructions` | `blits` | register accesses |
|---|---|---|---|---|---|
| #164's tip (`abaa6970`/`781ad6cc`) | — | `48a46f47…` — **garbage**, the fetch was 64 K low | 6 203 508 | 0 | 0 |
| + `A16` fix | `998610ee`/`e2b4fd2b` | `68e13082…` — the desktop | 6 203 508 | 0 | 0 |
| + flip, no `A16` fix | `762d0912`/`495a70ff` | `537b3287…` | 6 203 511 | 0 | 1 |
| + both | `b6b708ae`/`3824273a` | `c1eb2782…` (two runs, same bytes) | 6 203 511 | 0 | 1 |

`frames_to_desktop` **787** in all four; `batches` 21 791 253 without the flip and 21 791 114 with it; `pops` 39 077.1/39 077.2 a
frame, `bus_cycles` 15 721 a frame — the flip's only cost is the guest's three instructions.

The checks, on the final tree: `check-blitter` **PASS, 103 `ok` rows** (98 + the guest's path's five), `check-bus`
PASS, `check-arbitration` PASS, `check-scu-registers` PASS, `check-view` PASS, `check-scu-trace
--scripted-only` PASS with its golden byte-identical (`ab2de8f1…`, 15 112 lines).

**The sharpest proof is not the picture.** It is the guest's own program in `check-blitter`: a 68000
`move.w`/`move.b`/`move.w $FF8A3C,d0`/`move.b $FF8A3D,d0`/`move.w $FF8A3E,d0` whose five answers land in
RAM — five `ok` rows that a fault on any access would leave unwritten. On the machine side the same fact
appears as TOS's detection succeeding: `_has_blitter` 1, `_blitter_is_enabled` 1, one access through the
door.

**The picture witness failed, and that is the session's result.** Pre- and post-flip desktops differ over
35 % of the window's pixels — the background pattern's colours and phase, not an edge, a column or the
last word of a line — with **zero** blitter register writes in either run. The emulator is deterministic:
two runs of one build give the same picture, so the difference is the flip's and not noise. Two facts
under it:

- the idle AES **never blits**: EmuTOS's desktop enables the blitter *after* it has drawn itself and its
  icons (`desk/deskmain.c:2063`), and the event loop makes no raster op, so `BUSY`/`BINT` stay 0 and the
  picture is drawn by the CPU either way;
- `has_blitter` = 1 changes the guest's *drawing* and none of the three `has_blitter` sites in EmuTOS
  (`bios/bios.c:292`, `bios/machine.c:318`, `aes/geminit.c:428`) draws.

## Found beside the ticket, and where it went

- **#177** — the Shifter fetched **64 K below the screen**: `VideoBase` masked `0xFE` on all three
  latches and lost `A16`. TOS writes `$0F`/`$80`/`$00` for `_v_bas_ad` `$0F8000`; the model computed
  `$0E8000`. Fixed on the branch; without it #165's pictures were not the desktop at all. It moves the
  pair on its own (`998610ee`/`e2b4fd2b`) and none of the cost rows.
- **#178** — the picture moves when TOS believes in a blitter, with no blit and no register write, and
  the untyped boot cannot show `BUSY` at all. Filed with the four-way table above.
- **`check-blitter`'s byte-write path** — the flip has to form the byte on **both** halves of the bus
  before `Register` takes its lane (the 68000 puts it there; the palette's latch states the same rule).
  A decode that hands `writeValue` straight through drops every **even** byte write — `LOP` lands,
  `status` does not — which the new guest row caught.

## The traps that were real

1. **A pre-existing picture bug hides behind a witness that has never been automated.** No gate row read
   a pixel before `--frame-out`; `check-video` builds its own screens. Any session asked to compare
   desktops must first prove the picture is the screen (`video_base == _v_bas_ad`).
2. **The byte lanes**: the harness passes already-laned values to `Register`; the CPU's bus does not
   duplicate the byte. A decode that reads `writeValue` as if it did is green on the harness rows and
   red on a real program.
3. **The trace carries the answer, not the address.** Moving the absence probe from one refusing address
   to another leaves `check-scu-trace`'s golden byte-identical — the re-bless writes the same bytes. A
   moved-address probe that is *answered* instead adds an `MD` record and moves every later `seq`.
4. **`$FF8C00` is not empty** — it falls inside the Shifter/DMA block's window and answers; the I/O page's
   first refusing stretch above the ports is `$FF9600`.

## The bar, as it now stands — and what was not run

`check-blitter` 103, `check-view` 74, `check-bus` 17, `check-arbitration` 29. **Not measured**:
`scripts/validate.sh`'s 13-minute gate (G8 with its load) and `cpu-tests --corpus mame` (317 500) — no
landing was attempted, so neither was paid for. The pair to re-bless, if the owner rules the desktop
difference acceptable, is `b6b708ae…` / `3824273a…` on this branch, and a branch is not a tip to bless:
re-take it after a rebase onto `main`. **The boot's wake chain moves too**: `check-scu-trace`'s
`boot-scu-wakes` golden reads 4 035 901 wakes either way but its top rung differs, so a gate run on this
branch shows that row red until #165's own re-bless — #177's `a6dcddf` blesses the chain the *fix* makes,
never the flip's.

# `#266` `#267` `#268` `#269` — after the four page doors

**Written 2026-12-12, closed 2026-12-13 on this host, from the branch `266-269-doors` merged with the
inbound tip `2490612`.** Four tickets the owner filed from his own look at a live server, each a door
between the page and the machine. All four are done: three landed on the branch, `#269` was closed on a fix
that was already on `main`, and **`#266`'s movement was blessed on his word on 2026-12-13** — five numbers,
cut in the branch's own commit, not a promise.

## the four, in one line each

| ticket | what it was | what landed |
|---|---|---|
| `#269` | the run loop died on a closing page | **closed** on `5f79f0c`'s own storm proof; the row it cannot have is `#287` |
| `#267` | a 1.85 MB Pasti `.stx` refused by the raw table's bound | `0bceeb0` — the bound belongs to the format, five of them, and `store` answers the table |
| `#268` | the case's three lenses, unbuilt | `572b340` + `e97fbf6` + `7a1bb66` — the lenses, drawn from the seam, as slots where the case carries them, in the owner's measured colours |
| `#266` | a disk inserted after boot reads "empty" to the guest | `5bbedc5` — the FDC's `WPRT` on an empty drive; **blessed `9e2992c`, four folds and the SCU chain** |

## the commits, by slice

- `0bceeb0 host(#267): the upload's bound belongs to the format` — `DiskImageLoader.MaxBytesFor` and its
  five bounds, `SpoolStore.Accept` reading the first chunk's magic, `store`'s `byFormat{}`,
  `design/host-layer.md`'s two sentences, and the two-sided `check-spool` row.
- `572b340 host(#268): the case's three lenses, drawn from the seam` — the lamps, the colour table, the two
  toggles in `main.js`, and the claim row in `check-spool`.
- `5bbedc5 core(#266): the empty drive reads write-protected — EmuTOS's media-change line` — `Floppy`'s
  Type I status, `IDiskDrive.Present`, `check-drive`'s ladder row, `design/disk-drive-model.md` §5.3
  rewritten in place.
- `4798b4a Merge origin/main into 266-269-doors` — the inbound `2490612` (a sibling's brief).
- `3f8d63c`, `81302f2`, `d351edb docs(...)` — this record and the brief as a closing state.
- `9e2992c bless(#266): the empty drive's WPRT, both folds in both tubes, and the SCU chain` — the owner's
  word: five constants cut, the chain re-blessed.
- `e97fbf6 host(#268): the STE's two lens colours, measured from the owner's photo` — `--lamp-power`
  `#e7ef50`, `--lamp-drive` `#f3c852`.
- `7a1bb66 host(#268): the lenses where the case carries them` — slots 16 × 4, power on the keyboard's
  front lip at its left, each drive's lens just left of its selector, the header's `.lamps` container gone.

## the witnesses

| witness | before | after |
|---|---|---|
| `check-spool` (`#267`, `#268`) | 29 `ok` | **33 `ok`**, 0 FAIL — the 1 848 556-byte `.stx` spools and mounts at 84 × 2 × 18; a 1 600 000-byte raw `.st` refused by the geometry table's sentence; the lamp's input lit at `motor-on`, dark at `motor-off` |
| `store`'s projection (`#267`) | `maxBytes` = 1 548 288, no per-format table | `maxBytes` 3 776 790 (the outermost), `byFormat` st 1 548 288 / stx 3 147 664 / msa 1 603 594 / dim 1 603 616 / stt 3 776 790 |
| `check-drive` (`#266`) | 89 `ok`, and the ladder row **red**: empty `$04` = plain `$04` | **90 `ok`**, 0 FAIL — empty `$44`, disk `$04`, tab `$44` |
| `boot --frames 1400` colour (`#266`) | parent `2490612`: `a92b5f47…` / `53ce4ce5…`, desktop 789, pops 37 648.3, batches 26 427 560, disk commands 30 | branch: `1b8b3dc6…` / `c2da858b…`, desktop 789, **pops 37 648.3, batches 26 427 560, disk commands 30** |
| `boot --frames 1400 --monitor mono` (`#266`) | parent: `c53961fa…` / `2f53134c…`, desktop 780, pops 40 332.3, batches 30 882 100, instructions 7 199 111, bus cycles 17 717 248 | branch: `ef096f47…` / `550459b7…`, desktop 780, **all five work-counts identical** |
| `check-scu-trace` (`#266`) | golden `ea296daa…`, 4 043 855 wakes | `a7288361…`, **4 043 855 wakes** — moved between boot frames 25 and 50 |

The sharpest proof is `#266`'s row measured **red first**: the harness's own status byte read `$04` for an
empty drive and `$04` for a plain disk — the two states the guest has to tell apart were one state.

## the search `#266` was, in its three questions

1. **Does the status byte change at the mount?** It could not. EmuTOS's module comment is the rule —
   *"when Write Protect is set in the FDC status register, it indicates one of two things: either there is
   no diskette inserted, or the inserted diskette is write-protected"* (`bios/floppy.c`, "Handling of media
   change") — and the model answered bit 6 from the tab alone, `false` with no disk. The chip read `$04`
   (TR00 only) for an empty drive.
2. **Does the sample reach the changed drive?** Yes, and it already did: `flopvbl` selects through PSG port
   A, `Disk.ApplyBoard` applies the port to the bank and to the controller on every write, and the status
   is composed over the selected drive. Killed as a suspect.
3. **Is it the guest's cache?** No. `_drvbits` (`$4c2`) and `_nflops` (`$4a6`) are the drive list, not the
   medium. The cache in play is the BIOS's own `finfo[n].wpstatus` / `wplatch` — a C static in BSS with no
   symbol of its own in the shipped `.sym` (only `floppy.o`'s section symbol, at `0x3138`, while
   `_flopvbl` itself is at `0x00e06778`) — which `flopvbl` advances every eighth VBL and `flop_mediach`
   consumes: a latched high that falls to low is `MEDIACHANGE`. With bit 6 never set on an empty drive the
   latch could never set, so `mediach` answered `MEDIANOCHANGE` for ever — the desktop's "drive A is empty".

**The design sentence moved with it** (`design/disk-drive-model.md` §5.3): "The disk-change signal is
optional on the ST's connector; the host's insertion event is the truth" was true of the host's
projections and false of the guest. It is replaced by the chain — the pin's level, `flopvbl`'s latch,
`flop_mediach`'s two answers, the write-protected caveat — with `MediaVersion` still named the host's
truth.

## the bless, as given (2026-12-13, on his word)

Four folds and one chain, cut in `9e2992c`:

```
colour  digest a92b5f47… -> 1b8b3dc6…   stream 53ce4ce5… -> c2da858b…   desktop 789, unmoved
mono    digest c53961fa… -> ef096f47…   stream 2f53134c… -> 550459b7…   desktop 780, unmoved
chain   ea296daa… -> a7288361…          4 043 855 wakes on both sides
```

What makes that safe is the counts that did not move, in both tubes: pops 37 648.3 / 40 332.3, batches
26 427 560 / 30 882 100, disk commands 30, instructions 7 199 111, bus cycles 17 717 248. A corrected device
answer, not a change in the guest's work — and `check-mfp-trace` did not move at all.

The **mono** fold was found only because the shape script carries its own pair: the brief's forecast ("that
byte is guest-visible only through a read the boot does not take") was wrong, and the measurement said so.

## the lenses (`#268`), as the case has them

His 1040 STE photo, read with PIL on the lens pixels rather than by eye: power `#e7ef50` (core `#f7ff3a`,
upper quartile `#d7df66`), drive `#f3c852` (core `#f6d353`, quartile `#f0bd52`) — each the midpoint of core
and quartile, because a lit LED clips in a phone photo. The lenses are **slots about 4:1** (16 × 4, 1 px
round); the power lens sits on the keyboard's front lip at its left, each drive's lens just left of that
drive's selector. The case's colours are `:root`'s three lines and nothing else.

## traps that turned out real

1. **A first chunk shorter than four bytes names no format, and the door must not guess.** The raw refusal's
   fixture had to carry a 512-byte head: a one-byte `[0x00]` chunk is below `SniffBytes` and gets the
   outermost ceiling (3 776 790), so the old row would have gone green by accepting a 1.5 MB file.
2. **One file, two tickets' rows.** `CheckSpool.cs` carries `#267`'s bound rows and `#268`'s lamp row; they
   were split by hunk into two commits rather than one file under two messages.
3. **The FDC's `WPRT` composition is Type I only.** The empty-drive reading is in `CommandStatus`'s Type I
   branch; a Type II/III status over an empty drive is a different byte and no guest asks it.
4. **`validate.sh` is not the fold gate.** A *machine* change's blast radius is not visible there: the folds
   live in `scripts/cpu-shape-check.sh` and the chain in `check-<bus>-trace`. A corrected device answer
   moves both while `pops_per_frame` and `batches` stay put.
5. **A docs merge can land under a running gate.** `2490612` arrived after the branch's base; the merged
   tree's boot is byte-identical to the branch's alone.
6. **G8 is a host reading, and it sits on the line.** Two runs on this box read 8.95 ms (load 2.2–2.7) and
   7.03 ms (6.61 on the desktop) against the 7.00 budget, `pops_per_frame` identical to the digit both
   times. A 0.03 ms miss says nothing about the branch; a quiet box is what the bar wants.

## the bar, as it stands

`TMPDIR=/opt/data/cache/scratch-266-269 bash scripts/validate.sh`, stamps `runs/20261212T182858Z` (1 582
`ok`, 3 FAIL: the SCU chain before the bless, and G8) and `runs/20261213T085050Z` (1 584 `ok`, **1 FAIL**:
G8 at 7.03 ms with the desktop at 6.61). Every row that names this landing is green in both; the folds are
measured by the shape script's own command and quoted above.

## what the session left closed, and what is next

`#290` and `#287` — the two instruments this landing named — were taken in the same session and closed:
`boot --insert-at FRAME[:PATH]` with `check-disk-mediach` (8 assertions, red on #266's defect before the
fix), and `check-serve` (8 assertions: the real shell, twenty pages dropped mid-publish, `frames 1 → 21`).

What is next is the sibling briefs' own work, not this landing's:
`the-st-252-253-261-264-the-tone-the-store-the-pads-the-keys.md` and
`the-st-278-254-the-halted-mono-guest.md`.

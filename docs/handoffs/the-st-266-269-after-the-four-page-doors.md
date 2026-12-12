# `#266` `#267` `#268` `#269` — after the four page doors

**Written 2026-12-12 on this host, from the branch `266-269-doors` merged with the inbound tip
`2490612`.** Four tickets the owner filed from his own look at a live server, each a door between the page
and the machine. Three landed on the branch; `#269` was already landed and is closed. **One number is his
to give**: `#266`'s correction moves the folds *and* `check-scu-trace`'s boot chain, the ask is at the end,
and this branch does not touch a constant.

## the four, in one line each

| ticket | what it was | what landed |
|---|---|---|
| `#269` | the run loop died on a closing page | **closed** on `5f79f0c`'s own storm proof; the row it cannot have is `#287`, filed this session |
| `#267` | a 1.85 MB Pasti `.stx` refused by the raw table's bound | `0bceeb0` — the bound belongs to the format, five of them, and `store` answers the table |
| `#268` | the case's three lenses, unbuilt | `572b340` — three lamps beside the command bar, the colours in one CSS table, the motor line not the activity hint |
| `#266` | a disk inserted after boot reads "empty" to the guest | `5bbedc5` — the FDC's `WPRT` on an empty drive; **the pair and the SCU chain move, and wait on his bless** |

## the commits, by slice

- `0bceeb0 host(#267): the upload's bound belongs to the format` — `DiskImageLoader.MaxBytesFor` and its
  five bounds, `SpoolStore.Accept` reading the first chunk's magic, `store`'s `byFormat{}`,
  `design/host-layer.md`'s two sentences, and the two-sided `check-spool` row.
- `572b340 host(#268): the case's three lenses, drawn from the seam` — `ui/index.html`'s three lamps,
  `style.css`'s three-line colour table, `main.js`'s two toggles, and the claim row in `check-spool`.
- `5bbedc5 core(#266): the empty drive reads write-protected — EmuTOS's media-change line` — `Floppy`'s
  Type I status, `IDiskDrive.Present`, `check-drive`'s ladder row, `design/disk-drive-model.md` §5.3
  rewritten in place.
- `4798b4a Merge origin/main into 266-269-doors` — the inbound `2490612` (a sibling's brief), merged
  because `main` moved mid-session.

## the witnesses

| witness | before | after |
|---|---|---|
| `check-spool` (`#267`, `#268`) | 29 `ok` | **33 `ok`**, 0 FAIL — the 1 848 556-byte `.stx` spools and mounts at 84 × 2 × 18; a 1 600 000-byte raw `.st` refused by the geometry table's sentence; the lamp's input lit at `motor-on`, dark at `motor-off` |
| `store`'s projection (`#267`) | `maxBytes` = 1 548 288, no per-format table | `maxBytes` 3 776 790 (the outermost), `byFormat` st 1 548 288 / stx 3 147 664 / msa 1 603 594 / dim 1 603 616 / stt 3 776 790 |
| `check-drive` (`#266`) | 89 `ok`, and the ladder row **red**: empty `$04` = plain `$04` | **90 `ok`**, 0 FAIL — empty `$44`, disk `$04`, tab `$44` |
| `boot --frames 1400` (Debug, this host) | parent `2490612`: digest `a92b5f47…`, stream `53ce4ce5…`, desktop 789, pops 37 648.3, batches 26 427 560, disk_commands 30 | branch (and merged): digest `1b8b3dc6…`, stream `c2da858b…`, desktop 789, **pops 37 648.3, batches 26 427 560, disk_commands 30** |
| `check-scu-trace` (`#266`) | golden `ea296daa…`, 4 043 855 wakes | run `a7288361…`, **4 043 855 wakes** — the chain moved, the count did not; diverges between boot frames 25 and 50 |

The sharpest proof is `#266`'s row measured **red first**: the harness's own status byte read `$04` for an
empty drive and `$04` for a plain disk — the two states the guest has to tell apart were one state. Nothing
else in the session witnesses the defect; the rest is the fix's own green.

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
   symbol — which `flopvbl` advances every eighth VBL and `flop_mediach` consumes: a latched high that
   falls to low is `MEDIACHANGE`. With bit 6 never set on an empty drive the latch could never set, so
   `mediach` answered `MEDIANOCHANGE` for ever — the desktop's "drive A is empty".

**The design sentence moved with it** (`design/disk-drive-model.md` §5.3): "The disk-change signal is
optional on the ST's connector; the host's insertion event is the truth" was true of the host's
projections and false of the guest. It is replaced by the chain — the pin's level, `flopvbl`'s latch,
`flop_mediach`'s two answers, the write-protected caveat — with `MediaVersion` still named the host's
truth.

## what the session found beside the tickets

- **`#266`'s boot-level witness still has no instrument, and this is a ticket.** The boot mounts its
  `--floppy` at power-on (`BootCommand.cs:345`) and cannot insert a disk mid-run, so "a mount, then a BIOS
  path that answers changed" cannot be graded end to end. The chip ladder is what exists. Its own instrument
  ticket is **`#290`** (`--insert-at FRAME:PATH` plus a `mediach`/`finfo[]` probe), filed this session; the
  row is not claimed by this landing.
- **`#269`'s row is `#287`** — the shell's door, N clients mid-publish. Filed, with the reproduction to
  keep (`running · 492 dropped`, picture 0, `power on` refused).
- **The brief's forecast for `#266` was wrong, and the measurement says so**: "that byte is guest-visible
  only through a read the boot does not take, so measure before claiming a bless." The boot *does* take
  that read — `flopvbl` samples one drive's status every eighth VBL, and `flop_detect_drive` reads the status
  register during drive detection (`bios/floppy.c:426`) — so a corrected `WPRT` reaches both the folds and
  `check-scu-trace`'s chain. The work-counts do not move: pops, batches and disk commands are identical to
  the digit on both trees.

## traps that turned out real

1. **A first chunk shorter than four bytes names no format, and the door must not guess.** The raw
   refusal's fixture had to carry a 512-byte head: a one-byte `[0x00]` chunk is below `SniffBytes` and gets
   the outermost ceiling (3 776 790), so the old row would have gone green by accepting a 1.5 MB file.
2. **One file, two tickets' rows.** `CheckSpool.cs` carries `#267`'s bound rows and `#268`'s lamp row; they
   were split by hunk into two commits rather than one file under two messages.
3. **The FDC's `WPRT` composition is Type I only.** The empty-drive reading is in `CommandStatus`'s Type I
   branch; a Type II/III status over an empty drive is a different byte and no guest asks it.
4. **`validate.sh` is not the fold gate.** The blast radius of a *machine* change is not visible there: the
   folds and `check-scu-trace`'s chain live in `scripts/cpu-shape-check.sh` and `check-scu-trace`. The
   folds were measured directly with the script's own command (`boot --frames 1400`, Debug, repo root) on
   the parent and the branch; the SCU row came out of the gate itself.
5. **A docs merge can land under a running gate.** `2490612` arrived after the branch's base; the branch was
   merged with it and the merged tree's boot is byte-identical to the branch's alone (`1b8b3dc6…` /
   `c2da858b…`, pops and batches identical), so the landing does not interact with it.

## the bar, as it stands

`TMPDIR=/opt/data/cache/scratch-266-269 bash scripts/validate.sh` on `5bbedc5`+`4798b4a`, stamp
**`runs/20261212T182858Z`**: **1 582 `ok`, 3 FAIL**. The three lines are two subjects — `check-scu-trace`
prints its row and its step summary — and both are named:

- `check-scu-trace`: *"the boot chain moved at 100 frames — golden ea296daa… (4 043 855 wakes) vs run
  a7288361… (4 043 855 wakes)"*, diverging between boot frames 25 and 50. **The ask**: the chain records
  what the machine answers, and `#266` changed one answer.
- `G8`: 8.95 ms a frame (8.15 on the desktop) against the 7.00 budget, with **`pops_per_frame` 37 648.3 —
  identical to the parent's own boot** and 2.49 pops a bus cycle. A host reading on a box that was at
  `loadavg` 2.2–2.7 through the run; the standalone `--frames 1400` boot the same evening read 7.75 ms.
- the folds are **not** in this stamp (`validate.sh` does not run them). Measured directly, parent beside
  branch:

```
parent 2490612 (this host, boot --frames 1400, Debug)
    digest a92b5f47…  stream 53ce4ce5…  desktop 789
    pops 37 648.3     batches 26 427 560   disk_commands 30

branch (merged with 2490612, same command)
    digest 1b8b3dc6…  stream c2da858b…  desktop 789
    pops 37 648.3     batches 26 427 560   disk_commands 30
```

`check-mfp-trace` is **green** in the same stamp: the interrupt ladder did not move, so the SCU chain is the
only trace golden this landing touches.

## the ask, in the numbers he needs

A digest and a stream that both moved, a wake chain that moved, and **pops, batches and disk commands
identical to the digit**, is a corrected device reading and not a change in the guest's work: the FDC's
Type I status now reads `WPRT` high on an empty drive, which `flopvbl` samples every eighth VBL and
`flop_detect_drive` reads at boot. Three constants are his to re-cut — `EXPECT_DIGEST`, `EXPECT_STREAM`
(a `bless(#266)` commit in `scripts/cpu-shape-check.sh`) and `check-scu-trace`'s boot chain
(`--re-bless`). The branch touches none of them.

## what is next

The sibling's brief is the next sitting —
`docs/handoffs/the-st-252-253-261-264-the-tone-the-store-the-pads-the-keys.md` (merged `2490612`), with
`the-st-278-254-the-halted-mono-guest.md` beside it.

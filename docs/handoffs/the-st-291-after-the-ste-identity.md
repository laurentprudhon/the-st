# #291 — the machine was an STE its own TOS took for a Falcon

**Executed 2026-12-12 on this host, `main` at `e6333c9`** (the parent both tubes were booted on). Four
commits: the decode, the Microwire's frame, the bless, and the docs. The ticket was filed by the session
that landed `#252`, whose tone disk opened the mixer by hand because this machine's BIOS would not.

## 1. What was wrong, in two defects

The ticket named one. The measurement found two, and the second is the one that would have made the fix
look broken.

**The decode answered its whole window.** `SNDCS` claims `$FF8900–$FF89FF` and the array answered every
byte in it, so EmuTOS's `check_read_byte($FF8941)` — the Falcon's `gpx_data_port`, which bus-errors on a
real STE — **completed**. `has_falcon_dmasound` came out 1, `has_microwire` 0, `lmc1992_init` never ran,
and the LMC1992 stayed at its −80 dB power-up with the input selector closed: the mix was silent whatever
a guest programmed. This is `#158`'s defect one register too wide.

**The Microwire's frame was placed one bit low.** With the decode faulting, TOS ran `lmc1992_init` — and
the LMC still heard nothing: a diskless boot wrote **six Microwire words and landed zero LMC frames**. The
chip read `word & 0x7FF` (bits 0..10), while TOS writes `(command << 1) | 1` with the mask at `$0FFE`
(`dmasound.c:77`, `:157`): the eleven clocks are bits 11..1 and bit 0 is the stop bit ENABLE rides on. So
every frame decoded as device `00` and was ignored.

**Why a year of green rows missed the second one**: the only guest that ever drove the link was
`make-tone-disk.py`'s boot sector, and it had been written against the model. Generator and checker
agreed, `check-tone` was green, and both graded a convention no machine uses — the trap the skill states
(a generator and the check that grades it, written in one sitting, share their mistakes) arriving in its
purest form: the *fixture* was the only evidence, and it was the model's own words.

## 2. Commits

| commit | what it is |
|---|---|
| `86943e4` | **the decode**: a read of a byte of `$FF8900–$FF89FF` with no net is a bus error (`$FF8926–$FF892F` too); a store keeps the array's latch. `check-ste-identity` (8 rows), `BusBench` moved into `BusDriver.cs`, `validate.sh` row |
| `119bf56` | **the frame**: `Sound.ShiftedFrame()` takes the mask's bits in the order they leave and keeps the last eleven; `make-tone-disk.py` drops the LMC init; `check-tone` gains the diskless boot and asserts the guest writes no word; the three harness helpers that spoke the old convention are corrected |
| `0c584f8` | **the bless**: four fold constants, two trace chains, with both parents' own boots quoted in the script's comment |
| `e834cc2` | **the docs**: `design/sound-path.md` §5.1 (the word's shape), §7 (the page's holes), §8.2b (the crutch retired), `design/system-control-unit.md` (the decode's rule) |
| `b26dc6f` | **the merge**: the sibling's `#266`–`#269` (`eaa105f`) landed mid-flight and its first slice moves the same boot (`WPRT` from the medium), so the pair was re-cut **on the merged tree** — `boot-scu-wakes` re-blessed, `check-mfp-trace` green unchanged, both bless blocks kept in the script's head |

## 3. The witnesses, before and after

| witness | parent `e6333c9` | `#291` |
|---|---|---|
| `check-ste-identity` | *(no such check)* | **8 rows**: `$FF8901` answers `$0000` with no fault; `$FF8941` answers nothing and takes the fault; the tuple **(1, 0, 1)**; the sixteen bytes of the eleven registers answer (`SCNTL $0000`, `SAMPMOD $0000`, the word `$0000`); **18 of 18 holes fault**; a store between two reads still leaves exactly one fault |
| `check-tone` | 13 rows; the guest opened the LMC by hand (mask + six words); audible | **15 rows**; `microwire == 0` in the sector's own parse; a diskless boot has the LMC **open at frame 11** (volume 40, input 1, 6 transfers, 6 frames); the disk's tone is **17 crossings, 284.00 entries** (440.14 Hz), peak 6 845 |
| `check-sound` | 112 rows, its Microwire rows speaking the model's word | **112 rows**, all green, speaking TOS's |
| `check-controllers` | 64 | **64**, unmoved (the bench it owned moved out) |
| colour fold | `a92b5f47… / 53ce4ce5…`, desktop 789 | `732cbf2f… / 3d590c59…` on the branch alone; **`2eb7e7e2… / 5c84df90…`** landed (the merge, below) |
| mono fold | `c53961fa… / 2f53134c…`, desktop 780 | `aae2d337… / 426f450d…` alone; **`12b7b7c3… / 1da03eae…`** landed |
| instructions | 7 363 397 / 7 199 111 | 7 362 069 (−1 328) / 7 197 089 (−2 022) |
| bus faults a boot | 15 / 15 | **16 / 16** — the probe, one fault |
| `boot-scu-wakes` | 4 043 855, `ea296daa…` | 4 043 840, `0042ca5e…` alone; **4 043 840, `e0e0d511…`** landed |
| `boot-mfp-wakes` | 125 755, `f054d8ea…` | 125 783, `191dbada…` alone; **green unchanged** when merged |

**The sharpest proof** is the pair of numbers that separate the two defects: after the decode alone, TOS
wrote **six Microwire words and the LMC landed zero frames** — the mixer was open (volume 40, input 1) and
the tone was still `peak 0`. That is what said the fault's fix was necessary but not sufficient, and it is
the reading a session that stopped at the ticket's own sentence would have shipped.

## 4. What the session found beside the ticket

- **The ticket's own "Not it" was wrong**, and the record says so: it claimed the Microwire link and the
  LMC ladder "are modelled and graded". They are modelled; the frame's placement was wrong, and the rows
  that graded it had been written in the model's convention. Corrected in `119bf56` — three harness
  helpers, one line each.
- **Three harness helpers encoded the wrong word** (`MicrowireChecks.Send`, `BlockChecks.Microwire`,
  `CheckView.Sound`): a fix at the model alone would have turned 8 of `check-sound`'s rows red for the
  right reason and left the fixture speaking a language the hardware does not.
- **No new ticket**: both defects are this ticket's scope, and the residue that is genuinely open —
  `B8`, what a bus error does to a blit in flight — is a *master's* fault, untouched by a CPU read.

## 5. Traps that were real

1. **A sln build that fails only the harness leaves the old binary, and the checks then repeat the
   previous tree's verdicts.** `check-sound` read the same 8 failures after a change that must have
   moved them; the harness project's own build had `error CS` while `dotnet build TheST.sln` printed a
   summary nobody grepped. The tell is a row whose numbers do not move at all — check the harness
   project's build, not the solution's.
2. **A step added to a bus bench after its clock has moved is never taken.** The driver's coroutine is
   already launched, so `Read`/`Write` calls made between two `RunTo`s are invisible: stage every step
   for a bench, then run once — or take a machine per measurement (what `check-ste-identity` does, and
   says so).
3. **A bench must launch the chip its reads reach.** `$FF8901` is Sound's register file; with
   `Sound.Launch()` missing the access never completed and the row indexed an empty `Answers` list —
   which reads as a decode bug and is an instrument bug.
4. **`check_read_byte` is a boolean, not a value** (`bios/vectors.S:1389`): 1 when the access completes,
   0 when the 68000 takes a bus error. An identity row written as "the value at `$FF8941` is truthy"
   would grade the wrong thing entirely.
5. **The mask decides the frame.** `$0FFE` and `$07FF` are both "eleven clocks" and place the command
   differently; the extraction has to be derived from the mask (`ShiftedFrame`), not from one
   convention's arithmetic.

## 6. The bar as it now stands

- **gate `scripts/validate.sh`** — `runs/20261213T092940Z`, **1 635 `ok` rows**, both builds clean, and
  **one red row: G8 read 8.20 ms** (desktop 7.68) against the 7.00 budget, `pops_per_frame` 37 641.0.
- **the red row is the host's, and the parent alone is the proof.** A sibling session's
  `boot --frames 1400` ran from `/opt/data/the-st-wt/266-269-doors` for the whole gate (`uptime` 2.3).
  Two alternating Release pairs, both trees alone on the same box minutes apart:

  | run | mean | desktop mean | pops a frame |
  |---|---|---|---|
  | parent, first | **7.65 ms** | 7.05 | 37 648.3 |
  | branch, first | 7.48 ms | 6.95 | 37 641.0 |
  | branch, second | 7.64 ms | 6.99 | 37 641.0 |
  | parent, second | **7.42 ms** | 6.81 | 37 648.3 |

  The **unchanged parent reds the absolute row by itself** (7.65 and 7.42 against a 7.00 budget), the
  branch sits inside the parent's own spread (7.48 / 7.64), and the delta changes sign between the two
  pairs (−0.17, +0.22) — under this instrument's floor, on a box a sibling owns. Not re-rolled for a
  green draw: the numbers above are the reading.
- **the folds are re-blessed and both tubes' parents were measured the same morning**: the colour parent
  read `a92b5f47… / 53ce4ce5…` and the mono parent `c53961fa… / 2f53134c…` — the constants the bless
  commit replaces — so the movement is this landing's alone.
- **both trace chains re-blessed** (`check-scu-trace --re-bless`, `check-mfp-trace --re-bless`), with
  their wake counts quoted above: not identical, because a guest that takes an exception does different
  work. `check-bus` unmoved (PASS).
- **no fold is claimed to be unmoved**: the guest's path changed by design, and the work-counts say by how
  little (−1 328 and −2 022 instructions of 7.3 M).
- **the merge re-cut the pair, and that is the record's last measurement.** `#266`–`#269` landed while
  this branch was graded, and `#266` moves the same boot. Four 1400-frame Debug boots, each tree alone on
  this host, desktops 789 and 780 throughout:

  | tree | colour | mono | instructions | faults |
  |---|---|---|---|---|
  | `e6333c9` (both bases) | a92b5f47 / 53ce4ce5 | c53961fa / 2f53134c | 7 363 397 / 7 199 111 | 15 |
  | this branch alone | 732cbf2f / 3d590c59 | aae2d337 / 426f450d | 7 362 069 / 7 197 089 | 16 |
  | `eaa105f` (inbound) alone | 1b8b3dc6 / c2da858b | ef096f47 / 550459b7 | 7 363 397 / 7 199 111 | 15 |
  | **merged** | **2eb7e7e2 / 5c84df90** | **12b7b7c3 / 1da03eae** | 7 362 069 / 7 197 089 | 16 |

  The merged instruction count is this branch's — `#266` adds none, and its own bless block says so — and
  the streams differ from both sides, which is what two independent record changes look like. The
  conflicts were exactly the shared surface both landings edit (the shape script and the SCU chain) and
  nothing else, and both bless comment blocks are kept side by side: each landing's readings are why the
  constants moved, and the constants are the merged tree's.
  **A third landing arrived while that gate ran** — `#290`, the boot's `--insert-at` — and the merged tree
  reads the same two pairs to the digit (colour `2eb7e7e2… / 5c84df90…` at desktop 789, mono
  `12b7b7c3… / 1da03eae…` at 780, 7 362 069 / 7 197 089 instructions, 37 641.0 / 40 321.0 pops). An
  instrument that adds a flag to the boot changes no default run, and this is the measurement rather than
  the assumption.

## 7. What is next

The sound path has no witness left that a guest cannot take: `#233`'s listening half and M1's sixth region
are gradeable by the tree itself now — the tone disk plays through the machine's own mixer, and
`check-tone`'s diskless boot is the fact a real STE's boot has.

The tracker moved while this session ran: **`#268`, `#267`, `#266` and `#261`'s siblings are closed** by
the session on `266-269-doors`, so the queue the previous record named is gone. Open and takeable now:

1. **`#290`** — the boot cannot insert a disk mid-run (no `--insert-at`). It is an instrument ticket and it
   is what `#266`'s chain still needs.
2. **`#287`** — the shell's door: N pages open and close mid-publish and the frames keep advancing.
3. **`#283`** — B7's corner at `SKEW != 0`, when a demo or game draws through `NFSR` with a skew.
4. **`#235`** — M1, the owner's look, which now has one more region gradeable than when it was filed.

`#291` is closed with this record; nothing in the sound path is waiting on a bless.

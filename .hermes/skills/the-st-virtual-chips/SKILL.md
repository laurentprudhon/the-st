---
name: the-st-virtual-chips
description: "Use when building or auditing a the-st virtual chip."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [emulator, atari-st, chips, scheduler, harness]
    related_skills: [the-st-68000-core, the-st-perf-measurement, wayfinder-github]
---

# Building a virtual chip in `the-st`

**Depth:** `references/boot-failure-triage.md`; `references/reset-line.md`; `references/check-rows.md`; `references/debugger-api.md` (live debugger interfaces, history audit); `references/emulator-fidelity-precedents.md`; `references/shifter-notes.md`; `references/cpu-visible-oracle-suites.md`.

## Standing rules

- **One live wake per chip.** A resume stales every other subscription the chip holds, so a second coroutine
  on the same chip is dead and fails silently. A new input goes into the existing `WaitFor` (up to five event
  inputs, `default, 0` for an absent one), never into a second loop.
- **A receiver lives on the chip that owns the register**, and only where the board's pin and the reference
  agree; where they disagree the row is `read` and names the crop or strap that settles it.
- **A subscription must reach a command's own waits, not only the idle loop** — a clear at the loop leaves a
  running command alive (the row still passes: `BUSY` reads false while the coroutine resumes later).
- **A value log is a window, not a latch.** The ring is bounded, so a register answered from the log at read
  time is a coin flip: apply the state while the record is live (and an empty log is not proof of ageing).
- **A wire on a chip's wait is paid once per wake** (+1.32 ms a frame on a hot loop): apply the state at an existing wake; never add a subscription.
- **Debugger-only chip members live in a partial `<Chip>.Debug.cs`**, never the chip's main file or a `*.View.cs` partial; details in `references/debugger-api.md`.

A chip ticket gives a stub — or a part that is absent — the real behaviour: a standard part (WD1772,
YM2149, MC6850), an ASIC block (the DMA, the GSTMCU's combiner, the blitter), the drive and the media, or
the wiring that finally puts a finished chip inside `Machine`. It is a build stage on a wayfinder map: the
design is settled, the ticket body is the spec, and the ticket's "Done when" list *is* the harness's
assertion list — write one assertion per falsifier, verbatim in spirit.

`the-st-68000-core` owns the repo's working conventions (the worktree, the shared tree, one commit per green
gate, the gate's rows); this skill is the chip-specific half. `references/engine-seams.md` carries the
scheduler mechanics and the test bench. `references/wd1772-notes.md` is the floppy controller's dossier
(registers, command map, status map, timings, the sector layout, the write side, the Hatari comparison) for
the stages that build on it — the write path, the burst, the flux. `references/reference-emulators.md` is the
peer's map: how to fetch Hatari's and Steem's current source, which file holds the sample-rate, DMA-rate, mono-
raster, monitor-detect and input constants, and the two places the two models disagree. `references/ticket-handoff.md` is the
shape of the handoff file a build ticket leaves for the next session. `references/bus-ownership.md` is the machine-level bus exchange — the grant chain and its relay
(CPU → U101 → U400, `BR` wired-OR), the manual's Figure 5-18 grant machine (seven unnumbered states in the 3-wire diagram the board uses —
the printed `STATE 0`–`STATE 4` belong to the 2-wire variant, so never quote a state count from the plate), the 16-tick slot arithmetic, the
granularity a second bus master's loop must use — load it before designing anything that takes the bus — the phase grid a
fold is judged against (a video group at phase 8, burst/HBL at 0, the sound strobes at 2, `SINT` at 1), and the video fetch's
four-bus-cycles-delivered-as-one with the three things it costs. `references/disk-image-formats.md`
is the disk-side domain note — the five readers, the per-sector-per-track layout table with the
vendored constants, what a synthetic track may claim, and where the fuzzy mask lives — plus the recipe for
proving a reader against real files.
`references/picture-instrument.md` is how the machine's picture is turned into something comparable —
the frame's layout and the nibble scaling, the screen decode at `_v_bas_ad`, the known-pattern row
that proves the paint is the screen, what the shape of a difference means, and the determinism check.
`references/software-usage-evidence.md` is how to prove — or refute — that real software used a feature, for
every ruling that leaves a peripheral or a register block unmodelled.
`references/boot-regression.md` is the other direction — a block that *moved* the machine: parent/child boot
comparison, which goldens re-bless, `boot --trace`, and the byte-identical-but-D0-witness case.
`references/sound-notes.md` is the sound subsystem's dossier — the PSG's clock, formulas, bus and ports; the
requester/FIFO/byte-split seam; the committed stereo block and its run grain; the Microwire/LMC1992 frame and
the **datasheet-read LMC model** (the eight functions, the 6-bit 2 dB volume ladder, the two-register mute, the
6.8 nF tone corners and the selector/DMA mix); and the ownership boundary the studies settle (the counters are
the System Control Unit's; nothing of the path is in the DMA controller).
`scripts/verify-quoted-lines.py <draft> <log>…` is the mechanical check that a record's quoted rows are the
ones the log actually printed. `scripts/mutate-and-run.sh --file PATH --build 'CMD' --run 'CMD' --mutations
LIST` is the falsifier campaign: one deliberate defect at a time, each one's build and check log kept, the file
restored and its sha256 proved — the record quotes those logs, never a retyped transcript.
`references/ikbd-and-acia-notes.md` is the keyboard link's dossier — the 6850's two control writes and status
map, the character's 40 960 ticks, `GPIP4` as MFP source 6, the IKBD's two buffer depths, the three shapes a
keyboard model can take with Hatari's own header as the evidence, and the position→block table a character
resolver needs that the per-image layout data does not carry.

**MFP depth:** `references/mfp-notes.md` — Timers and events dossier (registers, counter laws, pending/IER/VR, Timer B DE edge, Timer D ruling, oracle map).

## When to use

- A `wayfinder:task` whose Scope is "build the real <part>" or "wire <part> into the machine".
- A chip's behaviour diverges from a vendored emulator's and the divergence must be adjudicated from a
  primary source.
- A format reader or image loader in `TheST.Emulator` — `references/disk-image-formats.md`.
- Not the 68000 core or its corpus (`the-st-68000-core`), and not frame-time measurement
  (`the-st-perf-measurement`).

## Rules that bite on every chip ticket

- **Work in a worktree; never in `/opt/data/the-st`.** **Run `git worktree list` before creating one**: a ticket's handoff brief is committed on that ticket's own branch, so the primary clone's `main` does not hold the file a prompt names and an `<n>-<slug>` worktree may already exist — reuse it, because `worktree add` on a branch already checked out fails, and a second tree under another slug splits the session from the brief it was handed. `git worktree add /opt/data/the-st-wt/<slug> -b
  <n>-<slug> main`, claim the ticket first, `git add` exact paths, push `HEAD:main`, then fast-forward the
  primary clone with `git merge --ff-only origin/main`. Another session writes there and a `commit -a` sweeps
  whatever is uncommitted. **The worktree's path and its branch are two different strings, and a compound line
  whose `cd` fails keeps running in the tree you were already in**: `git worktree add <path> -b <branch>`
  followed by `cd <branch-name>` lands in the *shared clone*, and the `git checkout <sha> -- <paths>` after it
  then stages that branch's files in the tree the other session is writing — the only trace is `git status`
  showing your files as `M` there. Chain every command with `&&` from the `worktree add` (or `cd` first and
  check `pwd`), and after any `git checkout <sha> -- <paths>` in a fresh tree run `git -C <tree> status
  --short`: the files you meant to take must be there and the shared clone must be clean. **A session with long gate runs and several commits rewrites history by accident**:
  `git commit --amend` replaces `HEAD`, not "the commit you meant", so after any `--amend` or `reset --soft`
  in a multi-commit session run `git log --oneline -3` and `git status --short` before moving on — an amend
  under a commit written an hour earlier silently drops it, and the fix is `git reset --soft <base>` plus a
  re-commit by path. And when a gate's wrapper ends in `grep -c '   FAIL'`, a *zero* count exits 1: read the
  `gate exit=` line the script itself printed, never the shell's last exit code.
- **The stub stays until the wiring ticket.** The real chip is constructed by the test path only, and the
  boot's digest must be **byte-identical** to the parent commit's. Prove it by building a throwaway worktree
  at the parent commit, running `boot --frames 800` in both and comparing `digest_sha256` — never by reading
  the diff and reasoning that it cannot matter. **The wiring ticket is where that identity ends**: a part
  that answers what the stub ignored changes what the guest discovers — two drives registered where none
  were — so the pair and `frames_to_desktop` move by design, and the move is posted as both pairs for the
  owner's blessing. A handoff sentence promising "a chip that answers silence must not move a byte" is
  predicting a silence the real part does not have: measure it, and correct the premise in the record
  instead of treating the movement as a defect.
- **A part a later board revision folds into an ASIC is still a chip on this model's board, and the design says which revision it is.** The blitter is a discrete `U101` on the inventory's board and inside `U400` on later CA4003290 revisions; both are real machines, so "it only copies memory, make it a subcomponent of the memory controller" is a *revision* choice, not a simplification. Folding it in shortens the grant chain to one segment, turns the 64-access phase and the DMA's priority into internal policy with nothing left to observe, and makes the part's accesses the ASIC's own timetable — no cycles modelled at all. Whatever the answer, write the sentence into the part's design note ("the combo revision exists and this model is not it"), or the question returns in six months.
- **`TheST.Machine` has no `System.IO`, thread, clock or window** (ADR 0016): the test's bytes, frames and
  registers are literals; the loader, the file dialogs and the host are `TheST.Emulator`.
- **A register the chip does not own gets a counted "not built" path, never a plausible answer.** The next
  stage's register (the DMA's counter behind the FDC's device port, the FIFO, the PSG's port A) is answered
  with the idle image, incremented in a counter, and noted on the downstream ticket — a fabricated value
  passes a digest while proving nothing, and a silent no-op looks like a bug.
- **The code is the part's state and order, never its gates.** The owner's standing rule, and the core's own
  (ADR 0015 §9–§10): match the internal registers exactly, do the operations in the same order exactly, and
  keep functions with "what it does" names "rather than reproducing the logic gate by gate". Three layers,
  only two of them code: **state** = fields with the design's names (`_vcount`, `_soundAddress`), one
  accessor per register whose access is narrower than the field; **control** = one function per decode, named
  for what it does, its branches in the equation's or table's own order, the sheet/net in a comment
  (`SourceFor(...)`, `AtSoundBoundary`); **atoms** = nothing — ten 4:1 muxes, a sense amplifier, a latch are a
  comment inside the function (`// sheet 25: ten 4:1 muxes, one select per MAD line`). The review test: a
  function must be readable without the netlist, and its comment must name the sheet or the datasheet sentence
  it implements. A `Mux41` class, a sense-amp type, or a ten-element array of address sources fails it — that
  is the interpreter returning, which §10 refuses for the control stores too. Put the test in the ticket's
  Done block, or a session lands a gate graph with a green trace and a green gate.
- **The model is the teaching artefact, and fidelity can be raised above the oracle for it.** Where an oracle
  substitutes its own mechanism for the machine's — a key event written straight into the output ring, a pointer
  delta accumulated by the host layer, a firmware's program summarised as a protocol state machine — the model
  may still be asked to carry the machine's structure: the matrix walk over its 120 cells, the port's quadrature
  pairs decoded off a Gray walk, the mask ROM's routines transposed one method per routine with the routine's
  own address in a comment. That is a **deliberate divergence from the oracle**, not a defect: record it in the
  divergence table with the instruction as its authority, say in one sentence which side is silent rather than
  dissenting, and keep the mechanism instead of its output. **Where a study of the part exists, its structure is the spec**:
  a ticket that states only the right *behaviour* is the floor — the model carries the part's own machine
  (buffer depth, reload AND, mode wiring, clock mux), each field and decode citing the study's section, the
  mode's numbers *derived* from it so a mode is a wiring rather than an `if`. Ask before widening — the dial costs code the reader
  pays for — and expect the answer as an instruction rather than a number.
- **An invariant-preserving refactor is certified by a per-decision trace, not by the boot digest.** The boot
  pair's hash says *that* something moved and never what, and it cannot see what the machine never records: a
  register nobody reads, the slot owner in blanking, the refresh row (`Ram.Refresh(int row)` is a no-op), the
  counters between records, `nextDeadline`. Before a campaign of structural alignment — renames, block splits,
  a real part replacing tick arithmetic — build the witness first: one line per wake (instant, reason the
  counter/date, published counters, `nextDeadline`, the records appended during that wake), **the reason
  recorded by the engine at dispatch rather than inferred from the log** (the resume carries it — `date`,
  `wire:<net>#<seq>`, an own write — and the engine writes it to the chip from a `partial` method, so
  Release carries neither the write nor the branch; a Debug-only sink hands the fact out once per resume,
  with no string and no allocation, because the long leg folds tens of thousands of wakes a frame), the register file
  read at a fixed sample grid, a second workload that pokes the inputs the boot never reaches, a committed
  golden with a `--re-bless` that prints its diff summary, and proof the check fails on a deliberate one-tick
  perturbation. Then each block lands as its own commit with the trace green after it. **Size it before
  choosing its shape**: a chip that wakes 38 000 times a frame writes megabytes of trace per frame, so the
  legible leg is the short *scripted* workload (its whole run is interesting) and the long boot is a per-wake
  hash chain with a line count, its first and last lines, and an automatic frame bisect. Do not trace a
  window of the boot instead: the interesting instant is usually late (this machine's desktop arrives around
  frame 574), so a traced window is either the wrong frames or a second golden to re-bless every time
  behaviour legitimately moves.
- **A ticket is a session, not a silicon block.** Count sittings, not blocks: two commits (one per block)
  plus the record is one ticket, and the campaign's closing pass — the structure, the comments sweep, the
  study's questions-with-homes table, the dated doc corrections — folds into the last build ticket rather
  than earning its own. A ticket that is one commit is too small to be worth its claim-close cycle; one that
  spans four blocks ends in a reverted tree. A plan the owner cannot read as a sequence of sessions comes
  back as "too many tickets", which is a sizing answer, not a wording one.
- **A change the existing fixtures cannot see needs a new instrument, not a bigger one.** When the fix is
  arithmetically identical on every geometry the repo currently builds (a nominal constant that happens to
  divide the period exactly), the whole existing suite is green before and after and proves nothing. Do not
  add assertions to a check whose count the handoffs quote as a baseline (89 → 96 reads as a regression at
  the next session's read). Add a `check-<name>` of its own with the fixture the change needs and register
  it in three places: the `case` in `Program.cs`, its `usage:` line, and a row in `scripts/validate.sh`. **The exception is a check the ticket names**: when the defect's fixture already lives in `check-<x>`,
  extend that one instead and state the delta and its rows in the record and the next handoff (`24 → 30`,
  which six, why the nominal fixtures cannot see them) — a count that moves for a stated reason is a
  measurement; one that moves silently reads as a regression.
- **A format reader's acceptance is a real file, not a literal you built.** A check whose containers are
  assembled from the format's own field table proves the reader agrees with *your reading of the table*:
  it stays green while the offsets are wrong, and it cannot show you the shapes the prose omits. Fetch the hard cases the vendored sources name into a **scratch cache outside the tree** (a disk image is
  copyrighted; none of it is committed), then hold the reader to two witnesses: the oracle's own readers
  transcribed into a standalone program and **byte-identical** decoding of the whole medium (`cmp`, not a
  header field), or — where no sector-image oracle exists — a **semantic** witness no wrong mapping can
  produce (real filenames, a load address, a checksum the guest verifies). `scripts/check-real-images.sh <dir>` and
  `image-report [--tracks] PATH…` are the instruments; `references/disk-image-formats.md`'s "How to prove a
  reader" is the recipe, and its §7 lists what the first real files overturned while the literal-built
  check was green.
- **One commit for the code and its check, one for the record** when the record is a design artefact (a
  limitation row, a design note). Never force-push; rebase onto `origin/main` instead.

## Procedure

1. **Read before writing**: the ticket body, the map's Notes (the non-negotiables), **the part's study section — newest commit first — and only then the design doc's relevant sections**, because a dated `Correction — ` block in a study routinely overturns the design prose the ticket quotes. The order is the ticket's own reference list, not the file tree. Note every open question the ticket leaves to a *model choice* (a power-on state, an unmeasured cadence) — those are written down, not decided silently. **Check the ticket's label before planning anything**: a `wayfinder:grilling` ticket is an interview, not a build — its deliverable is the design document plus the owner's rulings, so no amount of reading substitutes for his answer, and a session that plans code for it has mis-read the work it was handed.
2. **Grep the vendored oracle before writing code**: `hatari/src/*.c`, `steemsse-*/` for the status bit map,
   the delay constants, the command decode. Build the divergence table first; it costs minutes and it fixes
   the shape of the registers and the constants. **When the clone's copy is absent or older than the question
   needs, fetch upstream into the scratch directory and grep there** — `codeload.github.com/<owner>/<repo>/tar.gz/<branch>`
   for a tree, `raw.githubusercontent.com/...` for one file, and check the body's size before untarring
   (a 404 page is a text file, and `tar` reports it as a gzip problem; the default branch is often `main`, not
   `master`). Cite `file:line` from what you read, never from memory. The per-question file map — sample rates,
   resampling, the mono raster, monitor detect, the input sampling period — is `references/reference-emulators.md`.
3. **Claim, then worktree** (the-st-68000-core's discipline), then confirm the baseline builds and the gate
   is the one the handoff describes.
4. **Shape the chip** as a `Chip` subclass with one coroutine, registers answered synchronously on the bus
   cycle's instant, and every wake accounted for. **A part the board carries twice is two instances of one
   class whose second peer is absent, not an `if` inside one register file**: the idle answers the old stub
   fabricated then fall out of the model instead of being a special case (two ACIAs, one link in scope and one
   out of it). The mechanics — which awaiter to use, why a bus write
   cannot wake a chip that awaits a bare date, how to keep the status computed — are in
   `references/engine-seams.md`.
5. **Put the seam in the Machine, the double in the harness.** The interface the chip drives and reads (its
   pins, the revolution period, the byte under the head) is `TheST.Machine`; the synthetic drive, media or
   frame is a harness type — it is a seam, not a device, and the device's own ticket owns the real one.
6. **Write `check-<part>` as a Bench** (`Engine` + chip + double, `Engine.Add`, `Launch`, `Run(t)`), one
   printed assertion per falsifier with the measured value in the detail, `PASS`/`FAIL` and the exit code as
   the verdict. Add a row to `scripts/validate.sh` — a check nothing runs is not a test. **Recompute the
   expected value in the harness from the design document's formula, never by calling the model's own helper**:
   an expectation taken from the implementation cannot fail, and the helper is usually the thing under test
   (a check that asked the device for the instant it was asserting would have passed with the device's bug
   still in it). **Then prove the rows are falsifiers**: revert the fix's one line in the worktree, rebuild,
   run the check and paste its `FAIL` lines into the record, then restore the line before the gate. A row never
   seen red is a row nobody knows can fail, and its failure prints the pre-fix numbers that make the size of
   the fix legible. **A mutation must compile and must hit the path the row actually reads**: `if (false)` is
   `CS0162` under warnings-as-errors, so revert a predicate instead, and a mutation that stays **green** is a
   finding about the check rather than a pass — the row is asserting another path (a border assertion read the
   fence routine while the revert touched the pixel loop), so add the row that goes red before trusting the
   set at all. Run every revert from one script that saves each mutation's `FAIL` block to a file
   (`scripts/mutate-and-run.sh` is that script: a `name|old|new` list, a build, a run, one log each, and a
   sha256 that proves the file came back): the record quotes the log, and the transcript you would otherwise
   retype is the one place a wrong number gets in. A campaign that reports "restored: yes" over an empty
   sha is a silent no-op — print the mutation count it applied and fail loudly on a `old` that matched zero
   or two places, or the whole loop proves nothing. **Keep `|` out of an anchor**: the list is
   `name|old|new`, so an `old` containing `||` splits into extra fields and the mutation reports "matched 0
   time(s)" — a void campaign that reads like a code problem, and the fix is a shorter anchor that spans the
   operator instead of quoting it. **A *trap* inside a repair is a falsifier by the same method when no check row covers it**
   — the sentinel that clears a stale deadline, the remainder carried in a field instead of declared local:
   revert that one line, rebuild, run the witness, and quote the trace's own divergence (`bexp: none →
   704721`; `513486 → 513485`, drifting a tick a period). There the golden is the instrument, and a trap whose
   absence nobody measured is a comment rather than a proof.
7. **Build Debug and Release**, run the check, then the gate, and quote the run stamp. Release catches the
   `#if DEBUG` boundary; the chip's counters that the harness reads must stay unconditional. **A per-frame pass
   that writes tens of thousands of words belongs in a `Span.Fill`** — a scalar loop over a frame's raster is a
   measurable share of the 11 ms budget the gate measures, and the fill is one line. **And run the gate last, on
   the tree you will push**: an edit made while it runs — even a comment — leaves the stamp describing a tree
   nobody has, and a rebase after it means running the gate again rather than quoting the earlier run. A
   **record-only commit after the gate** (FINDINGS, a design note, a handoff) is the one exception: prose
   cannot move a row, so it may land after the run, and the ticket's record says which commit the gate was
   quoted on — anything that compiles, `docs/` prose included, forces the re-run. **And when you must change the tree mid-run, prove the gate is dead
   before touching a file**: `pkill` on the command that launched the gate kills the wrapper shell and leaves
   the gate's own children running, so the `PASS` you read later describes a tree that moved under it — kill
   the process group, then `pgrep -f validate.sh` until it prints nothing, and treat any run you interrupted as
   **void**: do not quote its verdict, its row count or its frame time, however green it printed. A void stamp
   is pruned rather than kept — delete its gate artefacts (`boot*`, every `check-*.log`, the build logs) and
   keep only what was produced *after* the tree settled (the mutation logs, the corpus), because those are
   what the record cites — and its tree-state line names the dropped stamp and why. A `before` figure lifted
   from a mixed-tree run is worse than an empty cell: delete the cell.
8. **Record** the way the map's protocol asks: resolution comment (result, test output, the oracle
   comparison table, the model choices), close, one line on the map's *Decisions so far*, and a comment on
   each dependent ticket saying which blocker is gone and what it now inherits. Then **stamp the handoff you
executed** — a `> **EXECUTED — <ticket> is CLOSED**` block at its top naming the commits that landed it, the
   run stamp and where the record lives (the closure comment) — and write the successor's handoff in the same
   session, while the counts and the gate figure are still on screen — **but `ls /opt/data/handoffs` first**: a
   parallel session's finish sequence routinely writes the successor's brief, and the stage still free is the one
   a second session takes (`references/ticket-handoff.md`, "Before writing it"). The stamp is a step in the finish
   sequence, not an optional flourish: a closed ticket's kickoff prompt is otherwise indistinguishable from
   work to do, and a session that reads its own handoff and forgets to stamp it hands the next one exactly
   that confusion.

## Pitfalls

- **The picture is not the screen until you prove it is.** `VideoBase` masked `0xFE` on all three
  latches and lost `A16` for months: TOS wrote `$0F`/`$80`/`$00` for `_v_bas_ad` `$0F8000` and the
  Shifter fetched `$0E8000`, 64 K below the desktop, so every frame the `Frame` instrument handed out was
  garbage — and no gate row saw it, because `check-video` builds its own screens instead of reading the
  boot's. Before any pixel comparison assert `SystemControlUnit.VideoBase == PeekLong(_v_bas_ad)`; a
  picture that "looks like a pattern" is usually the fetch reading the wrong 32 K, not a drawing bug.
  **The row that settles it is `check-picture`** (#178): a known four-plane pattern at two bases, then
  every window pixel of `Video.Frame` against the RAM bit it comes from — 128 000 pixels, and it is the
  only row that reads the boot's own bytes.
- **A wire two drivers share is an answer, not an instant.** `MD0–MD15` is the **data bus**: the video
  fetch writes four records per group, and so does every CPU read and every interrupt acknowledge. A
  consumer that reads "the last N records at or before this instant" (`IndexAtOrBefore(instant) - 3`)
  picks up whatever the guest was reading in the same 500 ns — measured 29.8 % of a desktop painted from
  another record's data, stably, and *different between two trees that differ only in how much the guest
  reads*. Anchor on the record's **sequence** (`ValueLog.IndexBefore(groupSeq)`), which is exact because
  the producer writes its payload and then the marker in one step. When one tree's picture and another's
  differ with zero register writes at the block, this is the cause before "the guest draws differently".
- **A byte write reaches a chip with its byte on both halves of the bus; a decode that takes
  `writeValue` as if the CPU duplicated it drops every even-lane write.** `Bench.Write` hands
  `Register` an already-laned value, so the harness rows stay green while a real 68000 `move.b` to
  `$FF8A3C` (even) lands nothing and `$FF8A3D` (odd) lands. Form `(v & 0xFF) * 0x0101` in the decode
  branch, like the palette latch; a chip without A0/UDS/LDS takes the word and lane-selects reads (even
  high, odd low). The row must execute a machine program, not a direct call.
- **An idle EmuTOS boot never starts a blit, so it cannot witness one.** `has_blitter` and
  `blitter_is_enabled` both read 1 after the desktop is up (detection is `check_read_byte($FF8A3C)`;
  `Blitmode(1)` comes from the INF's `#E` default), yet `Blitter.Transfers` stays 0 and the block sees
  exactly **one** register access — the detection's read. The desktop enables the blitter *after* it has
  drawn itself and its icons (`desk/deskmain.c:2063`, `app_blddesk`/`cnx_get` before it) and the event
  loop makes no raster op. A blitter ticket whose witness is `BUSY`/`BINT` non-zero needs an
  input-driven redraw (a window move, an icon click), not a longer boot.
- **A value that takes effect "at a boundary" is two states, and a predicate is not a detection.** A memo
  sentence like "the frame base and top can be written at any time; their values only have effect at frame
  boundaries" is a double-buffered register pair: the bytes software writes and the pair the machine walks.
  Build both, latch the second at the boundary, and let the boundary's own predicate read the *effective*
  pair — reading the pending one makes a mid-frame write move the frame in progress, which is exactly what the
  memo forbids. **The predicate is a property (evaluated continuously, and a design may even hold it true
  while the block is disabled so that pre-enable writes are immediate); the *detection* needs the clock that
  moves the state** — the granted slot, the enable edge — because firing on a continuously-true predicate
  loops for ever on a degenerate configuration (`top == count` at reset) and pulses an interrupt nobody
  scheduled. And the check needs a *control run*: the same script without the mid-frame write, whose boundary
  instant must be the one the written run produced. That one row is what proves the latch, and it is the row
  that fails first when the effective pair is read as the pending one (first boundary 850 → 1362).
- **`Complete(instant)` does not wait.** An oracle whose refusal happens in a *later* state (Hatari's Write
  Track checks WPRT on the index, not at the command's start) needs a `await SettleAt(thatInstant)` before
  the `Complete`, or the model refuses immediately and the BUSY window is wrong even though the status is
  right. Test both halves: BUSY before the instant, the status after it.
- **A completion instant computed before the command's last wait is in the past, and a wire write makes the
  engine say so.** A seek that stops at a sensor and reports the *previous* step's instant is invisible while
  the completion only sets a status bit; the day that completion raises an interrupt line, `Complete(end)`
  back-dates and the Debug assertion fires (a write dated before the batch being drained). Set the completion
  to the instant that was actually observed, and expect the check around it to need the same base — a row
  whose arithmetic counted from the spin-up's end while the code's first pulse is `start + rate` was green
  against the stale instant and red after the fix: correct the row and say in the record why it was wrong,
  never quietly.
- **A chip that awaits only a date can never be woken by a bus write.** Its registers are answered
  synchronously, so the write has no chance to arm a wake. Give the chip an internal channel it *writes* and
  *subscribes to* — the command/register log — and every wait inside a command becomes
  `WaitFor(date, thatChannel, seq)` so a force-interrupt or a new command preempts it. Details, and why an
  `Anchor` cannot serve (anchors do not fire subscribers), in `references/engine-seams.md`.
- **`Engine.Run(t)` leaves `MachineTime` at the last instant that was actually drained, not at `t`.** Date
  every register access at `Math.Max(at, Engine.MachineTime)` and drain after it, or the chip's reaction is
  queued for an instant nobody asked for.
- **A bench must drain the instant *before* the access, or every exact-instant read is one event stale.**
  The `Bench.Access` in `references/engine-seams.md` reads the register first and runs after; at exactly a
  load instant the chip has not been resumed yet, so a data read answers the previous byte and a status read
  the previous level (a seven-byte reply read back `$FC $FC $00 $31 …` and looked like a shifted model).
  `Run(at)` → the register access → `Run(instant)`.
- **An `Advance` inside a wake overtakes records the chip has not drained, and the engine then skips them.**
  `FireSubscriptions` drops a subscriber whose `From` — the chip's clock when it armed — is later than the
  record's instant, so a command landing one tick into the chip's internal 10 µs `Advance` waits for the next
  real wake: measured as a reset consumed 1 360 ticks late, with the reply order inverted and every assertion
  about its instants failing for reasons that look like the parser. Model a two-sample read (a debounce) by
  applying the input log up to `start + delta`, never by advancing the clock.
- **A per-byte wake is the forbidden shape.** Derive the byte index from `(now − transferStart) / byteTicks`
  and compute `DRQ`/`LOST` from the positions; the command then needs a handful of wakes, not 512. **The other
  bound on the same rule is the bus master's: one suspension per bus cycle.** A part that *takes the bus* is
  resumed at each access, because an access is 16 ticks — one internal slot then one external slot — and a
  computed region longer than that straddles a slot the video fetch, the sound path or refresh owns, landing
  their records late; the byte position inside an access is still arithmetic. Neither "one wake per byte" nor
  "one resume per 64-access window" is the shape: the machine's own quantum is the bus cycle. **The video
  fetch is that rule's one declared exception** — four bus cycles delivered at one instant — and it is
  legitimate only by the slot grid (no other chip's date can land inside a group), never by "there are
  buffers on both sides"; quote its costs instead of calling it equivalent — a torn group (≤ 12 px), the line's preamble, and
  the palette write's per-group quantisation, which is **not** a small residue: software changes a colour
  every 4 pixels and this model cannot render that class at all (`research/palette-per-scanline.md`).
  The four dates must be **derived** (`group − 48, − 32, − 16, 0`) or scheduled as four wakes (+12 000 a
  frame, ≈ +1.8 ms); they can never be *stamped* into the past, because a wire's instants must be
  non-decreasing and the CPU's own `MD` reads already sit inside that window.
  `references/bus-ownership.md`, "The video fetch".
- **A status bit that can be recomputed must be recomputed** from the phase, the transfer position and
  the drive's levels — a stored `BUSY`/`DRQ`/`LOST` drifts from the position the moment a poll loop is
  late. Only the datasheet's *result* latch (record-not-found, seek error, CRC error, record type) is held.
  **And bound the position by what the transfer actually is.** A read's byte clock carries the record's two
  CRC bytes — nobody is meant to take them — so a rule that counts them (`index > served + 1` against a
  514-byte transfer) answers `LOST` on *every completed command*, and a guest that maps `LOST` to an error code
  refuses data that arrived intact. Use the chip's own transfer record's bound (`Math.Min(bytes, DataBytes)`),
  and pin both ends in the gate: all bytes served answers `LOST` clear at completion, a probe that takes one
  byte late answers it set.
- **Never run a command to its completion before sampling its stream.** A data-register read after `BUSY`
  falls answers the last byte (`TransferIndex` clamps to the transfer's end), so `Run(completion + 1)`
  before the first sample makes every byte identical and the failure reads as a media bug. Sample at
  `start + k × byte`, then assert the end and the status after the last sample.
- **`long.MinValue` as an "never written" sentinel overflows the comparison**: `instant − long.MinValue`
  wraps negative and every read looks stale. Guard `value != long.MinValue` before subtracting.
- **`TreatWarningsAsErrors` is on**: a private field that is assigned but never read (CS0414) fails the
  build. Expose it as a property the test can read, or delete it — do not `#pragma` it away.
- **A file-wide `#if DEBUG` makes every `#`-leading line a preprocessor directive**, indentation
  included: a comment header built as a raw string (`# the-st — …`) builds in Debug and fails in
  Release with CS1024 on each of its lines. Assemble such headers from ordinary string literals in any
  file whose body is conditionally compiled.
- **A harness driver that issues a word access to an odd address writes the neighbour, silently.** The
  bus carries no address bit 0: an odd address is a *byte* access with the lane in the control word
  (`control |= 0x0001`, size clear) and the chip puts it back with `| (lane & 1)`. A word write to
  `$FFFA1D` reaches `$FFFA1C` — the MFP's register file never changes and every counter assertion
  still passes.
- **A harness driver walks its script with a live enumerator: staging a step after the run began kills the
  coroutine and every later step silently never runs.** A scene is built before `Launch`; a `Write`/`Read`/
  `Pin` staged afterwards throws `Collection was modified` *inside* the async loop, which nobody awaits, so
  the check reports the state it would have had with none of those steps — the failure reads as a model bug
  (a register that never changed, a counter that never moved) and the fix looks like finding a logic error.
  Stage everything up front and `Run(t)` as often as the row needs; assert the reset state from the
  constructor, not from a run. Same family: a `Bench` that adds its chip after `Launch` (the pitfall above),
  and a check whose expected value is sampled through a run it then extends.
- **A harness chip must be `Engine.Add`-ed before it can suspend**, or it holds a date the engine
  counts and no chip claims: assertion 2 fails at the first batch with "the engine counts 2 held
  date(s); 1 chip(s) hold one".
- **The witness's instrument is `check-scu-trace` / `check-mfp-trace`; its protocol is
  `design/chips-silicon.md` §2.** A scripted trace (a committed golden, `--re-bless` the only way it
  changes, printing lines moved / fields moved / first divergent instant) and the boot's per-wake hash
  chain with a frame ladder for the bisect. **A golden's sha256 is over the trace's text, never over the
  gzip** — a deflate stream is an implementation's business, so hashing the container turns a compiler
  upgrade into a forced re-bless; the gzip's byte size is a reading printed beside it, never a verdict.
  **The authority is split**: instrument goldens are the session's to re-bless, the boot pair the owner's
  unless the handoff reserves both; with no answer leave goldens/`EXPECT_*` untouched and quote shas and
  re-bless commands. A block that
  moves it posts both shas, the word counts and `frames_to_desktop` before asking, **measured on the tip you
  are about to push** — a pair taken before the last rebase describes a tree nobody has, and a blessing then
  names a commit the owner never saw. Re-read the tip's own `cpu-shape-check.sh` first: a peer may already
  have re-cut the pair, and a later placement that "moved nothing" is the other session's sentence to verify,
  not to assume. A block that
  legitimately moves behaviour asks for the re-bless *first*; the scripted legs do not move when the CPU
  does (they never launch it), so a chain that moves alone is the CPU's change, not the chip's. **And the pair
  and the chain disagree by design**: the pair folds the *record stream*, the chain folds the chip's *state*,
  so a repair that changes state without emitting a record moves the chain and leaves the pair byte-identical.
  Quote both sentences ("the pair did not move; the chain first moved at frames (1, 3]") and never read "the
  digest is unchanged" as "nothing changed" — nor the reverse. A **schema change** is the third instance:
  adding a field to the trace line re-blesses the scripted golden and moves the boot chain with the wake count
  *identical* — quote it as "41 212 wakes → 41 212, the ladder first moved at 1" and not as a behaviour
  change. **A record's payload is the fourth, and it is the one that reads like a mystery**: changing the
  *value* an anchor carries (a counter's real row instead of a line index) moves `run.digest`/`run.stream`
  with every count identical — same records appended, same batches, same instructions, same desktop frame —
  so quote the counts beside the shas and say "232 anchors' payload, no record added or removed". **A load's
  answer is the fifth, and it moves `instructions` by a fraction of a percent** — stopping a register from
  answering a fabricated idle image (`0xFF` from the unclaimed-address fallback) and answering the real one
  (the reset state, `0x00`) moves the records *and* the run by one instant, because the guest reads that byte:
  466 instructions of 4 152 459, one more batch, the same desktop frame, pops and bus cycles. Do not write
  "payload" for it. `boot --trace` names the whole disagreement in one hunk, and its shape is the diagnosis:
  **the same PC, the same opcode and the same registers with only SR's interrupt mask apart is an interrupt
  accepted on one side of a tick, not a branch the guest took** — read the mask bits, name the routine the PC
  falls in (`roms/<tos>/<image>.sym` gives the nearest symbol below it), and quote the tick. And **a
  removal re-blesses the other chip's goldens too**: the trace line's reason column carries the bus record's
  `seq`, so one fewer record renumbers every later wire wake and moves `mfp-scripted` for a change that is
  not the MFP's — measure which legs move before claiming the change is one chip's.
  **A dropped store that starts landing is the sixth, and it is what a defect's fix produces**: a register
  whose store fell off the end of its array records nothing, so the fix adds **one** record — `run.stream`
  differs in exactly one word (the batch that holds it) and `run.digest` from that batch on, because every
  later record's `seq` shifts; the counts, the desktop frame and `pops` stay identical. **Count the differing
  `run.stream` words before naming the cause**: one word is a record added or removed, a run of words from one
  batch is a payload that moved. Isolate it by suppressing only the new emission (guard the `Anchor` on the
  index the store now reaches) — the parent digest coming back **byte for byte** names both the record and its
  cause in one run. A handoff that predicted "no pair movement" for that step is then wrong by construction,
  not the fix: say so in the stamp and the ticket instead of asking for a blessing as if a behaviour moved.
  **And a wake added with no record still moves `run.digest` alone** (`run.stream` byte-identical — the fold
  counts batches, empty or not), so "display state, no record" is not "no pair movement": paint a border's
  rows from the wakes that already exist rather than giving the chip a per-line wake of its own.
  **A golden on `main` can already be red for a peer session's movement** (a CPU placement landed without its
  boot chains re-blessed): build the parent commit in a worktree and run the row there first — the difference
  between "my diff moved it" and "I inherited it" is one boot on the parent tree, and re-blessing someone
  else's movement without saying so is a record that reads as yours.
  **Re-bless last**: bless the goldens after the trace format is final, never between two edits to it,
  and re-run the instrument's own check (no `--re-bless`) before committing the bless — a golden blessed
  mid-edit keeps a sidecar sha nobody can reproduce, and the gate's own row is what finds it.
- **An absence probe's address is not in the trace, and "this range is empty" is a claim to test.**
  Moving a deliberate fault probe from one refusing address to another leaves the scripted golden
  **byte-identical** — a trace line carries the answer, not the address — while moving it to an address
  some decode silently answers adds an `MD` record and renumbers every later `seq`. So the golden's
  movement is the answer to "was the new address really undecoded", and a probe that moves nothing has
  proved it is. Choose the address from the decode's extents, never from how much it looks like an
  address: the Shifter/DMA window reaches past `$FF9000` (so `$FF8C00` answers), and the I/O page's
  first refusing stretch above the ports is `$FF9600`.
- **A member named `…Digest` fails the gate's release row, not the build.** ADR 0008's row greps the
  Release assemblies for `Digest` (member names live in the metadata as ASCII) and `ASSERTION` (literals,
  UTF-16), so a new instrument with a `Digest(...)` helper — in the check *and* in its reporter — turns a
  green check into a red gate row that no build error warned you about. Name it `Fingerprint`, or put it
  behind `#if DEBUG` the way the run artefacts are, and grep both assemblies' Release output before the
  gate rather than after it.
- **A `validate.sh` step line is shell, and `set -u` makes `$FF8000` an unbound variable.** A step or `ok`
  string that names an address — `step "sweep $FF8000–$FF8265"` — kills the script the moment it reaches that
  row, after the rows above it have already printed; the gate looks like it stopped mid-run and the new rows
  never execute. Escape it (`\$FF8000`) or keep the address out of the quoted text, and run `bash -n
  scripts/validate.sh` plus a `grep` for a bare `\$[A-Za-z_]` in double quotes before the run, not after it.
- **An operand a stub ignores is an address map nobody tested.** The stub being replaced answers every
  access out of one flat register file, so the decoder feeding it was never differentiated — and an
  `index & 0x1F` re-indexed by `& 3` put the track register's address on the sector register, which no
  check could notice because the stub ignored the index. Before wiring a real part behind an existing
  decode, write the part's own address map beside it (its register list, its aliases, which chip owns each
  address, the order each multi-byte register is written and read back), assert every alias, and expect at
  least one address to be wrong.
- **Never run the gate in the shared tree** while another session builds there, and expect a red wall-clock
  row (G8) to be *their* load: prove it by building Release in a worktree at the parent commit and
  alternating three boots each, then quote both series **with the load average you measured them at** — a red
  row beside a red parent at the same load is the host, not the change. **Before blaming either, read
  `pops_per_frame` and `bus_cycles` in `run.state`: pops track bus cycles at a fixed ~2.5, so a landing that
  only makes the *guest* work harder (an honest poll loop instead of an answered one) moves G8 with no
  emulator regression at all** — `pops/bus` unchanged plus a higher `pops_per_frame` is the guest's bill, and
  it is reported as such, never as a cost the landing added (#140: 34 335 → 40 487 pops a frame at 2.49 →
  2.46 pops a cycle, i.e. the guest's 1 300 extra poll iterations a frame). **A red *rate* row (G5) is not
  evidence about the machine either — census the chip before believing it.** G5 samples at the harness's
  slice boundaries (`Ticks.Frame` = 20.000 ms) while the model's frame is 313 lines × 2 048 ticks = 20.032 ms,
  so a window's 20 groups can be cut at either edge and the same tree, same `run.digest`, read 4 000 in one run
  and 3 990 in the next. Settle it with a census inside the chip: reset counters at the VBL branch and print
  windows / DE records / groups per machine frame — it read 200 / 400 / 4 000 every frame for 601 frames, the
  SCU was innocent, and the fix was the row's denominator (elapsed time in machine frames) and its tolerance.
  Do not soften the budget, and do not
  "fix" a row that is not yours. When the load clears, re-run the row and record the clean series as a
  follow-up. **Quote every attempt, red and green**, with its stamp and the `date`/`loadavg` sampled beside
  it: a record that names only the passing stamp leaves the red run directory unexplained for the next
  reader, who cannot tell it from a regression — the same tree reading 11.69 / 11.18 / 10.66 / 10.41 ms across four runs is the evidence, and the passing one is not more true than the others. **And describe the series as it actually ran**: three runs of one tree followed by three of the other is a *sequential* series, not an "alternating" one, and each run's own `loadavg` belongs in its row — a parent measured under the heavier load and still slower is the stronger evidence, while a record that calls a sequential series alternating has to absorb the correction as a dated addendum rather than an edit. **A red row needs no culprit, and naming one you did not sample is the error to avoid**: a chip
  that is not yet in `Machine` cannot move the boot, and G8 on this host reads 9.3–10.1 ms for byte-identical
  code, so "the other session's batch" is a guess unless `loadavg` was sampled *during* that row
  (`runs/<stamp>/g8/run.state`'s mtime dates it). "Marginal and unattributed" is a defensible sentence; a
  retraction comment under it is not a good artefact. **A brief that predicts a red row and meets a green one
  still gets the parent series**, and the record says in one sentence that the prediction was wrong: a green
  row beside a green parent at the same `frame_n` is the measurement, and skipping the series because the row
  passed leaves the next reader with no band to compare a future red against.
- **A wake input is not free on a chip that wakes tens of thousands of times a frame.** Wiring a new wire
  into the busiest chip's coroutine (#163 put `RDY` and `BG` into the System Control Unit's `WaitFor`)
  cost **+1.2 ms a frame** — about 0.6 ms per extra input, 24 ns a wake — because every resume
  re-registers every input it waits on. The fix is a **subscription guard**: publish the state that makes
  the wire possible (a FIFO, a `BUSY`), subscribe only while it is published, withdraw it when it is not
  (`SystemControlUnit.ArmBurst`/`DisarmBurst`). That is exact rather than approximate — an unarmed wire
  cannot be driven, so no state, output or later sample changes — and it is #162's own argument for the
  BUS CONTROL guard. Measure it with **alternating Release pairs on the parent and on your tree**: this
  host drifts a millisecond between neighbours and throttles after ten minutes of gates, so a lone red
  G8 says nothing and a lone green one proves nothing either. And a gate whose G8 runs last is measured
  hot by construction — quote it beside the parent under the same load, or re-run it after a rest.
- **The shape check builds the parent with the *child's* harness copy, so a landing that adds a harness file breaks G8's A/B.** `cpu-shape-check.sh` copies `tools/validation-harness/*.cs` over the parent worktree so both sides of G8 are one instrument; when that copy will not compile (the new row names a type the parent's machine lacks — a new `TheST.Emulator` namespace, say), the fallback's `git checkout -- tools/validation-harness` restores the tracked files and **leaves the added one untracked**, so it fails identically and the row reads "no Release binary — the build failed". It needs `git clean -fdq tools/validation-harness` before the rebuild; prove it in a parent worktree (copied harness → 2 errors, after the clean → 0) rather than re-running the whole script. **And a bless's dated paragraph quotes the folds' first differing *batch*, not only the counts**: `validation-harness diff --a <parent run dir> --b <child run dir>` prints "FIRST DIFFERENCE at batch 92,169 of 30,768,637" with both batch windows, and "the stream is byte-identical; the same instant, a boundary 24 ticks shorter" is the sentence that says *when* the chip is where — a digest-only movement with every count identical is exactly that shape.
- **A fresh worktree checks the ROMs out empty (0 bytes) and the harness then refuses the image by
  sha256** (`boot FAILED — roms/emutos-1.4/etos256uk.img is not the image the manifest names`). The ROMs
  and the corpus are environment, not content: `cp -a /opt/data/the-st/roms/. <tree>/roms/` (there is no `rsync` on this host) and **all three** git-ignored
  links — `tests/680x0/mame`, `tests/680x0/full`, `research/vendor` — before the first `boot` in a new tree.
  The corpus symlink is the one a kickoff block forgets: the checks that read the full corpus or a vendored
  source fail on a missing directory before any of the ticket's own rows run, and the failure reads like a
  broken check rather than a missing link.
  **The `research/vendor` line is a *worktree* line, and it is a loop in the clone.**
  `ln -s /opt/data/the-st/research/vendor research/vendor` pointed at the clone itself turns the path into a
  self-link — `ls` answers `ELOOP`, nothing can resolve it, and a tracked one landed that way once (swept in
  by a `git add -A` under an unrelated subject) so every fresh checkout carried a path no clone could open.
  `.gitignore` now carries `/research/vendor`: create the link only inside a worktree (whose `research/vendor`
  is the clone's directory), never in the clone, and `git add <exact paths>` rather than `git add -A` whenever
  untracked convenience links sit in a tree. A clone that already holds a real directory where the index still
  carries the old symlink will not fast-forward until `git rm --cached research/vendor` drops it from the index.
- **A bus master's tenancy is the acknowledge, not the request.** `SourceAt`'s external select is
  `!BGACK` (the net, any driver), so the slot answers whoever holds the bus; a term that reads the
  request (`!RDY`) is right only while the transfer is performed behind a silent `BR` — which is what
  #163 retired.
- **A stopped part's bus service is not deaf to its interrupt pads.** The wait a stopped CPU arms while it
  grants and releases the bus must carry `IPL` beside `BR`/`BGACK`: a HOG master that owns the bus for a whole
  full-screen blit holds the microcode asleep for 512 000 ticks, and a wait armed on the two grant nets alone
  sleeps through every interrupt record the pads carry — measured as two samples 512 000 ticks apart with 254
  records and no wake between them. The next sample then reads the wire's log back to the *previous* sample's
  instant, a cursor the ring overwrote long ago, and the scheduler's rule 3 fires at the sampling site
  ("a sample at 2081 is below the window (oldest held 227360, 221 overwritten)") — which reads as a bug in
  `SampleIpl` and is a missing wake lane two methods away. Return from the service loop when a pad record
  arrives, so the outer loop samples `INL` at the instant the pads moved and the request waits for the bus:
  that is what the die does, the edge latch being set by the transition rather than by the boundary that would
  have taken it. The general rule is the arm, not the instance: **a suspended part's wake set is every wire it
  can observe, not the handshake it happens to be serving.**
  **Diagnose this class with an environment-gated probe inside the part, not by reading the sampler.** A
  `Console.WriteLine` behind `ST_…_PROBE=1` printing `(sampledAt, previous sample, log count, oldest, newest,
  clock)` at the sample, one run of the failing check alone, two lines of output, then delete the probe before
  the commit — the alternative is guessing at a path that is correct in every other scenario. **And read the
  throw's own `file:line` before blaming the argument**: an assertion's instant can belong to the *previous*
  sample's cursor rather than to the parameter at the top of the frame, and the two call sites sit lines apart
  in the same method. A bisect over the last few commits tells you whether the sampler or the wake set is the
  newcomer: the commit that first trips it is the one whose new reader made the older deafness visible.
- **A cursor a chip polls is a reader too, and assertion 8 on a *cursor* names a different site from one on a
  sample.** A chip that counts a wire by cursor (`IndexAfter(_busSeq)`) is exact only while the ring has not
  overwritten it, and an idle part is precisely the reader a 256-record ring outruns — measured 301 645 records
  behind at the first blit after a long quiet stretch, because the loop drained the bus log *before* the command
  that would have re-anchored it. Read the throw's own `file:line` before moving anything: `OnAsked` is a wake set
  that omits a lane (re-anchor the sampler's cursor at the instant the pads moved), `OnCursor` is a drain ordered
  before the event that opens the window. Fix it at that event — the `BUSY` write opens the blitter's window, so an
  idle part's stale cursor is a number the next start discards — and never relax the assertion.
  `references/bus-ownership.md`, "The window's cursor".
- **A branch left unlanded because its witness failed is frozen evidence, and the tickets filed beside it may have
  fixed the very symptom.** Before explaining, re-planning or dismissing such a branch, cherry-pick *its own* commit
  onto the current tip, rebuild and re-measure the witness and the counters: a picture that differed because the
  paint read the data bus, or a boot window that ended before the desktop painted, is another ticket's defect, and
  the branch's own record still describes the tree it was measured on. Expect it **unmergeable** — it usually
  carries a fix `main` has since taken by another route, so its slice is a cherry-pick and its numbers are a
  re-measurement, never the old table. Recommending from the branch's record alone is recommending a tree nobody
  can build. And when the slice turns out to need one line of its own to run at all (a latent window bug the
  feature makes reachable), that line is a defect fix in the landing, not a behaviour change to bless.
- **A row judged by a constant the owner re-cut is red at a rule that no longer exists, and the gate is the
  owner's to run.** Between your base and `origin/main` a peer lands the threshold itself — a budget in
  `scripts/validate.sh`, `G8_BUDGET`/`G8_FRAMES` in `scripts/cpu-shape-check.sh` — and a red row quoted from the
  earlier tree then argues with the tip: diff your base against `origin/main` for the *rule* before writing the
  sentence, re-read the row on the rebased tree, and name the commit that moved it. **And a session runs the
  gate once, on the tree it pushes; a second run — or a re-run to bless a new pair — is asked for and awaited,
  never assumed.** A bless is not a gate: it is the pair's two constants in `cpu-shape-check.sh` plus a dated
  paragraph above them (the cause, the counts, the first differing instant), measured on the tip being pushed,
  and the word that closes it is the owner's.
- **`main` moves under a growing repo.** Fetch → rebase → gate → push immediately. If the push is rejected
  and the intervening commits touch none of your files, re-run the cheap rows (`check-*`, the boot digest)
  rather than the whole gate, and say which commit the full gate was quoted on. **Classify what came in
  before deciding** (`git diff --name-only <your-base>..origin/main`, then `--stat` on any `.cs` hit): a peer
  commit that only edits an XML comment in compiled code still changes the tree the gate's evidence covers,
  and the cheap rows do not read it — re-run the full gate, or quote the earlier run and say in the same
  sentence which peer commit landed after it and why it cannot matter. **And after the rebase, prove the
  build consumed the peer's file**: an incremental `dotnet build` legitimately finishes in under a second, so
  check the peer's new symbol is in the assembly (`strings <assembly> | grep -c <NewType>`) before running
  the gate — a green verdict over stale binaries is a verdict on a tree nobody pushed. **The rebase is where a two-session day
  collides on prose**, not on code: the peer rewrites the same sentence in `scripts/cpu-shape-check.sh`, the
  design doc and the contract ADR, so resolve toward *upstream's* paragraph and re-add yours once the numbers
  are measured — in a rebase `git checkout --ours` is the branch you are rebasing onto, not your commit, and
  resolving toward your own text drops the peer's pair and reddens their row. And `git rebase --continue` with
  no editor on this host stops at `Terminal is dumb, but EDITOR unset`: run it as
  `GIT_EDITOR=true git rebase --continue`. **The one collision that is code rather than prose is the harness's own
  tables**: `tools/validation-harness/Program.cs`'s `case` list (each entry an `#if DEBUG` / `#else` / `#endif`
  triple) and `scripts/validate.sh`'s step rows, where two sessions adding a check both land — a hunk-level
  resolution welds one session's `#else` onto the other's `#endif` into a block that compiles in Debug and fails
  in Release. Take upstream's file whole (`git show origin/main:<path> > <path>`) and re-apply your two
  insertions, then `bash -n scripts/validate.sh` and build **both** configurations. **And a rebase rewrites the
  shas your own briefs and chapters quote** — the stamp, the successor handoff and any `path:line` pin name
  commits that no longer exist, so a small `docs:` commit after the rebase updates them, and the gate quoted is
  the run made on the rebased tree: a stamp naming a pre-rebase run describes a tree nobody has. **And keep the
  gate's stdout somewhere that survives** — inside `runs/<stamp>/`, never a scratch cache (this host prunes it,
  so a running gate keeps writing to a deleted file) — and read the log's own `exit N` line as the verdict: a
  long gate can die mid-run (a host reboot, a killed session, a peer's gate on the same host) after printing
  every row it reached, and a process-completion notice is not the gate's.
- **A digest belongs to its command, and a handoff quotes the one it ran.** `runs/<stamp>/boot.log` and
  `runs/<stamp>/boot-g1a.log` hold different `digest_sha256` for byte-identical code — different frame counts,
  therefore different streams — so a handoff's headline digest can disagree with the file you compare against
  and neither number is a defect. Compare like for like: `cmp` the same artefact path in the baseline run
  directory (a 127 MB `run.digest` compares in a second), and when the handoff's figure matches a *different*
  command's file, say which command it came from in the record instead of writing "the digest moved".
  **And a handoff's pair can be superseded by a later blessing of the same counts**: a sibling campaign
  landing after the handoff was written re-blesses the shas while every count (instructions, bus cycles,
  pops, desktop frame) is identical — read `scripts/cpu-shape-check.sh`'s `EXPECT_DIGEST`/`EXPECT_STREAM`
  before quoting the handoff's pair, measure the tip, and name the landing that moved it.
- **A harness scenario's bus write lands at the System Control Unit's instant, not the harness's.** The SCU
  answers a cycle "at the instant this chip is actually awake" (`SystemControlUnit.Run`), so a step asked for
  at tick *t* reaches the register file ~24 ticks later — measured, and enough to make an absolute
  `t + period` expectation wrong while the period itself is exact. So a check that drives a chip through
  `MFPCS`/`bus` asserts **periods, deltas and the formula**, taking the running deadline the model already
  recorded as its base (`cexp == armed`, then `armed + Ticks(2 × 64)`), or the window the harness scheduled
  the write in — never an absolute instant computed from the harness's own `t`. A chip bench that calls the
  part's register method directly would be exact, but it loses the SCU's decode and the DS-cycle claim.
- **`Anchor` re-keys the channel by chip id, and internal logs are 256-record rings.**
  `Engine.AppendAnchor` writes to `Channel(Internal, (chip.Id << 8) | (channel.Id & 0xFF))`, so
  `Engine.Log(Channels.Register)` is always empty and a probe for one chip's anchors must build that key; and
  a probe that boots more than a frame or two finds the window already overwritten (report the count, not an
  absence). Also: a check class with a method named `Channels()` shadows the `Channels` type for everything in
  that class (CS0119 on `Channels.Register`) — name the entry points `RunChannels`/`RunCorners`.
- **The oracle is not the authority.** Record every divergence with a verdict and the source that settles
  it; a match proves agreement with that emulator, not with the silicon. The four questions that settle one,
  and `references/wd1772-notes.md`'s table as the shape: below, "Adjudicating an oracle divergence".
  **A green existing check is not evidence either**: audit its expectations (a latch row can assert a
  constant count over ≥9 timer counts; a pending row can omit the IER enable) and write the CPU-facing
  witness from the datasheet and both oracles. Assert a confirmed scope ruling as `ok` + `note` (never a
  red row); when both oracles agree on an approximation, check the datasheet first.
- **Never state what the oracle does without opening its file first.** A divergence table or a check header
  written from memory is a fabricated finding, and a wrong comparison in a header is worse than none because
  the resolution comment quotes it. Cite the symbol beside the behaviour (`FDC_IndexPulse_CheckUpdate` gates
  the index on `MOTOR ON` + `DiskInserted`; `FDC_DELAY_IP_SPIN_UP` = 6) — a claim you cannot point at a line
  for does not go in the record, and "the emulator free-runs X" is exactly the kind of sentence to verify
  before writing. **A stub is a finding too**: an emulator whose write command is a `return <record-not-found>`
  has no opinion at all, and "it cannot arbitrate" then names the function and the line that prove it.
  **And a parser is not a model**: decoding a field into a struct proves the format has the field, not
  that the emulator applies it — grep the *consumer* (the delay, the clock, the FDC's byte loop) for the
  field's own name before writing "the emulator does X". One oracle parses a file's whole timing table
  and its `fdc.c` never mentions it again, another has no such field at all, and the resulting sentence —
  "neither applies this" — is a finding that only the second grep can produce.
- **The evidence base differs by part class, and each class's study hands you the slice list.** A custom
  ASIC has no die photograph but a recovered gate-level design (the GSTMCU study's §7 questions-with-homes
  and §8 board experiments); a standard part has its datasheet, the board's symbol and the vendored
  emulators, and its study's **"what the model does" / "what the model needs"** sections are a
  claim-by-claim table with a verdict and an action per row (*land* / *task* / *ruling*). Read those two
  sections before proposing a research ticket: "no silicon-level study exists" is usually a mis-read of a
  board-level study doing the same job, and its verdict table is the campaign already sliced. Date the
  three artefacts — `git log -1 --date=short --pretty='%ad %h %s' -- <file>` for the study, the design file
  and `Chips/<Part>.cs` — and treat the **oldest** as the thing you are about to change: a code file that
  predates a dated correction in the design or the study is evidence of nothing, however plausible its
  doc comment reads.
- **This repo's own chip code is behind the research in places, and is never the part's evidence.** The
  System Control Unit's implementation is the known laggard: a build that takes behaviour from
  `Chips/SystemControlUnit.cs` — or from a ticket body or handoff that did — inherits last month's model of the
  part. Take the behaviour from the newest study and the design's dated corrections, cite those in the record,
  and treat the code as the thing you are about to change rather than as a description of the silicon. A doc
  comment is no better a witness than the line it sits on (one still claimed two counters were shared long
  after they were split), so check a comment against the ADR that records the decision before quoting it.
- **A part whose map is "word-only" may still have byte-addressed fields, and the strobes are the decode.** A design sentence that reads *"a byte access to any of these is dropped — that is why the part has `UDS` and `LDS` at all"* is a misreading: on a die those strobes usually **select which byte of a shared word is written** (`if (SEL[REG] & !UDSn) HOP <= …; if (SEL[REG] & !LDSn) OP <= …`), and only the word registers need both (`wrWordSel = !LDSn & !UDSn`). The vendor's own accessor is the cheapest authority — EmuTOS's `include/blitter.h` declares `UBYTE hop; UBYTE op; volatile UBYTE status; UBYTE skew` and its VDI waits with `tas $FF8A3C`, a byte read-modify-write — so a model that drops byte accesses leaves the byte fields unwritten and the guest's poll reading zero, and the failure surfaces only when the decode opens (a desktop drawn from stale memory), never in a bench that calls the register method directly. Reach the byte fields through a word write only until the live path exists, and say in the design which half is the harness's convenience.
- **A ticket's register address can be off by a byte, and a block's last word is where a summary collapses.** A part that packs several byte registers into one 16-bit word — a halftone op, a log op, the control byte with BUSY/HOG/SMUDGE, and a skew byte carrying the two source-read bits — is four registers at consecutive addresses, and a summary naming one address for "the ops" has silently lost two: a model built on it writes the skew byte when the guest changes the LOP. Read the study's decode table beside the design's own write strobes (one select per word, `XSEL00…XSEL1E` style) before trusting an address a body quotes, and re-derive the block's extent from the manual's map rather than from the range a doc states.
- **A mechanism a ticket says to reuse may exist only in the catalogue.** Before a grilling question offers "the same exchange as <the other master>", open that master's implementation and look for the exchange itself: this tree's surfaces are candid about their own fiction (a pad property returning `false` whose doc comment says the transfer's records "exist in the catalogue and not in the machine"). The chip code is not evidence of the silicon, but it is the only evidence of what the model does, and an absence in it is a design fact — so the question is not "reuse or duplicate" but **"grow one primitive and migrate the other master, or grow two"**. Name what witnesses the migration: the checks that exercise that path, never the boot pair, because a ROM boot may never touch the peripheral being moved.
- **The ticket's own vocabulary can name another chip's register.** Check a register's owner against the
  design document's split before implementing it — an address the ticket lists under this chip may belong to
  the DMA or the combiner, and building it here is the layer leak. **In a grilling, reconcile every ownership
  claim before the first question, not before the first line of code**: a ticket body can hand this chip a
  block that a newer study moved and another ticket already built — the sound DMA counters are the System
  Control Unit's, not the DMA controller's, because **a counter lives with the clock that advances it**: the
  PSG's counters run on the PSG's 2 MHz and the DMA address counter on the granted memory slot. So check the
  body against the newest study and the tree, then post a kickoff comment naming the correction and the
  reduced scope; the interview otherwise starts on a premise the chart no longer holds. **A ticket's bit assignment is as
  unreliable as its register table**: a port's bits come from the board's own symbol and the diagnostics that
  name them (a side select on one data bit, the two drive selects on the next two, active low), not from the
  order a summary remembered — grep the standard-parts study's port table and the oracle's pin names before
  wiring one bit, and expect at least one of them to disagree. **And a board line is applied when it changes,
  not when its consumer is next addressed**: the selects reach the drives on the write that changes the port
  (the bus decoder relays to the consumer's own select path), so a model that samples the port only inside
  the consumer's register access answers the old select until something else touches that chip — and a bench
  that stops after the port write reads it as "nothing selected". **And a decode's extent test carries the
  label it was written with**: a range filed under a name a later ruling retired (a block that *moved*, e.g.
  the Microwire registers leaving `$FF92xx` for `$FF8922`/`$FF8924` while the old extent test kept the label)
  delivers a whole register block to the wrong chip, silently, because nothing reads it during a boot and no
  digest moves. Check every extent against the partition audit's address row before wiring a part behind it,
  and treat a documented block that no range decodes at all as its own finding — the audit lists it, the
  decoder does not.
- **A defer is grounded in "no software in the corpus can observe it", not in "nobody used it".** Before a
  peripheral or a register block is ruled unmodelled, settle three facts and one check: what the register is;
  **which model made it available** (a register that exists only on the later revision must not answer on the
  earlier one at all — not even as a stub, because a stub still passes a digest); and what software would read
  it. "Nobody used it" dies of one homebrew; "no compiled title in the corpus reads this address" survives.
  `references/software-usage-evidence.md` names the source classes that answer it — a port's own FAQ whose
  sections are literally "programs which will use X", a curated list that tags each title with the
  enhancements it uses, a database's control field per title, and the hardware register listing that
  annotates availability per model. Quote the weakest tier (a forum retrospective) as an assessment, never as
  a measurement, and name what would overturn the ruling (one title that reads the address). **A scope ruling is
  not a defer, and the record must not conflate them.** "We emulate X, Y and Z, but not A and B" says what the
  version *is*, not what is postponed: the unemulated devices' registers still decode and answer **the idle
  state of an empty port** (released bits, a defined constant), no host path feeds them, and the record names
  the reversal as one ruling. A stub that produces the device's activity is the failure; and a ticket comment
  written before the ruling ("implemented, ADC stubbed") is superseded by the newest comment, so read the
  ticket's last comment before quoting its first.
- **A register's byte offset is part of its decode, and a test that writes the wrong one is green on a latch software cannot reach.** The System Control Unit hands the Shifter `address − $FF8000`, so `$FF8260` is byte **`$20`** of its block; the model read the mode at `_shifter[0]` (an address the palette branch catches first) and a mono machine could not be selected from the bus at all — every mono row passed because the checks called `RegisterShifter(0, …)` directly. When a register's *value* changes behaviour (a mode that re-times the raster), write it at the constant the decode uses (`Video.ModeRegister`) or through the bus, and say in the check that the direct write is the decode's own byte.
- **A static input line has a rest level, and inverting only the driven level leaves the machine answering its old state.** `GPIP7` is `MONOMON XOR XSINT`; the first mono build inverted `SINT`'s driven level and left the *rest* image at the colour tube's `$FB`, so an idle mono boot read "colour", TOS's VBL check forced low res, and the run was **byte-identical to the colour boot's** — the pair is what caught it, not a row. A monitor-presence input is grounded by the device that has it (the SM124 grounds pin 15: colour high, mono low — Hatari's `MFP_Main_Compute_GPIP7` spells the two bits out), so set the rest level from the input and the driven level as the XOR; expect the *scripted* trace goldens to move (3 146 of 4 740 lines here) because a pin's edge now exists where the old model had none, and re-bless them with the summary quoted.
- **A group is four fetched words in every mode, and the mode decides how many pixels that buys.** 16 px low, 32 medium, **64 mono** — so a mono line carries 10 groups of 64 ticks and a colour line 20, and both are 4 000 deliveries a frame. A raster constant list that reaches 40 groups by dividing the window by a 16-tick slot has counted the memory slots, not the `LOAD`s; the tell is that its deliveries per frame stop matching the design's rate row (G5), and the line stride follows (80 bytes mono, not the register's 640).
- **A raster chosen by a register can change mid-frame, and then the absolute tick grid is not the counter's.** The line counter reloads on the write, so `instant % LineTicks` lands in the neighbouring line and a picture keyed on "line 465, group 9" never completes (measured as a boot whose `FrameFirstTick` stayed −1 through 900 frames). Publish the counter's own `(Line, Start)` and the frame's origin as accessors and have the paint ask for them;  a stamp of `instant − instant % FrameTicks` is right only while the raster has never changed.
- **A border that is only *implied* cannot be distinguished from the previous frame, and "colour 0" is not always the border's colour.** A mono buffer sized to the display window has nowhere to put a border, so a closed `DE` shows last frame's pixels instead of the surround — the buffer has to be the raster (the window plus the blanking), with the picture at its own column and row. And the border's value is *not* the palette's: Atari's sentence is "in monochrome mode the border color is always black", so colour 0's bit 0 inverts the fetched pixels only — a build that painted the border with colour 0 gave a **white** surround on a TOS screen (its `$FF8240` is `$0FFF`), which the boot's own picture, not a row, is what showed. When a raster's geometry changes size, the row to write is "every word outside the window is the border colour, on every line", counting it (`736 × 501 − 640 × 400 = 112 736`), rather than checking a sample.
- **A read path is landable only when the software that polls it can be satisfied.** Changing what a register
  *answers* is never a chip-local change: the machine's device protocol is a program polling that value. The
  MFP's `GPIP` read is the standing case — the datasheet's multiplexer (a latch kept apart from the input
  buffers, so a write cannot move an input) is right, and landing it made the ROM's own probing honest:
  `timeout_gpip` polls `GPIP` bit 5 for the FDC's `INTRQ`, and the FDC and the ACSI face could not retire what
  the probe then waited for, so the boot repeated a 4-second retry loop and the desktop never arrived in
  1 600 frames, against 603. Before landing a read, extract the ROM's source from the tree
  (`roms/<tos>/…-src.tar.gz`, never into the tree) and answer three questions: which device drives that line,
  what the program does with the value, and whether the device can retire it. **And an input line the board
  shares between two devices — one `GPIP` line carrying both the floppy's and the hard disk's interrupt —
  cannot be wired while only one of the two paths exists**: the other's probe reads it as its own answer.
  Record the half-landed state with its number, keep the ticket open, and file the consumer's ticket with its
  own slices; a datasheet-correct read that breaks the machine reading it is a fabricated input, not progress.
- **An inverse pair asserted at a cell boundary fails by one tick, and that is arithmetic, not a bug.**
  `BytePosition(NextInstantOf(o))` reads `o − 1` at the instant the byte begins, because the instant is a
  floor and the multiplication back truncates: on a 6 283-byte track, 6 282 of 6 283 offsets. Read the pair
  one tick in (`BytePosition(instant + 1) == o`, exact for every offset) and print the worst reading across
  the sweep as the drift (`1` byte, against the old formula's `33 787` ticks). Do not "fix" the instant with
  a `ceil` to make a naive equality pass — the drive and the controller must share one expression, and the
  boundary is a 31 ns question on a 31.8 µs byte.
- **A write gate is a time window; only its byte span is the media's.** When a sector write's span is in
  question on a longer track, `Block.ByteTicks` and the content's rate do not follow the span: the part lays
  its N bytes contiguously at its own clock and the model marks the *covered* range's tail as splice
  (`DiskMedia.Replace`'s `windowBytes`). Assert the splice's two ends and that the sector's own field is
  unchanged — not the rate — and expect the ruling to be worth ten lines, not a redesign.
- **The vendored oracle is silent on writes more often than on reads.** Check the emulator's write
  function before quoting it: Hatari's `FDC_WriteSector_MFM` is a stub returning record-not-found
  (`fdc.c:7211`), and Steem stores a write as sector bytes in a ghost overlay (`disk_ghost.cpp:156`). "Neither
  oracle models this" is a stronger record entry than an invented comparison.
- **A mix is the stage that finally *reads* a helper every counter row skipped, and it finds the gate
  wrong.** The PSG shipped `ChannelHigh` as `ToneEnabled || high`; `ToneEnabled` is true when the source
  is *enabled*, so the term was true whenever the tone ran and the square never reached anything — and
  no #157 row could see it, because those rows count toggles, periods and levels and never the gate.
  When a later stage consumes a helper, add the row that asserts the helper's **output** (a square
  alternating at TP 1, a disabled source held high, a live source at level 0 reading exactly 0), not
  its inputs.
- **A fixed-point biquad's DC gain drifts through a low pole, and an exact-integer row is then red at a
  correct filter.** Q16 coefficients round `a1` at a 142.6 Hz corner to a pole of 0.9964; the rounding
  bias accumulates with a DC gain of ~280, so a shelf whose ideal gain is 4.00 measures 4.06. Assert the
  gain in **dB** with a stated band ("12.17 dB against the shelf's 12.00; the residue is the Q16 bias")
  and never `block == level × 4`. Keep the flat setting a **bypass**: a 0 dB digital filter is a
  rounding distortion the part does not have.
- **A DMA mix row must read the frame where the sample is, and the memory past the words you poked is
  zero.** A frame shorter than the signal ends mid-play (the latches hold, then the fetch reads zeros),
  so the frame's *last* entry is 0 and every "the settled entry is the byte" row goes red on a correct
  model. Post four words, run **one** frame, find the transitions, and assert the values at the change
  indices and the spacing between them (the divider's `Ticks ÷ 128`).
- **An assertion's detail string is part of the measurement.** Print the value *and* its unit
  (`… — 25,600,000 ticks of 32 MHz`), because the record quotes the detail verbatim: a tick count labelled
  `ms` is a wrong number in the one place a reader looks. Re-read the check's whole output once for units and
  labels before it goes into a ticket.

## Adjudicating an oracle divergence

The oracle is a peer, not a reference, so a divergence needs a verdict rather than a preference. Ask in this
order, and put each answer in the record:

1. **Is it the chip, or the system around it?** Many "the emulator does X" claims describe the *machine* —
   the ST's DMA FIFO hiding `LOST`, the drive's spin-up, the PSG's selects — not the part. If the difference
   is a stage this tree has not built yet, the divergence is a boundary with a named owner (a ticket), not a
   verdict on the chip, and the model must not grow a fiction to match it.
2. **Which side cites a primary source, and at what tier?** A datasheet sentence (`documented`) outranks an
   emulator constant that carries only its author's comment. The constant is a *choice*; when the choice and
   the sentence disagree, the sentence wins, the constant becomes the finding, and the finding is not a
   reason to edit the model.
3. **Can anything in the machine observe the difference?** Put the divergence's effect beside what software
   waits on (RNF at 4 revolutions ≈ 800 ms vs Hatari's 5 ≈ 1 s, under TOS's 3 s probe). Unobservable → follow
   the primary source, record it, move on; observable → the falsifier is owed and it is a boot or a test.
4. **Make it one number, and name the reopener.** A divergence that lands in a constant (`SearchRevolutions`)
   is re-decided in one line when evidence arrives; one baked into a state machine is a rewrite. Either way
   the record names the experiment that would overturn the verdict — a board measurement, a poll loop against
   `DRQ`, a cold/warm boot pair.

## Handing the next stage the seam

The chip ticket's handoff is not a summary — it is the **contract the next stage implements**, because the new
device is written against the interface that now exists, not against the design document that predates it.

- **Write the seam table**: one row per member, its direction, its unit, and the one thing it means (a tick, a
  byte offset, a level). Say plainly which members the chip drives and which it reads, and that the design
  document's older shape of the same type is a reference rather than a spec.
- **Name the contract that is invisible in code and load-bearing in behaviour.** "No rotation, no index, no
  track — `TrackLength`/`RevolutionTicks` = 0, `IndexAt` = −1" is one line that decides whether the controller
  times out (the ruling) or reports a fabricated record-not-found (a broken ruling). Every seam has one.
- **Point at the design's own seam test.** A design acceptance table usually has the one row that couples the
  two devices ("the drive's byte position equals the controller's at the same tick"); that is the next stage's
  first assertion, and the handoff writes it down before the device exists.
- **Slice the next ticket by instrument** — one slice per verdict the harness can give, named in the handoff,
  with the acceptance table as the list rather than one test. A device ticket attempted whole ends in a
  reverted tree.
- **Slice against the code, not against the ticket's prose.** Read the decoders and stubs each slice will
  touch before writing the list, and name the dependencies the ticket omits: a part the wiring needs that has
  no model at all (a PSG port A still a flat register file), an address that decodes to the wrong register,
  a call that turns out to be one line in the host. Those findings are the value the handoff adds; a slice
  list copied out of the ticket's Scope is one the next session could have written itself.
- **A book-led ticket's scope is the book's `declared` column, re-read against the file — not the ticket's
  ledger.** Part 4's rows carry `state` (the machine's claim) and `declared` (why the model is short), and only
  the second is scope: `code to follow` unqualified is this ticket's, `code to follow (#n)` is ticket n's,
  `by ruling (payload)` / `by ruling` is **deferred — building it to flip the cell is scope the owner
  refused**, and `record open (row)` is a design point, not code. Sibling tickets re-home rows by comment and
  never edit them, and a row can land silently inside another ticket's refactor (a register readback that
  arrived with a surface rewrite), so enumerate every row against the file and the code before planning: a
  ledger of "thirteen gaps" is routinely five behaviours, one defect, and five rows belonging to someone else.
  The book is two levels (the part's summary row and the section's claim rows) and both move together when a
  row flips, or the chapter argues with itself. And a defect hidden under a payload cell is still a defect:
  the ruling defers a behaviour, never a register whose store falls off the end of its array.
- **File what your chip leaves behind.** An assumption that only bites at another track length, image format or
  command gets its own ticket — the arithmetic, the expressions it lands in, and the input that would expose
  it — and the handoff points at it. A known defect that lives only in a handoff is a trap; one that lives in a
  ticket is a work item nobody has to rediscover.
- **Write the file, not just the prose.** The next session executes a document with no memory of yours:
  `references/ticket-handoff.md` is the section list — the paste-ready kickoff prompt, the verified
  environment with its run stamps, the stale premises measured against the newer ADRs, the slice by
  instrument, the numbered done criteria. Every measurement in it is copied from `runs/<stamp>/` or a check's
  log, never retyped.

## The host-side half: a projection in `TheST.Emulator`

A device's *view* is not a chip ticket: the renderer is host-side by design, ADR 0016 puts the
snapshot/view model in `TheST.Emulator`, and that project may not grow a window. Creating the project
(`dotnet sln add` silently fails on this repo's BOM'd solution), the pure-function rule, the window drawn
by containment, the promoted `DiskLayout.CoveredBytes`, the mirrored enums and the harness traps are in
`references/host-view.md`.

**A board input the host chooses at start-up is a field on the machine, set before the chips launch — never a
register, and never a host-only cosmetic.** Which tube is plugged in is not software's to write (no register) and
not invisible either (the level enters a gate the guest can read: `MONOMON` XORs with `SINT` into `GPIP7`), so it
is a constructor input on `Machine` that the chips read, with the value every existing boot was measured on as its
default — that is what keeps the colour pair byte-identical while a second machine becomes possible. Two corollaries
decide most of the work: **the raster follows the mode register, not this input** (both oracles switch timings
on `$FF8260 & 3`; the monitor only gates), and **the machine's display output is the simulated tube's fixed face**
(colour 1024 × 758 / mono 896 × 555, `OutOfRange`, no null picture; Emulator copies — `design/beam-raster.md`
§6 supersedes the nullable `Coherent` picture; per-tick beam is a debug capture).
Prove the input by a row that reads the gate on both machines (the inverse level at idle and at the frame end), and
prove the default by re-running the boot pair unchanged.

## What the record owes

- The resolution comment quotes the check's own output lines, the gate stamps, the digest comparison, and
  the oracle table. Never paraphrase a measurement you can paste — and paste from the check's log file, not
  from your draft: retyping a detail (a CRC pair, a byte count) invents a plausible value that reads as a
  measurement and is the one claim in the comment a reader cannot re-derive. Verify with `grep -F` on
  `runs/<stamp>/check-<part>.log` that every quoted line is actually there — or run
  `scripts/verify-quoted-lines.py <draft> <log>…`, which extracts the row-shaped lines from the draft and
  names the ones the log does not contain, so a paraphrase cannot survive an edit. Its usual catch is internal
  padding: a log line's column alignment (`G6: _frclock         advanced …`) is part of the line, so quote it
  byte-for-byte from the log rather than retyping the sentence it prints. **The gate's own stdout is not an
  artefact**: a run directory keeps one log per row plus `g8.log`/`boot.log` as `key=value` dumps, so a quoted
  `ok    G8: … ms a frame …` line cannot be re-derived by the next reader — quote the fields
  (`frame_mean_ms=`, `frame_n=`, `frames_to_desktop=`, `digest_sha256=`) and say which file they came from, or
  save the gate's stdout into the run directory yourself before quoting it.
- **A record the owner rules out of the model is a commit, not a comment.** Internal bookkeeping that meets
  no other chip is a variable and a doc comment, never an anchor: when a ruling removes a record, the ticket
  declares the removal in its first lines, asks for the re-bless **before** the commit with the ruling
  quoted, and dates the design section that said it was logged ("the row counter is still logged as an
  anchor"). A leaving record moves `run.stream` down, so a red boot digest after that block is the expected
  state until the re-bless lands — say so, or the next session reads the red as a regression. The chip's own
  rule keeps it coherent: a record exists where the chip meets another chip, so a leftover anchor is the
  exception to name, not the precedent to follow. **And a ruling can be reverted inside the session**: the
  SCU's refresh anchor was removed on a 2026-11-29 ruling and restored the next day ("not many records a
  frame, i revert my ruling, keep the memory refresh records"), then reshaped by a second answer ("Log the
  counter's real value"). Ask twice when the second question is *what the record should carry* rather than
  *whether it exists* — the payload question is invisible until the counter behind the record is built, and
  it is the one that moves the pair a second time.
- A **model choice** (power-on state, an unmeasured cadence) goes where the limitation register asks for it,
  in a dated block that keeps the row *open*, and says in one sentence that it is not a hardware fact.
  **Before choosing a value for an open row, look for a bound in the source's own other requirements** — a
  tracking rate, a capacity, a poll timeout: a requirement the candidate cannot satisfy (one sample a pass
  cannot follow the guide's own counts-per-second figure) narrows the open row to a workable band instead of
  closing it with a guess, and the arithmetic that finds it belongs in the design beside the constant.
- **Owning a ruling means arming it, not just asking it.** A comment that poses a choice comes back as a
  question unless it also carries: both mechanisms in a sentence each; what each changes in *observable* terms
  (which command, which field, which saved artefact — or the honest "no command built today can see it"); the
  oracle verdict **with the line that proves it**, silence included, since a silent oracle is itself a finding;
  and the one-line price of each. Write the half-landed state down (`the instants landed, the span applied, not
  ruled`), keep the ticket open, and never read silence as consent. **And when the answer comes back as assent
  to the recommendation — a bare "ok" — the question's numbered variants are still open inside it: name the
  one being implemented in a sentence of its own in the closure comment** (the span scales, but does the gate's
  end tick stay the part's 543 744 or follow the scaled byte?). A wrong reading of an assent is a different
  commit, and nobody re-opens a ticket that was closed with a confident quotation of the owner's words.
  **And when the owner asks what a decision *is*, the measurement comes before the choice**: the observation, the
  numbers he can check (a table of both trees), each option's observable cost, and one recommendation with its
  reason. A decision offered without the measurements is a question he has to go and research, and he will ask for
  the numbers instead of answering — so take the branch to the tip and measure it *before* the explanation, not
  after he asks for a second opinion.
  **And a definition-level change — a frame, a period, a rate, a raster — is armed with the oracles'
  constants, not with the model's**: before proposing one, open both vendored emulators and quote their
  `file:line` (both define a frame as the VBL period — 313 lines colour, 501 mono — and clock the sound DMA
  off the line: Hatari refills the FIFO per HBL, Steem writes one buffer per VBL), because the owner asks for
  that comparison before he blesses anything. A model whose audio frame and video frame disagree is then
  visibly the outlier; the reference direction is part of the answer too — the newest study's period is the
  reference, the ADR's round number the departure to justify.
- A dependent ticket's comment names the blocker that is gone and the facts it inherits — the API surface,
  the wire nobody drives, the boundary the next stage must close. Do not re-scope the dependent ticket.
- **A published record is corrected, never silently edited.** When a claim in an earlier comment or in a
  check's header turns out to be wrong, fix the source in a commit and post a *new* comment that names what it
  corrects and why the first was wrong; then fix the code comment in the same pass. Editing the old comment
  in place hides the correction, and the ticket's second reader has no way to know which claim to trust.
  Two refinements that cost nothing: **a correction names the false premise and restates what is actually
  supported**, so the verdict survives if it still holds (a wrong *reason* beside a sound structural argument
  is a correction, not a retraction); and **a comment that omits a datum cutting against its own claim gets an
  addendum quoting it** — a selective record reads as a measured one, and the reader who would have found that
  number will find it anyway.
- **A closure ticket's "record" is a census of the tree, not a reading of the ticket.** Before writing that a
  ruling is "present and citable", grep every file the ticket names — and every file its own sentences point
  at — for the negations that say the landed thing is absent (`not landed`, `not wired`, `blocked by`,
  `code to follow`, `absent`) and for the shas the tip no longer carries. A design document contradicts
  itself routinely: a table cell above the section that *is* the rewritten record still describes the
  pre-landing state, and a ticket that lists three rulings as "already written" can be right about three
  sections while three cells beside them are false. Correct each with a dated block that names the false
  premise and restates what is supported, and leave the cell as the date it was true — never silently rewrite
  it. **A stale figure in another campaign's document is theirs to re-date**: a dated note in *your* file
  names the file and the owning ticket; editing their file from your session makes their record read as
  yours.

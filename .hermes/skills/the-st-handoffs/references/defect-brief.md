# The defect brief — a ticket whose cause is unknown

A defect ticket that names a symptom and not the cause ("the desktop's text never reaches the screen") is
briefed as a search, not a spec:

- **§2 is the measurement, not the description**: the artefact (a screen dump, a trace count) and the
  numbers the next session should reproduce — and what is *ruled out*, with the row that proves it. A
  search brief that leaves an earlier conclusion implicit reopens it.
- **§2 also dates the instrument's window**: name the state the dump is supposed to show, the frame that
  state exists at, and the frame the run actually ends at (`frames_run` against `paint_frame`). A settle
  window anchored on a start-up milestone ends before the paint — the desktop draws a few hundred frames
  after the AES hands the screen over, because TOS spends three floppy probes at its own timeout first —
  and a suspect list built on that dump chases a machine that is right. "The VDI's text draws nothing" was
  one such brief: the routine was simply never reached inside the window.
- **§3 is the suspects in the order to test them**, each with the observation that would confirm it and the
  one that would kill it (a null workstation handle kills the text path before any clip test is worth
  reading). Cheapest first: one peek beats one trace.
- **§4 is the instruments**, and it says which one does not exist yet. For a guest call mid-boot, the cheap
  door is the ROM's own **VBL queue**: `_nvbls` slots with `_vblqueue` holding eight code addresses, null =
  empty — poking a stub's address into a null slot gets it `jsr`'d every VBL in supervisor mode, no
  filesystem needed. `make-disk` writes a formatted disk whose payload is a formula, **not** a FAT12
  filesystem, so an AUTO-folder PRG is a separate instrument rather than a command away.
- **When the symptom is what the *guest* does, the vendored OS source is the oracle.** Extract
  `roms/emutos-1.4/emutos-src-1.4.tar.gz` and read the routine the guest's state machine actually runs: the
  floppy path sampling a hardware status bit every eighth VBL into a *latched* flag, and the media-change
  call answering from that latch, turns "the insert does not reach the OS" into a named chain and three
  testable questions. Take the addresses from the image's own `.sym` so `--watch`/`--peek` can read the
  guest's bytes; a C static in BSS has **no** symbol, so find it from the routine's own `lea` before
  claiming it cannot be read.
- **§5 is the row that would have caught it**, with today's reading quoted beside it (a count of zero is the
  best kind): a defect whose class had no row is half the reason the ticket exists. **And name the check
  that grades the *subject*, not the check whose name is closest:** a store-named check can be the RAM while
  the spool you are bending is graded by its own file, and a row placed in the first one goes green for the
  Grep the check for the subject's own identifier, and say in the brief which file the row goes in. **Put
  that check in §0's reading loop as well** when the standard seven do not include it (`check-stx` for an
  STX/loader ticket): its re-taken `ok` count is the number the session's own rows must move.
  goes in.
- **§6 is what the fix costs in pair terms, before the first line of code**: a guest-path fix makes the
  guest work harder, so it moves `run.digest`/`run.stream` and needs the owner's bless; a fix that only
  changes state (the paint, a counter) leaves the pair byte-identical. Name which one this ticket's fix will
  be, or the session measures the wrong baseline.
- **The ticket's scope sentence is the first thing to probe, not inherit.** "Only shows on X" is a
  measurement on the reporter's fixture; the check that owns that fixture is one temporary print from
  answering it. In the throwaway worktree add a `Console.WriteLine` loop beside the fixture's own row,
  build only the harness project (`dotnet build tools/validation-harness/validation-harness.csproj -c
  Debug -v q -nologo`, a second or two), run the check and read the numbers; a broader arc turns the
  brief's bar from a forecast ("the folds cannot move") into "measure the folds". Carry the corrected
  table and the ticket's wrong sentence in §1, and ask the implementer to correct it in the record.

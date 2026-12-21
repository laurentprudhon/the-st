# CPU-visible oracle comparison suites in `the-st`

Load this when a subsystem's registers/behaviour must be compared against **both** vendored emulators
(`hatari/`, `steemsse-V4.2.0_R10/`) through the real bus, not when fixing one ticket's single law.

## Shape of the deliverable

- One Debug-only command `check-<subsystem>-oracles` (`VideoOracleChecks.cs` / `SoundOracleChecks.cs`
  pattern), registered in `Program.cs` (`case` + usage) and `scripts/validate.sh`.
- Two TSVs beside it: `<subsystem>-oracle-probes.tsv` for fixed bus scripts and
  `<subsystem>-oracle-scenarios.tsv` for stateful/timed scenarios. Columns:
  `id area script hatari steem ours verdict refs note` (tabs; `#` comments allowed).
  Each row records what **our model currently does** as `ours`; the check asserts that recorded law and
  prints every row that differs from both oracles (`DIFF`) or where the oracles disagree (`SPLIT`).
- A one-page adjudication note `research/<subsystem>-oracle-comparison.md`: verdict classes, what both
  oracles settle, where primary evidence favours us, and each open oracle split.
- Fixed bus script DSL is deliberately small: `<op> <addr> [value]`, `d` wait, ops `rb/wb/rw/ww`.
  The executor emits one token per command in order: writes `ok`/`BERR`, reads the value (`X4` hex).
  **Include the write tokens in the expected columns**; a row that omits them silently declares the
  wrong script shape.

## Standalone subsystem audit shape (the disk/FDC pattern)

When a subsystem has many synthetic fixtures and a report should name every gap, a standalone
`tools/<subsystem>-audit/` is cleaner than one enormous `check-*` row set: a `Probe/Program.cs`
(real `Machine`, raw bus master, JSON observations), a Python fixture builder that generates the
container files from declarations, and a Python runner that compares observations with the oracle
model and writes a report + capability matrix. The disk suite (`tools/disk-fdc-audit/`) has 98
probe cases in 95 report rows over 39 synthetic STX fixtures across registers, DMA/PSG,
Type I/II/III/IV and DrCoolZic copy-protection classes, and its
`out/report.md` is the reference shape: verdicts `PASS`, `BUG`, `UNSUPPORTED`, `ORACLE-DIFF`, and
`N/A (STX limit)`; one row per case with our observation, primary expectation, Hatari, Steem.

### Probe traps that cost a session

- **Seed a raw bus master's answer cursor before every exchange when a CPU booted in the same
  machine.** The CPU's own boot `Answer` records remain in the log; `WaitFor(..., Wires.Answer,
  long.MinValue)` wakes on an old record, the `MD` lookup answers zero and every exchange looks
  faulted. At `at`, take the last `Answer` log record with `Instant <= at`, set the wait's
  minimum seq to its `Seq`, then wait for a newer record.
- **A STOP program must live in RAM, with only the reset vectors in ROM.** Put `4E72 2700` at ISA
  `$100` through the host memory API (`Machine.PokeBytes`, or `PokeByte` if you add it) — never
  `Machine.Ram.MachineBytes` from a new tool: the ADR 0014 falsifier greps `src/` and `tools/` for
  `\b(Ram|Rom|MachineBytes)\b` and excludes only the stores, `validation-harness/`, the SCU and
  `Machine.cs`. A STOP placed in ROM at `$100` is not executed because the CPU reads RAM there, and
  the running CPU collides with the scripted bus cycles (garbage answers, false faults).
- **Warm the drive deliberately.** `$08` is Restore with `h=1` (no 6-rev wait, motor held on): fine
  to establish index pulses before a test, but it never drops the motor. Use `$00` when measuring
  spin-up (6 revolutions) / motor-off (9 revolutions). Start scripted accesses well after the first
  index (`MOTOR ON + SpinToSpeedTicks`), and issue a real Seek (Data reg + Track reg + `$1A` h=1)
  before reading extra tracks or track 79 — writing the FDC Track register alone does not move the
  physical head.
- **Status polling starts outside the FDC's 16 µs re-access window** (`> 512` ticks after a command
  write) or the read returns the stale pre-command status and looks like BUSY cleared early. For
  timing tests that poll, start no earlier than ~2 000 ticks after the command; align the command
  to an index for an absolute formula, then measure completion. Poll steps must resolve the effect
  (0.05 ms for long/short track's ~1 ms difference, 1 ms for ReadTime or timing tables).
- **DMA sector count is in 512-byte units.** A 1024-byte sector needs count=2; with count=1 the
  DMA silently drops the second half and the failure looks like a sector-size bug.
- **Record the loaded media track SHA in read observations.** Comparing it with the fixture's
  original image exposes a loader that rewrites preserved track bytes (non-standard marks, invalid
  lengths) even when a descriptor-based read happens to return the right payload.
- **Fixture builders: a track record is not a file.** STX `track_record(...)` bytes must be wrapped
  in the 16-byte `RSY\0` file header (`stx_file([...])`); saving a bare track record makes
  `DiskImageLoader.Open` report "not a multiple of 512". For an image track, descriptor
  `dataOffset` is relative to trackData and includes the 2-byte image-length prefix (`2 +
  payload_offset`); `bitPosition = (idam_offset + 1) * 8`. Wrong descriptor offsets make the
  fixture inconsistent with the oracles while our byte-scanning model still passes.
- **Keep sector fields non-overlapping** (slot spacing at least 614 bytes for 512-byte sectors) or
  a later field overwrites an earlier CRC and every read reports CRC error — a fixture bug that
  reads like a controller bug.
- **Do not test a write's success with status polling inside the same case** unless the test is
  specifically about polling: split no-poll success and tight-poll regression cases. A status read
  writes the mode register through `Disk`, which triggers `ApplyBoard`; if the model refreshes a
  sender-side timestamp on every register access, the polled case fails deterministically while
  the baseline passes.
- **When a timing law moves, every probe and check written for the old law fails at its old constants.**
  A rate/settle fix (e.g. Type I step rates 32× too fast -> 6/12/2/3 ms, 15 ms settle) makes the suite's
  probe issue the next command while the previous one is still BUSY: the chip ignores it, the probe's
  fixed `t += 20_000` reads the old TR/status and reports a phantom bug, while `CheckFdc` rows assert
  the old tick numbers while labelling them “ms”. Grep the probe, checks and report expectations for
  the old constants and update waits/checks/report notes **in the same commit** as the fix; the audit
  report's expected values move with the law, not to make it green. Real timing also unmasks motion a
  frame-sampled check could not see while it was 32× fast (a disk-less TOS probe's seek heard as sound
  only at the datasheet's step rates): update the check's expectation and say in a comment why the old
  row encoded the bug.
- **A direct register bench can hide a missing DMA handshake.** A transfer check that drives
  `Fdc.Register(DataRegister, ...)` on a bench without the U300 wiring can pass while the real CPU
  bus/DMA path never asserts `IFdcSignals.Request`, leaving the track blank or the DMA idle. Add a
  row through a real `Machine` (bus/DMA) for every FDC read/write command and assert media bytes,
  DMA dropouts/count and status there — `DataRequest` on a direct bench proves only the register
  path. This is how Write Track looked green in `check-write` while the machine wrote zeros.

### Row families checklist (disk/FDC addition)

- Type I: Restore/Seek/Step/Step-In/Step-Out with `u=0/1`, direction memory, rate fields
  00/01/10/11, verify with first-ID mismatch/second-ID match and blank track, TR00/WPRT/INDEX bits,
  motor spin-up 6 rev and drop 9 rev.
- Type II/III: single/multiple read, read address (6 bytes, SR update, bad ID CRC), read track
  (full revolution image), write sector (DMA round-trip, write-protect, polled status), write track
  (raw and F5/F6/F7 formatter language), RNF timing, LOST.
- Bus/DMA/PSG: mode aliases, byte-access faults, 16 µs re-access, DMA pointer alignment/status/count,
  PSG port A side/drive select, INTRQ clear by status/new command, Force Interrupt busy/idle/D4.
- Copy-protection matrix: NOT/TNF/SFT-TLP-NOS-SSZ-IIF(NSI,ITN,IHN,ISN,ISL,ICE)/DSN/SWS/NSD/SNI/SND/
  DCE/DTT/HDG/HDT/IDG/ISS/PUT/FZS and timing LGS-SHS/LGT-SHT/SBV; mark FZT/NFA/write-splice as
  STX-not-representable rather than silently omitting them.

## Procedure

1. **Read both oracles and the primary study first.** Every `hatari` / `steem` cell must cite a
   `file:line` (`refs` column); a row written from memory is a fabricated finding. Collect:
   - register widths/lanes and read/write masks;
   - reset/readback values and word/byte decomposition;
   - no-read-net holes and forbidden ranges (bus error vs idle image vs void zero);
   - stateful/timed behaviour: line strides, counter advance, scroll latch sharing, mode/sync writes.
2. **Write the table before any fix.** Run the suite once in a fill pass (temporary env flag or
   script) that prints `OBS <id> <observed>` for every row and write those exact `ours` values into the
   TSVs. Never hand-type expected observations. Remove the fill knob before committing; remember that
   an `export` in the persistent terminal session persists into later calls — `unset` it explicitly.
3. **Classify every row** and keep the classification honest:
   - `agree`: all three match.
   - `diverges-both`: `hatari == steem != ours` — one verdict: `oracles-right`, `ours-right` (only with
     primary evidence that both emulate an approximation), or `open` (a model choice such as power-on
     latch state or a floating value nobody recorded).
   - `oracle-split` (Hatari only / Steem only / neither): verdict `hatari-right`, `steem-right`, or
     `oracle-split` when no primary source settles the lane; keep the split documented, never copy one
     emulator's bug just to look green.
   - The suite prints `PASS` while `DIFF`/`SPLIT` rows exist: PASS means the recorded model law matches,
     not that the model agrees with the oracles. Count `agree / diverges-both / split-*` in the summary.
3b. **An oracle column is a transcription, not a measurement.** When `ours` matches the oracle's *code* but not its recorded column, read the vendored handler again (write masks, read lanes, byte selection) and correct the oracle cell — both oracles can share one typo, so a 12-bit palette store answering an even-byte read is the masked high byte, not the pre-mask byte. Quote the `file:line` in the commit message; never bend `ours` or the model to a recorded cell that the oracle's own code contradicts.
4. **Only after the run, turn `oracles-right` rows into tickets** grouped by mechanism (one ticket per
   coherent mechanism, not per row). `open`, `ours-right` and unresolved `oracle-split` rows stay in
   the suite and in a "do not change" list in the handoff. A requested "don't touch X yet" slice gets
   its own **design-only** ticket, separate handoff, and a brief that names the exact rows it owns.
4b. **After each slice's suite rows go green, sweep the rest of the harness before the gate.** A register or counter law is quoted as literals in checks the brief never names — a reset check's readback byte, a counter check's per-group deltas and window totals, a width check's counter middle/low bytes, a poll check's sample values, a write-mask assertion. Grep them for the old numbers and recompute each expected value from the design formula at the bus-answer instant (anchor the write with `RunTo` when the check writes while the counter free-runs); never copy the observed value into the expectation. Re-bless a scripted trace whose answers moved, and quote the boot wake chains as byte-identical when the boot never samples the changed law — that pair is what separates a CPU-visible fix from a guest-path change.
5. **Write the handoff for the batch** with: ticket table (rows / root cause / depends on), order to
   take the slices, per-ticket file:line asks and witness rows, expected final summary counts, the
   do-not-change list, and the §0 worktree/cherry-pick block. Put the expected summary arithmetic in
   the brief (e.g. `agree=46+30=76`, splits that move `split-N -> split-H`), so the next session knows
   when the batch is complete.

## Probe timing traps (the ones that cost a session)

- **WorkloadDriver steps are staged before `Launch` and never after.** Adding steps/Read/Write after a
  `Run`/`Launch` throws `Collection was modified` inside the async loop, which nobody awaits: `Answers`
  is empty and the row looks like a model bug. A scenario that runs a reset in stages still stages its
  reads up front; `RunTo(t)` can be called repeatedly.
- **A bus read answers one SCU `AckStrobe` later, rounded to the 16-tick grid + 8 ticks (tens of ticks,
  ~40–56).** Do not reason "I asserted at t so I read state at t". If the read must land just after a
  line boundary and before DE, assert ~24 ticks before the boundary (`lineStart - 24` answers at
  `lineStart + 8`); otherwise the answer crosses DE and sees the first group's effect on the counter.
- **A sequence of timed reads in one bench is not spaced at your requested instants.** The next read's
  assertion starts at the previous answer's `Clock`, stretching a 32-tick sample gap to ~48 ticks. For
  a true periodic sample (video counter every 32 ticks), build **one fresh bench per sample**, each
  with a single read at `lineStart + 800 + 32*step`, so every answer keeps a constant `Clock` offset.
  **And two registers read in one timed scenario can be one bit apart:** a `$FF8922` data read followed by
  a `$FF8924` mask read 250 ticks into a Microwire shift answers at different bit counts (`word << 5` vs
  mask rotated 6) because the reads are separate bus cycles; derive each register's shift count from its
  own value (`word << k` for data, rotated `k` for mask) rather than asserting both against one `k`.
- **Read a multi-byte running counter low-byte first.** Three byte reads are serialised; the first
  answer can be before DE and later ones after a group delivery. The low byte changes first and the
  mid/high bytes stay put for a long line; reading low first pins the snapshot, and printing `low_even`
  or the reconstructed address verifies it.
- **A register write that changes raster geometry mid-line can trip the scheduler assertion.** Setting
  `$FF8260 = 2` (mono) during an active colour line re-times the line from 2048 to 896 ticks while the
  chip's clock is past 896 (`write at 896 before its clock 1032`). Pre-set the mode directly before
  launch for tests of other registers (`Video.RegisterShifter(ModeRegister, 2, true)` before the SCU
  launches), and keep a dedicated scenario that catches the exception and records
  `switch=assertion` versus oracles `switch=ok` as a finding for the design ticket instead of crashing
  the whole suite.
- **Do not use a direct chip call to test a bus decode, and do not let a decode test pre-set state it
  is supposed to exercise.** The mode-before-launch shortcut is only for fixture geometry, not for
  rows asserting that a bus write reaches the mode register.
- **Assert periods/deltas where possible, not absolute harness instants:** a read/write is staged at
  the chip's Clock and the answer lands later (same family as the SCU bus-write instant rule in
  SKILL.md).

## Useful row families (checklist for a full CPU-visible suite)

- Reset: every register read value (including reserved bits forced high/low), palette/power-on state,
  counter/base/mode/scroll after reset, reset while a latch survives (Shifter no reset pin).
- Widths and lanes: byte write/read on even and odd addresses, word read/write composition, mask bits
  on write and readback, palette byte duplication and 12-bit mask, base high-bit mask, counter 22-bit
  mask and bit-0 clear.
- Address map: every register, every hole family — no-read-net idle image, STE void-zero locations,
  forbidden gaps that must raise `BERR` on read **and** write, boundary bytes just inside/outside a
  range, word cycles straddling a boundary.
- Stateful/timed: line stride vs line offset register, counter advance quantum, shared-latch writes
  across aliases, clear via each alias, mode value 3, `$FF8261` vs `$FF8260`, 50/60 Hz line count,
  mid-line mode write, reset readback vs reset timing.
- Always include rows where our model agrees and open splits: the suite is a regression net as well as
  a divergence finder.

## Adjudication notes learned on video

- A register with no read net is a **floating value**, not a hardware fact: `open` rows stay open
  unless both oracles agree AND the primary drawing settles it. Hatari's generic void = `$FF`,
  Steem's STE idle = `$FE`; our global `$FF` matches Hatari and is an `open` split. Where both oracles
  agree on `$00` at STE void locations, that is still an emulator vote, but a shipped law worth fixing
  if the owner says "fix all divergences"; update the divergence registry/pinned count in the same
  commit as the decode.
- `$FF8260` is **both** GLUE timing mode and Shifter plane mode; `$FF8261` is Shifter-only. A single
  latch cannot represent both readback (Shifter survives reset) and timing (GLUE resets); keep the
  static readback split in a fix batch and put the dual-latch/mid-frame timing model in a design ticket.
- Value 3: GLUE decodes bit 1 as high res (501 lines), Shifter stops; both oracles keep the GLUE
  timing result. Value 3 is a timing question, not a register mask fix.
- 50/60 Hz is `$FF820A` bit 1 (0 = ~60 Hz 263 lines × 508 cycles, 1 = ~50 Hz 313 × 512); bit 0 is
  internal/external sync, stored and ignored. Do not conflate monitor detect (GPIP7, not writable)
  with CPU-programmable resolution (`$FF8260/61`).
- `$FF820F` line offset is an additive **word** stride (`base + 2*N`), not a mode code; `$FF8264/65`
  are one shared low-4-bit HSCROLL value with per-address readback lanes (Hatari) vs Steem's
  word-addressed lane split. Fix shared value/mask, leave the readback lane split documented.

## Ticket / handoff handoff-off

- Create the fix tickets via API and **read the returned `.number`** for each; issue and PR numbers
  share one sequence, so pre-numbering by max-issue+1 can be off by one. Patch every cross-reference
  and the handoff with the real numbers, then grep all bodies for stale references (a replace on an
  exact phrase misses "need #386's" vs "needs #386's").
- The suite branch is pushed as its own branch with the commit hash quoted in the handoff §0; the handoff
  block cherry-picks it onto `origin/main` in a fresh worktree, sets up corpus/ROMs/vendor links,
  builds Debug+Release, and lists the baseline tail lines with expected numbers as trailing comments.
- Commit handoffs in a docs worktree and fast-forward `origin/main`; re-fetch before both commit and
  push (main moves under you), and if `origin/main` advanced after the header sha, note the new sha and
  verify the suite commit still cherry-picks cleanly on it rather than leaving a stale header.
- **Keep the audit suite out of a fix landing.** A fix session can cherry-pick the suite commit into a
  worktree to run its rows, but must not push that branch to `main`: it would land the unmerged audit
  files early and make the next cherry-pick fail with add/add conflicts. Commit only
  production/check/design paths on a clean `origin/main` worktree; push suite expectation /
  `make_report.py` edits as a follow-up commit on the suite branch; then update the handoff's suite
  sha, baseline and target counts as a docs commit. After a rebase, update every sha the handoff
  quotes — rebasing rewrites the fix commit sha.
- **Re-read the brief on `origin/main` after a fetch and cherry-pick every suite commit it lists.** A peer landing a product fix in the same subsystem adds a follow-up suite commit and moves the target verdicts (retiring a documented model choice turns those BUG rows PASS and drops the BUG count); resolving only the first suite commit leaves rows red against the new law. Use `git show origin/main:docs/handoffs/<brief>` — the worktree's copy is the old baseline.
- **A suite row written on an older base can fail one row after rebase because a peer chip now gates the state it watches.** Read the new product law (`git log <base>..origin/main -- <chip>`), then set the precondition in the fixture (an enable bit or pin) and keep the assertion: a witness that read raw pending without programming IER tests the pre-fix MFP, not a model defect. Re-run the suite on the rebased tree before touching product code.
- **After a suite branch's content is cherry-picked and merged, delete its branch/worktree/remote** so it no longer appears as unmerged; the content on main is the record.
- **A documented model choice is a contract, and retiring it touches every layer.** When the owner
  turns one into a fix, change the design row to a dated correction naming the old false premise and
  the hardware rule, remove any seam member that encoded a nonexistent wire (so the dependency cannot
  return — the FDC's multiple-sector loop once read `IFdcSignals.SectorCount`, and the fix deleted
  the member to match the board's absent count pin), move every existing check whose rows asserted
  the old law, and update the audit suite's expectations and baseline in the handoff.

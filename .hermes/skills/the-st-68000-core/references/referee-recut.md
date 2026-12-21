# Re-cutting a gate against the referee

Use this when a corpus family is contested: the gate is MAME's answer, and MAME is an emulator. The
WinUAE CPU tester (calibrated on real Amigas) is the witness for the part. The sequence is always the
same — **measure, rule, re-cut by rule, count the re-cut** — and it is never "change the core and let the
corpus go red".

## 1. Ask the referee, per record

Build once (`scripts/build-winuae-referee.py`), then drive it with one case line per record on stdin:

```
C <index> d0..d7 a0..a7 usp ssp sr <instruction address> <count:hex> addr:byte addr:byte …
```

- The instruction address is the record's `pc` minus 4; the opcode words are seeded into memory from
  `prefetch`, high byte first.
- The count is **hexadecimal**; memory is one byte per pair (`1000:4e 1001:71`) — the corpus `ram` is a
  list of `[address, byte]` pairs, never a dict.
- The answer is `R <index> exc=… pc=… sr=… r=… usp=… ssp=… cyc=… frame=…`.
- `r=` is sixteen registers, comma-separated, `d0..d7,a0..a7` in that order — index 12 is `a4`.
- `frame=` is the group-0 frame as hex words and **its last four bytes are the stacked program
  counter**; the words before it are the internal state (one of them is the faulting access's address).
- `exc=0` means the tester raised nothing — the record as seeded is not a fault case; pick another.

Write the probe in the scratch workspace, not in the repo: it is a measurement, not an instrument, until
the ruling lands.

## 2. Rule on the measurement, not on plausibility

Two assumptions that felt right and were wrong, both settled by asking:

- **A long `(An)+` operand that faults on its first word does *not* step the register either.** The
  temptation is to reason that the word did go out, so MAME's `+2` is right. It is not. The rule is
  uniform across widths, and a gate re-cut that exempts the long forms leaves them failing.
- **The saved program counter is per-shape, not per-class.** A control transfer to an odd target saves a
  different counter in `JSR` (past the opcode), `DBcc` (past the target) and `MOVEM`'s indexed shapes
  (four less). Do not generalise one measurement to the family; ask each shape.

## 3. Re-cut by rule — the correction must be derived from the record

Grade the record against the hardware's expectation, derived from the record's own fields, and print the
count beside the verdict. A name list is not a re-cut; it is a second corpus.

Predicates that **work**:

- an exception was taken — the supervisor stack pointer moved (`final.ssp != initial.ssp`). Nothing else
  in the class touches it. The weaker test "the record carries a write" is **too loose**: a byte
  `(An)+, (An)+` move at an odd address is *served*, not faulted (the referee answers `exc=0`, steps the
  register by two and agrees with MAME), so it writes memory and lands on an odd end value without being
  in the class. That test reddened eight records before it was tightened to the stack pointer;
- the register moved exactly two **onto an odd address** — the address error's own address;
- the operand width as the decode reports it: `Decode.OperandSize(opcode)`, which is family-aware.

Predicates that **lie** (each one cost its own 2-minute corpus run):

- `Decode.Size(opcode)` — the raw encoding field. It reads 3 on every shift and 2 on `CHK`, so a
  word-form class gated on it silently drops the shifts, `CHK` and the status-register moves.
- "any register whose value moved by two" — a *legitimate* step can sit beside a fault. In
  `MOVE.w (A0)+, -(A4)` whose store faults, the source moved and stays moved; in `ADD.w 2, A1` landing on
  an odd value nothing faulted at all. Both are false positives under that rule.
- reading the aborted access out of `transactions` — a faulting **store** leaves no transaction, so the
  first `.w` access you find is usually an earlier, successful read. The register's own end value is the
  reliable signal.

Implementation traps:

- `Family` is nested as `M68000.Family`, a sibling of `M68000.Decode` — not `M68000.Decode.Family`.
- Transactions are ragged: `["n", 8]` is an idle. Guard with `GetArrayLength() < 5` before indexing
  `[4]` (the size string).
- Thread the correction into the comparison as an *override* map/array (registers; frame bytes), never by
  rewriting the corpus and never by relaxing the comparison.

## 4. When the class is the frame, expect the corpus to see it

A register re-cut is invisible to the corpus by construction: the corpus holds MAME's value, the core now
holds the part's, and the correction bridges them. The **frame is different** — its words are part of the
final memory map the corpus gates, so one changed declaration reddens hundreds of records at
`ram <addr> <ours> (corpus <theirs>)`. That is not a regression to argue with; it is the proof that this
class needs the same correction machinery, applied to the frame's four bytes.

- The frame sits at the final `ssp`; the saved PC is the byte pair at `frame + 10` (high) and `+ 12`.
- Derive the expectation: `JSR` → opcode address + 2; `DBcc` → target + 2 (opcode + 2 + the signed
  displacement); `MOVEM`'s indexed shapes → opcode + 4. **Restrict `MOVEM` to the indexed shapes *and*
  to the read direction** (`opcode & 0x0400`: `4c80`–`4cff` against `48…`) — its write direction
  (`48f0`–`48f7`) agrees with the corpus, so a family-wide test swaps 145 correct records for the 306.
  Gate the frame correction on the **seven-word frame** (`initial.ssp - final.ssp == 14`), not merely on
  "the stack pointer moved": a *clean* load whose register list writes `A7` moves it too (90 records in
  `MOVEM.l`/`MOVEM.w`), and the weaker test grades four random bytes against a counter.
- **A dead `FrameSavesOnFetch` is a call-order fact, not a bad offset — look for the unconditional
  declaration after it.** `MovemLoadAsync` declares its counter at `BeginFetchState()`
  (`CopyAuToPc(_au)`, the microcode's `m_pc = m_au`) *after* the addressing switch, so three placements
  inside the indexed `case` were overwritten and gave byte-identical results. The repair is to declare
  again after that state, naming what the part saves: here `_at + 4`, the index extension word. Search
  the file for `_frameFetchPcDeclared = false` (the per-instruction reset) and for every
  `CopyAuToPc`/`BeginFetchState` on the path before concluding a script cannot state the counter.

## 5. Check the boot pair before you call it landed

A fault-only change cannot reach the desktop, and saying so with numbers is the cheapest proof:

```
boot --frames 1400 --out runs/<dir>
```

read `digest_sha256`, `stream_sha256`, `frames_to_desktop`, `instructions`, `bus_cycles` from
`runs/<dir>/run.state`. **Unchanged pair = no re-bless owed**; a moved pair is the owner's decision, not
something to re-bless yourself.

## 6. Landing discipline

- `validate.sh` does **not** run the corpus — the corpus is the campaign's witness, run by hand. A corpus
  that is short of 317 500 does not redden the gate; it must still be reported with its exact count and
  the families that remain.
- Commit the core change and the gate change together, with the measured numbers in the message.
- Re-basing is not a formality: another session can merge into the same core files while you work. After
  every rebase, rebuild and re-run the corpus **and** the boot pair before pushing — the numbers in your
  commit message must describe the tree you actually push.
- Resolve a rebase conflict in favour of the measurement, not in favour of upstream's previous value, and
  say in the commit why the two agree or not.

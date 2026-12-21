# Retiring a counter by derivation: how to prove a substitution before making it

The recurring job on this core: a bookkeeping field (`_pc`, `_opcodeAddress`, `_streamStart`,
`_fetchPointer`, `_irAddress`, `_fetchStateAddress`) has to go, and its value must come from a register or
a derivation. The corpus is the judge — but it only tells you *that* a substitution is wrong, never *which*
one is right. Measure the field against its candidates first, then pick the mechanism.

## 1. Probe the read sites, not the writes

Write a temporary `#if DEBUG` probe class (never committed) and call it at every **read** of the field,
passing the field, each candidate expression and the queue's own flags:

```csharp
CpuProbe.Note(site, field, candidateAt, candidateAt2, candidateConsumed, candidateFetch,
              ircValid, queueShort, freePop, opcode);
```

Per site keep `n` and one mismatch counter per candidate; print a summary every N events and the first few
buckets of `(delta = field − candidate, irc, qs, fp, opcode)`.

- **Cap printed buckets per site, never globally.** A global cap is filled by the first two busy sites and
every other site prints nothing — a whole 14-second corpus run that measures one site, and it looks like
the other sites never fire.
- **Counters are the verdict, not the sample lines.** Quote `==at:5527 ==at2:6156 ==fetch:3317` of
`n=15000`, and the buckets' `op=` field to name the shapes that fall outside every candidate.
- **Two probes can be one event, and a quiet site never reaches a large mark.** A site inside an exception
entry fires once per frame and its counts track the frame site's exactly; before reading a tabulation as
"two classes agree", check the per-mark counts differ — identical counts mean one site, not two witnesses.
And a low-volume family (2 500 records) never hits a `% 20000` mark, so give each site a mark its own
volume reaches or its totals never print at all.
- **The corpus is a 14-second instrument — reach for it before the probe when only one candidate is
  plausible.** Build plus a full `--corpus mame` run is about 25 seconds, so substitute the candidate,
  build, run, and read the failing class: the failure list names the file and the opcode, which is usually
  the answer. The probe earns its keep when two or more candidates are plausible, or when the substitution
  is green and you need to know *why* it is — not as a first move.
- **A probe inserted into a call site can change the site.** Splitting an expression to make room for the
call (`target = base + (short)await WordAsync(0)` → `await WordAsync(0)` then `target = base`) silently
drops the operand. Read the run's failure count, not just the probe output; revert probes from a clean
`git checkout -- src/` rather than by hand.

## 2. Read the answer as a partition, then pick the mechanism

| what the probe shows | the mechanism |
|---|---|
| one candidate holds on every record of every site | substitute it; the site's comment names the register it reads |
| candidates split by *when* the cell moved (a fetch state's read vs a pop's read; a shape that reads before it computes its operand vs one that does not) | **no expression on the pipeline reproduces it** — the replacement is a *declaration*: the state that names the die's statement declares the value (`CopyAuToPc` → `FrameSavesOnFetch`), the consumer reads the declaration, and a derived default covers the no-declaration case |
| the equality holds only because the shapes tested issue no bus read before they build their base | say so in the comment: it is a property of the encodings the corpus happens to carry, not of the machine, and it is what fails first when a later ticket moves a read |

A declaration is not a field renamed when the state is the one the listing names (`m_pc = m_au`): then the
field's *write history* is the die's own statement and the field is what has no home. Say that in the
commit — "the replacement is a declaration, not an expression" — with the partition that forced it.

## 3. Close the read-path set by grep, not by memory

A bookkeeping write is copied across every read path, and the paths are separate methods: the instruction
fetch, the program read, the queue-word read, the trailing fetch, the mid-instruction prefetch. Before
believing the change is complete, `grep -rn '_at = ' src/TheST.Machine/Cpu/` and convert every hit in one
slice. One left behind moves a whole class of records and the failure surfaces as a **memory byte** (the
pushed frame), not as a PC — it cost 45 records of one absolute-long jump shape here, one byte each.

**A helper that issues two reads declares twice.** A refill, a long operand's pair or a jump's two words
moves the die's `m_pc` at *each* read, so one declaration made at the helper's entry is the wrong value for
a fault inside the second read: declare again once the first read has landed, and let the entry's
declaration cover only the first. Where no corpus record faults inside that second read the substitution
looks green either way — write it because the listing says it, not because the run passed.

## 4. Report the instruments the change redefines

Instruments that read a redefined cell move **without the gate noticing**. Dump
`cpu-tests --corpus mame --clocks` on the parent tree and on the branch (a detached worktree at the parent
sha, one Debug build, the corpus symlink), then run this skill's
`scripts/clocks-column-diff.py <parent.clocks> <branch.clocks>`: it prints the records differing, the
per-column counts and each changed column set with one example, so the tabulation a record quotes is the
script's rather than a hand count. The frame column is the behaviour, an address/flag column is a reading. Never present a moved reading as
unmoved, never re-bless a fold because a reading moved, and leave "do we want the old bit back" to the
owner — getting it back usually needs the very cell the ticket removed, kept for the instrument alone.

## 5. The vocabulary this left behind (so the next session does not re-derive it)

- `AT` is the **instruction's own address**, declared by the decode (`AtEqualsConsumed`, the die's
  `m_at = m_au` in its entry states). A read does **not** write it; a loop that spends the adder as a
  counter latches the position into it (`AtEqualsAu`) and restores the adder from it (`AuEqualsAt`).
- `PC` is not a cell. A state that names `m_pc = m_au` declares the frame's counter (`FrameSavesOnFetch`),
  and the frame's defaults are reached only when nothing declared — where `AT + 2` (the boundary's word)
  is the value by construction, and `_au` is a fetch fault's.
- `_au` **is the die's `AU`** (the invert landed): every program read is issued at the adder and moves
  it by two, the decode does not step it, and `FetchPosition` is gone. `AtEqualsConsumed` is
  `_au − 4`, `ConsumedAddress` is `_au − 4`, `BoundaryPosition` is the adder (two higher on the STOP
  seam). A fetch state's `CopyAuToPc()` is the bare adder copy, and the frame's undeclared defaults are
  declared at their sites (`_au − 2` inside an instruction, `_au − 4` at the boundary's odd-PC test).
- **The seam converts both ends.** `SingleStep.Load` writes the corpus's opcode address at `_au − 4` and
  `Capture` reports `_au − 4`; one end left in the corpus's own convention reads every record two low,
  and the failure looks like a decode bug in the first instruction of every file.
- **A boundary exception declares its return pc; the corpus cannot see it.** A single-step record takes
  no interrupt, so the group-1/2 frame default for an entry taken *at a boundary* (interrupt, trace,
  spurious) has no corpus row — deriving it from the pipeline's cells silently breaks `RTE`, and the
  machine hangs with no desktop and no waits while the corpus stays closed. It is the next opcode at a
  boundary; a stopped part's successor comes from the STOP wait (the status word is a free pop: the head
  is consumed and no read follows, so the successor is the adder itself, not the boundary's word).
- **A queue's fill is state, not a correction to a position.** `_freePop`/`_queueShort` survive the
  invert: deleting them is a behaviour change, not cleanup — a prefetch then fires after the queue went
  short and the closing steps skip a read (measured class: a byte `MOVE` with an indexed source into
  `(xxx).l`; the absolute-long pair class is the *address's*, not the data size's, so the byte form takes
  it too). The fill cannot be derived from the adder; model it as an explicit read-ahead depth or keep
  the bits.

## 6. The comments this makes stale

Retiring a field falsifies prose, not just code: the state-table notes, the `ConsumedAddress` doc, the
design doc's plan section, and any comment that cites a deleted name. Grep the **old identifier** across
`src/` and `docs/` after the last slice — a comment that still names a field the tree no longer has is how
the next session re-invents it — and keep the historical measurement, rewritten in the mechanism that
replaced the field, rather than deleted.

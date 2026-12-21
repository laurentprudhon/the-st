# The dispatch instrument: `decode-golden` and the 65 536-word table (`#89`)

`tests/680x0/decode-golden.txt` is one line per opcode word, `0x0000`–`0xFFFF`, tab-separated:
`opcode family handler trap`. Regenerate with `validation-harness decode-golden --write`; the gate
row in `scripts/validate.sh` runs it without `--write` and diffs. 65 536 lines, ~2.3 MB.

## Why the handler column is not `TryDecode`

Family and trap are the decode's answer. The **handler** must be the path the dispatch actually takes,
or the table proves only that one function is deterministic. `M68000.Claim("script:lea")` is a
`[Conditional("DEBUG")]` assignment to `Instruments.LastDispatch` (internal, `#if DEBUG`); the three
`IsScripted*` tests at the top of `ExecuteAsync` and the switch cases write it, and each script a
handler hands the word to overwrites it. Read it after one `SingleStep` step.

**A new dispatch branch must claim.** `SingleStep.Load` nulls `LastDispatch` before the step, and the
golden *throws* on a word that took no path — so a branch that acts before any handler (a trap taken at
the decode, a line routed to an exception) is `Claimed("trap:…", EnterExceptionAsync(…))`, never a bare
`return EnterExceptionAsync(...)`. Its string is that branch's handler column: pick it once, and keep it.

## The bank's vector output (`#89`)

`Decode.Vector(op)` (internal) answers the instruction's own exception vector, as an internal
`ExceptionVector` (`Illegal`=4, `DivideByZero`=5, `Check`=6, `Trapv`=7, `Privilege`=8, `Trace`=9,
`LineA`=10, `LineF`=11, `Trap`=32+the opcode's field, `None`). Every instruction entry site reads it;
the interrupt's autovector and the group-0 `2`/`3` pair stay in the machine. **The golden does not
grade it** — its trap column is still `Ioc`/`Priv`, because a vector is not a trap class (`CHK` and a
divide are runtime decisions, `TRAP #n` has no trap class). A one-off machine-side witness that does:
run every word through `SingleStep`, capture the vector `EnterExceptionAsync` actually took, and compare
it to `Decode.Vector`; that instrument is `#154`'s to keep, not the golden's. `Emulator.LastFrameVector`
already carries it, **but the single-step boundary zeroes it at the end of every step** — a read after the
step is always 0, so move that zero to `SingleStep.Load` (where `LastDispatch`'s already is) or read the
field at the entry rather than after the step.

## The bank's register file and size (`#89`, cut 2)

`Decode.RegisterFile` (`Data`, `Address`, `Temporary`/`AT`, `Usp`, `MovemList`, `None`) and
`Decode.DestinationFile(op)` answer **the destination phase's** file, keyed on `IRD`; the eight
ALU-destination sites read it through one `AluIntoRegisterAsync(file, …)` — **one entry over two
listings** (`AluIntoDataRegisterAsync`'s block and `AluIntoAddressRegisterAsync`'s), not one body:
merging the two bodies re-indents both `ours:` listing blocks and moves every charge off column 104. The phase is in the name because the bank is asked once per operand (the rule that keeps
`A3` at `None` for `OR.l <ea>,Dn`): never write a `File(op)` that answers both slots, and never
derive the file from "the destination operand of the mnemonic" — in `EOR.l Dn,<ea>` the
destination is RY and in `OR.l <ea>,Dn` it is RX. `AT`, `USP` and a `MOVEM` list are named and
not returned: a `MOVEM` walk's file is its list's line, which `MovemRegister` already names.

**A size is two questions.** `Decode.Size`/`FtuSize` is the **encoding's** field — the clocks
table and every *form* test ask it (a shift's memory form reads 3, `MOVEM`'s bit 6 reads 2/3) —
while `Decode.OperandSize(op)` is the **operand's**, and `Make` overrides the two families where
they differ (a shift's memory form → 1, `MOVEM` → bit 6). A `MOVEM` script cannot read `FtuSize`
at all: the walk overwrites `_ftu` with the register list. After the cut, every `(op >> 6) & 3`
left in the scripts is a form or ledger test; `M68000.Timing.cs`'s is a **shape** key and stays.

The golden cannot see either answer (no column carries a register number or a size): the corpus
is the witness. The interface row is the other check — `RegisterFile` must stay `internal`, or
`cpu-surface` diverges.

## The scripted terms — the port's ledger lives in the decode (`#89`)

The 43 `IsScripted*` predicates are `Decode.IsScripted*` (`M68000.Decode.cs`, "the scripted terms"),
not `M68000.Scripts.cs`: the dispatch, the ten line handlers and `M68000.Timing.cs`'s ledger rows all
ask the decode, so opcode-mask arithmetic about *which script block claims a word* has one home. The
terms are the listings' encodings and **not** a `Family` membership test — `AluLong` covers seven
families in two opmodes, `AluWord` adds the word immediates and quicks that share its tails, `MOVEM`
shares line C's opmode 6 with `AND`. A dispatch mask that has a term (`CHK`'s `0x01C0`) must read the
term; the masks still inside handlers (operand fields, `EXT.W`, `TRAP`, MOVE-from-CCR, `SUBX.w`, …)
are the ticket's remaining tail — do not bulk-move them without the golden at each step.

## Moving a mask out of a handler (the port's last slice, `#89`)

One recognition at a time: add the term beside its neighbours in "the scripted terms", ask it **at the
same site and in the same order** as the mask, and keep the `Claim` string untouched — then the golden is
**byte-identical**, which is the whole proof that the move changed nothing (the handler column is the
`Claim`, not the term). If a slice needs a new claim, the table must be regenerated *on the parent with the
instrument added and nothing else changed* — a table regenerated on the child proves nothing. Then the
corpus, ~16 s: a re-expressed recognition can still reroute which script a word reaches (the golden sees
the path, the corpus sees the semantics).

Two traps that bite this slice:

- **The order of the tail dispatchers is load-bearing.** `Line9Async`/`LineDAsync` must test
  `IsScriptedExchangeLong` before `IsScriptedAluLong`: hoisting the ALU term routes `ADDX.l`/`SUBX.l` into
  `AluLongAsync` and moves the Debug boot digest (`78e5823b` → `7af9867e`,
  `research/async-performance-optimization.md` §180). A mask replaced by a term is a re-expression; a test
  *moved* is a behaviour change.
- **A mask that a term already covers is a stale duplicate.** `size == 2 || (size == 3 && opmode == 7)`
  was `IsScriptedAluLong` all along, and line B's CMPM test was `IsScriptedCmpm`; grep the term's own mask
  before writing a new one. Conversely, the masks that *stay* in `M68000.Instructions.cs` are operand
  reads — a register field, the sign of a quick, one family's direction, `DIVU`/`DIVS`'s bit 8 inside one
  block — and `M68000.Timing.cs`'s shape rows are a *timing* ledger: neither is the dispatch.

## Planning a decode batch: the queue must add up

A ticket that names a class of words ("the illegal effective-address classes", nine and a half thousand
of them) is a *summary*, not a checklist: its buckets overlap each other and are cut by a different rule
than the one you will edit by — one `mode 001` bucket spans eleven families. Plan in **families**, because
a family's legal set is one term list and one dispatch site, then:

- **Make the slices disjoint and check they sum to the verified total.** 51 families, twelve slices,
  exactly 9 796 words: every slice's golden diff then has a known size before it is written, and a family
  forgotten on the way shows as arithmetic that does not close — the cheapest proof a plan can carry.
- **Order by what a witness can see.** The one-word canon first (it proves term → `Ioc` → vector 4 → the
  machine's own column on a one-line diff), then a family whose whole class is one test, then the lines.
- **Let a family that already has its own ticket stay there** and link it instead of absorbing it; a slice
  list that steals another ticket's family is how two sessions edit the same term list.
- **Name the successor honestly.** The map's lettered route and the last handoff frequently name different
  next tickets; the brief states both, which one this ticket's blockers unblocked, and that the owner
  picks — a session that quietly chooses one leaves the other looking closed when it is not.

**Reading a state list offline, when the corpus has no record for the shape.** `microcode-walk.py --op`
needs the fetched microcode ROMs (`scripts/fetch-m68000-microcode.sh`, not vendored); the generator does
not: `python3 research/vendor/m68000/m68000gen.py sdf research/vendor/m68000/m68000.lst out.cpp` writes the
reference core, and every handler's state list is readable there — the illegal entry is
`state_illegal_df` (`trac1`/`trac2`/`trap3`/`trap4`, saved PC `m_pc − 2`, vector offset `0x0010`), which is
why the illegal and the trace entries share a prologue.

## The illegal-class batch: one term list per `Enter…` group (`#154`)

The class of words the part traps on and the core used to execute is **closed**, and the shape that
closed it is the reusable part:

- **A family whose class test lives in `Vector` is not finished** (`#81`, `MOVEM`). After `#154` every
  `Enter…` group answered `Illegal` outside its term list — except the one family whose refusal was
  written in its *script*: `A1` claimed the whole block, so the golden kept naming the family, and the
  words trapped only because the script asked `Vector` on the way in. Move the class list into the
  decode's `A1` and let the dispatch's `Ioc` branch trap, then the script's arm is unreachable and stays
  as the record of what the part refuses.
- **An encoding's own bit is not a class.** `MOVEM <ea>,<list>` is `0100 1100 1s mmm rrr` and the `1` of
  `1s` is **bit 7**: `0x4C00`–`0x4C7F` clears it, holds a *legal* load class and has no term in the
  listing — 72 of those 128 words ran a register-list walk over an address the EA machine had built. No
  class test can see such a defect, so the arm's predicate is the arm's whole set (classes **and** the
  encoding's bits), and it is named for the arm, not for the class list. When a predicate like this
  exists (`MovemEaEncoded`), check that the `Enter…` group already asks it — a defect that survives a
  batch of 9 584 fixes is a site the batch never reached, not a new class.

- **Transcribe the listing, not the manual.** `research/vendor/m68000/m68000.lst` says things the manual
  does not print: `sub.b D0,(A0)` (`0x9110`), `add.w D0,(A0)`, `cmp.b D0,(A0)` are decoded and executed,
  `as` is a source only for ADD/SUB/CMP's word and long forms, and `BTST`'s class list is wider than the
  three writing bit operations'. Derive a family's classes by *applying the listing's masks* (the census
  script does exactly that) and then express them; a table read from the manual over- and under-restricts
  in both directions.
- **Four sets carry all 51 families**: `DataAlterable` (`ds` + memory alterable), `MemoryAlterable` (the
  same without `ds`), `DataSource` (every class but `as` and mode 7's reserved three) and
  `DataOrAddressSource` (that with `as`). Each `Enter…` group answers `Family.Illegal` outside its own,
  and nothing else changes: the 78 predicates are `Only` over `TryDecode`, so the golden's family,
  handler and trap columns follow `A1` by construction.
- **Cut the slices by method, not by family.** A family table and the code disagree: DIV/MUL live inside
  lines 8/9/B/C/D's groups, `Scc` inside the quicks, MOVE from SR inside the single-operand switch, and
  MOVE to CCR/SR in CHK's and NBCD's method. Three of a per-family plan's slices then land in one commit;
  say so with the numbers instead of forcing artificial splits.
- **The branch moves the handler column for every word that already answered `Illegal`.** It comes before
  the handlers (`S_ILLEGAL`'s position), so a first diff of ~10 000 lines is 9 925 handler-only moves
  plus the slice's own words — not a mistake in the term list.
- **Pass `Decode.Vector(op)`, never a literal 4**, to the entry: lines A/F take the same branch and must
  keep vectors 10 and 11 (`ILLEGAL_LINEA`/`ILLEGAL_LINEF` grade it).
- **The machine's witness is `decode-vectors`** (Debug, in the gate): one step per word, `LastFrameVector`
  against `Decode.Vector`. Zero the field in `SingleStep.Load` (and at the top of the machine's loop), not
  at the boundary, or every read after a step answers 0. Exclude and print, in the row's own line, only
  the families whose vector is a *value's* decision (`CHK`/`DIV`/`TRAPV`) and the branches (the
  displacement is the opcode's low byte, so an odd one is an address error). **`MOVEM` was excluded as a
  family for `#81` and the exclusion retired with it** (`60 167 / 60 167`): an exclusion is a loan against
  a ticket, so keep the count in the row's line and delete it in the commit that pays the loan.
- **EmuTOS executes exactly one of those words, deliberately**: `0x7300` at `e0a536` is its NatFeats probe
  (`bios/natfeat.S:49`, `.dc.w 0x7300` with `vec_illegal` aimed at its own failure path). So any change to
  the illegal entry moves the boot pair and **both** `check-scu-trace`/`check-mfp-trace` boot legs at
  frame 2.2 (1 421 432 ticks) — one cause, three records, and the blessing is the owner's.

## Porting a decode slice onto a rewritten engine

- **Port the net content, do not rebase commit by commit** when `main` has rewritten the files the
  branch touches: `git diff <base> <tip> -- <paths> > p; git apply -3 p` gives the same conflict hunks
  once instead of once per commit.
- **`git diff --quiet <base> main -- <file>` first**: a large self-contained file (`M68000.Decode.cs`)
  that `main` never touched comes across with `git checkout <tip> -- <file>`, merge and all.
- **The engine's dispatchers return `SimTask`**, so a Debug `Claim` cannot sit between two statements —
  `Claimed(path, task)` is the shape. And a helper that answers a value must answer `SimTask<T>`:
  `await`ing a `ValueTask<bool>` inside a script is `CS0315`.
- **Re-run `tools/cpu-dissection/gen.py`** after touching `src/TheST.Machine/Cpu/`; `Gen/Sync` and
  `Gen/Folded` are generated and compiled, so a stale copy is a Release build failure.

## Traps

- **A harness command that reads a `#if DEBUG` core member must be `#if DEBUG` itself.** `validate.sh`
  builds Release too, and `CS1061` on the missing field fails the Release build even though
  `Program.cs` never calls the command there. Wrap the command's file and its `switch` case in
  `#if DEBUG`; the `[Conditional]` call sites then compile in both configs.
- **An internal record + `<InternalsVisibleTo Include="validation-harness" />`** is how the dispatch is
  instrumented without touching ADR 0015 §1's freeze — `cpu-surface` reflects over public members
  only, so an internal field reads 0 divergences while a public one would need the allow-list.
- **Generate the golden on the parent with the instrument added and nothing else changed** (a
  worktree at the parent, the instrument files copied in), and require the child to reproduce it byte
  for byte. Copying the same files into both trees is the point: the answer is the parent's, the
  witness is the instrument. Diff the two files, not just each against the golden.
- **A one-instruction run on a minimal state is enough** (all registers zero, SR `0x2700`, stacks in
  the test bus's RAM, `pc = 0`, prefetch = opcode, 0). The dispatch runs before the first access, so
  operands cannot move it; `bus.Clear()` per word keeps the next word's frame writes out of the last.
  The whole table takes ~1.2 s in Debug.
- **The first facts are the sanity check**: Move 10 752, Illegal 9 925 (A + F = 8 192 plus 1 733),
  Moveq 4 096, Bcc 3 584, Or 2 944, And 2 752, Add/Sub 2 688. And the column that matters: 288 of
  LEA's 512 and 28 of PEA's 56 script-claimed words carry `IOC` — FINDINGS row 90, per word.
- **Trap is static and it is the decode's own answer**: the column prints `Decode.Ioc` and `Decode.Priv`,
  two outputs of the same AND plane as `A1`/`A2`/`A3` (both `internal`, reached through
  `InternalsVisibleTo`), plus `10`/`11` for the A/F lines. Never re-derive it in the harness: a second
  derivation agrees with itself while both are wrong, and a term added to `Priv` would move nothing in the
  table. The size bit alone is not enough — the word immediates share `Family.Ori` with the SR form, which
  is why `Priv` names `0x007C`/`0x027C`/`0x0A7C` exactly.
- **`A2`/`A3` do not appear in the table, and must not be forced in.** They are lookups the scripts make,
  not dispatch paths: a `Claim("a2:…")` replaces `script:immediate-long` with `a2:Memory` and loses the
  word/long size and the script name. `A2`/`A3`'s witness is the corpus (a wrong `A3` writes where it
  should read; a wrong `Priv` lets a user-mode `STOP` through), and `Ioc`/`Priv`'s is the trap column.
  `A3` answers `None` for a family with two effective addresses — the phase is the script's own state.
- **What the trap column still cannot see, and how to count it: the words no term claims.** *(Closed,
  this time for good — `#154` fixed 9 584 and `#81` the last 212, and the census now reads **0 / 0 on both
  tables with an empty queue**.)* Two independent tables agree. Apply `research/vendor/m68000/m68000.lst` — the listing the core is transcribed from, 1 528
  terms, checksummed beside it — as a PLA does, `word & mask == opcode` over all 65 536: **9 795** words no
  term claims are named a family by the decode, and **0** the reverse. Upstream's decode map
  (`tests/680x0/68000.official.json`) reads **9 796 / 0**. Exclude lines A/F from the listing's side (it
  carries them as `linea`/`linef`, not instructions), and know the one word between the counts: `0x4AFC`, the
  canonical ILLEGAL, which the listing has an explicit term for and this decode calls `Tas` (`script:tas` in
  the handler column). `research/vendor/` is not carried by a fresh worktree; the main checkout has it.
  **Re-derive it, do not retype it**: `python3 scripts/decode-illegal-census.py [--listing <m68000.lst>]`
  prints both totals, the one word between them, and the queue by family **and** by dispatch site. Two
  traps it encodes: **the map's values are the string `"None"`, not JSON `null`**, so `is None` in Python
  matches nothing and reports a clean zero; and the listing's own `linea`/`linef` terms must be excluded or
  lines A/F count as claimed instructions.
- **Cause, and the inference that must be declared when the count is quoted.** `A1` claims the line, and the
  *destination class per operation* is an `A3` term whose absence is IOC, so those classes ride the scripts as
  silent `return`s (`0x8180` `OR.l D0,A0`, `0x7100` `MOVEQ` bit 8 set, `0x1040` `MOVE.b <ea>,A0`). Neither
  corpus can grade it — both generators emit only encodings MAME decodes — and **neither table says "vector 4"
  per word**: that is the generator's `illegal` state (`[0x1c0, "illegal", 4]`) plus the manual's rule. Say
  which table you compared against and which clause is convention, not reading; FINDINGS row 92 carries it.

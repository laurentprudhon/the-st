# the-st — `#89`'s last slice: the IRD bank, cut by decision

> **EXECUTED — cut 1, the vector** (2026-12-03). `Decode.Vector(op)` and `ExceptionVector` are in
> (`edd24d1`, on `89-decode-golden` rebased to `main` `74e5210`); all 22 instruction entry sites read
> them, the interrupt's autovector and the group-0 pair stay. Golden **byte-identical**
> (65 536 / 65 536); MAME **317 500 / 317 500** state and exact-clock; CLK full **863 265 / 1 000 060**
> (exact-clock 819 372, 58 green / 66 red — the documented set); folds **`c637ed7a… / bfff33b1…`,
> desktop executed 1123, 40 486.2 pops**; `runs/20261203T003329Z/shape` — corpus/folds/interface PASS,
> G8 delta median **+0.18 ms** (parent 11.93 / 11.27 / 11.44 vs child 11.99 / 12.22 / 11.62 at
> n 799), the absolute row red on the **parent** too (host-bound, not re-blessed). A temporary
> machine-side probe (removed before the commit) saw **12 071** one-step entries and every vector
> equalled `Decode.Vector`. `scripts/validate.sh`: every row green except G8 **11.03 of 11.00 ms**
> (`runs/20261203T003908Z`), the budget row host-bound as above.
> **Not executed: cuts 2 and 3** (which register file, which size) — they are the next brief,
> `docs/handoffs/the-st-89-register-file.md`. `#154` stays open and is that brief's user.

**Repo**: branch `89-decode-golden` at `6095fac` (rebased on `main` `e42e822`), pushed.
**Next ticket**: still **`#89`** — *the decode: A1/A2/A3 as named C#, the IRD PLA bank, and a 65 536-opcode
golden*. The golden, A1 and A2/A3/IOC/PRIV are in (`docs/handoffs/the-st-89-after-a2a3.md` is the state of
play). **This brief is the bank** — the ticket's third and last structural piece — plus `#154`, which it
unblocks.

## 1. What the bank is (and what it is not)

`m68000-silicon-implementation.md` §9, Galibert: *"There are more or less 70 signals coming from the micro or
nanocode … The 70→200 expansion is controlled by a ton of PLAs keyed on the IRD register. Plus other things
are fully PLAd, like the exception/interrupt vector addresses."* ijor, on what the nanocode does not say: it
does not say *"if RX and RY are address or data registers … or if RX is actually the temporary register, the
USP, or actually from a MOVEM register list."*

So the bank is the layer between the nanoword and the 200 control points, and **its truth tables are not
public** (§12 of the same record). That is the one thing this slice cannot fix: it is not a transcription of
a dumped PLA, and the code must say so where it could be mistaken for one. What it *can* do is name the
decisions, one function each, keyed on `IRD`, in the place a reader looks for them — and let the corpus
grade each.

Four decisions, and only three belong here:

| decision | today | who owns it |
|---|---|---|
| **which vector** | 25 literal `EnterExceptionAsync(n, …)` call sites (§3) | **this slice** |
| **which register file** | `AluInto*Data*Async` vs `…AddressRegisterAsync`, `Set16H`/`Set16L`, the MOVEM walk, `FtuMode`/`FtuRegister` | **this slice** |
| **which size** | `Decoded.Size`, `SizeMask`, `SizeBytes`, the byte lane (`UDS`/`LDS`) | **this slice**, and it is nearly done — `Decoded` already carries it |
| **which exception** (the group-1/2 frame class, `SSW`, the saved PC) | `SavesInstructionAddress`, `FrameSavesOnFetch`, `BusStatusWord()`, `_frameFetchPc` | **`#93`** — do not duplicate it here; the bank *names* the class, `#93` gives it a latch |

## 2. The cut order

1. **Which vector** — the first cut, defined in §3. Smallest, and the one whose wrongness the corpus sees
   hardest (every record's frame carries the vector fetch). It also gives `#154` its machine half.
2. **Which register file** — the biggest readability win, and the last thing `A3` needs before it can answer
   a two-address family (`OR.l <ea>,Dn` reads one file and writes another).
3. **Which size** — mostly a matter of deleting what the scripts re-derive; `Decoded.Size` is the answer.
4. Then **`#154`** — the 9 796 words — because its decode half is the term list this bank writes.

## 3. The first cut in detail: which vector

`EnterExceptionAsync(vector, level, leadingReadAt)` is the one door, and the vector is a literal at every
site that knocks on it:

| vector | sites |
|---|---|
| **4** (illegal) ×12 | eight in `M68000.Scripts.cs` — `JumpAsync`, `JumpSubroutineAsync`, `MovemStoreAsync`, `MovemLoadAsync`, `TestAndSetAsync`, `NegateBcdAsync`, `LeaAsync`, `PeaAsync` (the illegal-EA arms of eight families); four in `M68000.Instructions.cs` — the two `MOVE`-from-`CCR` arms (`:571`, `:674`, the 68010 probe) and line 4's two fall-throughs (`:828`, `:996`) |
| **5** (divide by zero) ×2 | `DivideUnsignedAsync`, `DivideSignedAsync` |
| **6** (`CHK`) ×2 | `CheckAsync`'s two arms |
| **7** (`TRAPV`) ×1 | `TrapOnOverflowAsync`, and it is the one site with `leadingReadAt` |
| **8** (privilege) ×1 | `PrivilegeCheckAsync` — the only site, since A2/A3's slice |
| **9** (trace) ×1 | the boundary |
| **10 / 11** ×2 | the dispatch's `$A` / `$F` cases |
| **32 + n** ×1 | `TRAP`, and the vector is the opcode's own field |
| **2 / 3** ×1 | the group-0 fault entry (`addressError ? 3 : 2`) |
| **24 + level, or the acknowledge's byte, or 24** ×1 | `CheckInterruptAsync` — the "fully PLAd" interrupt/vector addresses of §9 |

The deliverable: `Decode.Vector(op)` next to `Ioc`/`Priv` — the instruction's own exception vector, keyed on
`IRD`, `internal`, one named answer per class (`Illegal`, `Privilege`, `Trace`, `Trap`, `Trapv`, `Chk`,
`DivideByZero`, `LineA`, `LineF`, `None`), and the sites read it instead of a literal. The interrupt's
autovector table stays in `CheckInterruptAsync` unless the same function can carry it without inventing
state; the group-0 pair likewise (`2`/`3` is the *fault*'s class, which `#93` names).

**Witness**: the corpus. MAME's records carry the vector fetch as a transaction, so a wrong vector moves
every record of that family; `--clocks`/`--trace` show the entry's shape. The golden does **not** grade this
(the trap column is static `Ioc`/`Priv` + `10`/`11`), so the corpus is the whole witness — and the golden
must stay **byte-identical**, which says the literals were replaced and nothing else moved.

## 4. The bar

Every slice: `decode-golden` **byte-identical** (65 536 / 65 536, four columns) unless the dispatch moves, in
which case the handler column is a re-bless the owner words with the diff in hand. MAME **317 500 / 317 500**
state *and* exact-clock; CLK full **863 265 / 1 000 060** (exact-clock 819 372), red set unchanged; folds
**`c637ed7a… / bfff33b1…`, desktop executed 1123, 40 486.2 pops**; `cpu-surface` 0 divergences; `gen.py`
Sync+Folded Release builds; `scripts/validate.sh` PASS.

**G8**: `parent + 0.3 ms` at equal `frame_n`, never above 11.0 ms — and the absolute row is host-bound on
this box (11.1–11.9 for *both* trees while a sibling session boots; this session's nine pairs gave −0.52 …
+0.34, median +0.02). Quote the median of three interleaved pairs, quote the spread, and never re-bless or
tune for it.

## 5. Traps

1. **Do not grow the surface.** `A2`/`A3`/`Ioc`/`Priv` are `internal` for a reason: the plane's vocabulary is
   the die's, not the manual's (ADR 0015 §1, §2). `Vector` goes the same way — and if it returns an enum,
   that enum is `internal` too (`AluLong` had to become `internal` for exactly this: CS0050).
2. **A vector is not a trap class.** `Ioc`/`Priv` answer *whether* the encoding traps, statically; the vector
   answers *where* the machine goes. `TRAP #n` has a family, no trap class, and vector 32+n; `CHK`'s 6 is a
   runtime decision (the value, not the encoding) — so `Vector` cannot be folded into the golden's trap
   column without changing what that column means.
3. **`PRIV`'s site must stay `PrivilegeCheckAsync`.** Its position — before the family's first access — is
   why a user-mode `ORI`-to-`SR` reads no immediate word (1 207 + 1 301 + 1 222 records were 4 clocks over
   before it). A vector lookup must not move it.
4. **`TRAPV`'s `leadingReadAt` is the script's state, not the vector's** (`trpv3` reads the word two past its
   opcode). Rewriting vector literals must leave `EnterExceptionAsync`'s three parameters alone.
5. **Re-derivation is the thing to remove, and the thing that can bite.** `(op & 0x00FF) == 0x7C` for the SR
   forms, `op == 0x4E73` for `RTE`, `(op & 0xFFC0) == 0x4E80` for `JSR` — each is a second table beside
   `A1`'s. Moving them into the decode is right; moving them *differently* is how two tables drift. The
   golden's `FamilyOf == A1` assertion is the model: an aggregate asserted against the entry points.
6. **`#154` is the user of this slice, not its sibling.** Its decode half is "the legal EA class and size per
   operation" — write it here, once, or it gets written twice.

## 6. Reading list

`#89` and its four comments (the three slices' numbers); `docs/handoffs/the-st-89-after-a2a3.md` (the state
of play and the plane's shape); `docs/handoffs/the-st-89-after-a1.md` (the terms);
`research/m68000-silicon-implementation.md` §7 (A1/A2/A3), §9 (the bank, and the 70→200 expansion), §12
(what is not published); `design/cpu-silicon-todo.md`'s §9 rows and its "in one place" list (items 4, 5 and
8 are the bank's neighbours); `design/cpu-silicon.md` §4 and §6; `M68000.Emulator.cs`'s `Instruments` (the
display pair that must keep composing on read); the skill `the-st-68000-core` §2, §7 and
`references/decode-golden.md`; `tests/680x0/FINDINGS.md` rows 88, 91 and 92.


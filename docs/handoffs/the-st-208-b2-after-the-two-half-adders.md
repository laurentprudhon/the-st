# `the-st` — `#208` B2, after: the address adder as two halves — the study, and the ruling that closed it

**Written 2026-12-11 on `208-b2-the-two-half-adders`, numbers taken on this branch's base `2885734`.**
The brief is `the-st-208-b2-the-two-half-adders.md`. All four phases landed on 2026-12-11: the study
(§2, §3), the owner's ruling **(b) — recorded as accepted** (§7), and the row it closed. No code line
moved on the branch: the ruling is one the code already answered.

## 1. The commits, and what each was allowed to touch

| commit | what it is | files |
|---|---|---|
| `6ce9462` | the brief's phase 1 — the two stale rows, the two stale member names, the `+8` | `design/cpu-silicon-todo.md`, `design/cpu-bottom-up.md`, `design/cpu-silicon.md` |
| `8a2f9ad` | the same file's rows that five landed tickets had already overtaken (below, §5) | `design/cpu-silicon-todo.md` |
| `fb0bf1a` | this record, and the brief revised as the program for the remainder | `docs/handoffs/` |
| the ruling | **(b)**: row 6, the two 10 × 16 cells, the §10.1 row, and the map's two rows read `deliberately not modelled` | `design/cpu-silicon-todo.md`, `design/cpu-silicon.md`, this record |

No code line moved on this branch, so every witness below is a *re-take*, not a verdict: the branch's
whole content is prose about a tree that did not change — and that is the ruling's own argument, since
the tree already answered the question and the record exists to say so out loud.

## 2. Q1 — does anything in this model hold an address whose two halves are written apart?

**No, and the count is the answer.** `_au` is referenced 1 558 times over 852 lines in 14 files, but

| shape | count |
|---|---|
| references | **1 558** over 852 lines, 14 files |
| lines that are the microcode listing's own transcription (`// … m_au = m_au + 2 …`) | **736** |
| lines of code | **116** |
| code statements that *write* `_au` | **19** |
| sites that read or write **one half** | **0** |

The 19 writes, by role:

- **6 atom bodies**, `M68000.ControlStores.cs`: `AuPlus(AuConstant)` (`_au = (uint)((int)_au + (int)constant)`),
  `AuEqualsAt`, `AuEqualsFtu`, `AuEqualsDataRegister`, `AuMinusOne` (`_au--`), `AuPlusOne` (`_au++`).
- **11 direct sites**, `M68000.cs`: the `PC` setter (`set => _au = value`), the five `_au += 2` where a
  program read moves the adder (#195), `Cycle`'s `_au += (uint)pcAdvance`, the two refill targets
  (`_au = target + 4`), the prefetch's `_au = address + 2`, `ResetSequenceAsync`'s `_au = await
  ReadLongAsync(0x00000004)`, and one `_au += 4` at the reset's tail.
- **2 in `M68000.SingleStep.cs`**, the harness's state load (`cpu._au = state.Pc + 4`).

Zero half-reads was measured, not assumed: no `High16(_au)`, no `Low16(_au)`, no `(_au >> 16)`, no
`_au & 0xFFFF`, no `(ushort)_au`/`(short)_au` in any of the 14 files. The two-byte idiom the file *does*
have — `Set16H`/`Set16L` over one cell (`M68000.Registers.cs`, ADR 0015 §3) — is never pointed at `AU`,
because nothing on this machine writes half an address.

**#210 removed one of the nineteen.** `ReadCycleAsync`'s `pcAdvance` branch had not executed since #195
moved the step into the five reading states, so the tip counts **18** writes and ten direct sites in
`M68000.cs`. This census is `2885734`'s, and that is why it says 19 — the number moved because a site was
deleted, not because it was miscounted.

So the split has no behaviour to express. It cannot move a record; it can only change what the code
looks like. (A first count of 17 omitted the two `cpu._au` sites because the pattern excluded a leading
dot — the kind of miss that makes "17" and "19" two different tickets; this one says 19 and names them.)

## 3. Q2 — what would the two cells buy that a row cannot?

The map already assigns them, to a file that does not exist. `design/cpu-silicon.md` §1's bottom band:

> `M68000.Address.cs` | `ADDRESS HIGH` (high words + `AUH`), `ADDRESS LOW` (low words + `AUL`), the
> address bus `AB(h)`/`AB(l)`/`AB(d)` and its couplers | the 32-bit adder as two 16-bit halves, …

and the same section: "the three still empty are `Address`, `Data` and `InstructionRegisters`". §3's
state table gives `_au` as `AU`, `AUH`, `AUL`, owned by "Registers (AU) / Address (the halves and the
adder)". The reading's row (§5.2's naming table) is

> | AUH, AUL outputs | register A (high, low) | registered adder result, can be copied to PC |

and §5.1 places them: "the **High** section holds the upper 16 bits of every 32-bit register plus a
16-bit arithmetic unit (AUH); the **Low** section holds the lower halves of the address registers, the
PC and the address temporary, plus AUL"; §10.1 draws the conclusion, "the AUs form a 32-bit address adder
split across sections".

**The owner has already ruled on exactly this move, once, for every register that has it.** ADR 0015 §3:

> One field per register (`D0`–`D7`, `A0`–`A6`, `USP`, `SSP`, `AU`, `AT`, `DT`). The High/Low/Data split
> … is a *layout* fact … with no behavioural consequence on this machine. It appears as the named
> accessors the microcode already uses (`Set16H`, `Set16L` over one field) … Splitting the storage into
> three arrays would cost G8 for nothing, and G8 is the reason this is a decision rather than a style
> note.

`AU` is named in that list. The two cells would be the section split applied to one register — and the
section structure itself is row 11 of the todo, "*out of scope for a functional core*". So the honest
reading is that the shape claim reads the same whether one cell or two back the atoms: nothing in this
model can tell the difference, and the die cannot either without the six lanes that are not modelled.

What (a) would buy is therefore one row of a map: `Address` would hold one of the three things the file
is named for. What it would cost is §3 of the ADR, a carry that pays for itself only if the lanes exist.

## 4. The bar, re-taken on the branch (docs only)

| witness | reading | how |
|---|---|---|
| `cpu-tests --corpus mame` | **317 500 / 317 500** both columns, exact-clock 317 500 (100.0 %), T2 corrections 4 445 | `runs/B2/cpu-tests.log` |
| `decode-golden` | **65 536 / 65 536** words match | this tree |
| `check-bus` | **24 `ok`**, PASS | this tree |
| `comment-states --check` | **0** in 14 file(s) | this tree |
| folds, colour / mono | `4c060260…` / `59ceddae…`, desktop 786, 37 646.5 pops; `b60344df…` / `b475e68b…`, desktop 776, 40 301.3 pops | gate `20261211T061632Z` |
| G8 | **red on the absolute row, both sides**: desktop window parent 7.94 / 7.56 / 7.50 vs child 8.02 / 8.07 / 7.75 (deltas +0.08 / +0.51 / +0.25, median +0.25 — inside `G8_SLACK` 0.3), pops a frame 37 646.5 both sides; the **parent alone**, on a quiet box afterwards, reads **7.43 ms** against the 7.00 budget | gate `20261211T061632Z`, then a parent-only boot |

The parent's own readings are identical by construction: this branch changes no code, so every row above
is the tree's, and the gate's job here is to prove the branch did not touch the machine while it edited
prose. It did prove that — corpus, folds and interface all PASS on the branch — and its one red row is
the host's: the **parent alone** reads 7.43 ms on this box after the gate, with no child in the
comparison at all, so today's box is about 6 % over a budget the same tree met at 6.4–6.7 ms on
2026-12-10. A red G8 is not a licence to merge on its own, so the branch went to the PR with all three
readings and the owner read them: he said to merge the doc-only change, and the red row stays here, in the
bar, where the next session will find it rather than rediscover it as a regression.

## 5. Found beside the ticket, and where it went

The brief names two stale rows in `design/cpu-silicon-todo.md`. The file had drifted much further: five
tickets landed after its 2026-11-27 pass and their rows still read as open work. Each is corrected in
`8a2f9ad`, against the member that exists:

| row | what it said | what landed |
|---|---|---|
| 2 `DCR` | "absent, `1u << bit` inline" | `_dcr`, `DcrEquals`, `Decoder4To16`, `BranchCondition.D4` (#92) |
| 3 `PREN` | "absent, a `for` loop" | `_pren`, `LoadPren`, `StepPren`/`StepPrenReversed`, `PrenEmpty` (#92) |
| 4 `FTU` | "absent, `size`/`mode`/`reg` locals" | `_ftu`, `SetFtu`, `FtuSize`/`FtuMode`/`FtuRegister` (#87) |
| 5 the AU as counter | "`MultiplyAsync`'s local counter, `_au + 2` everywhere" | `FtuConstant(15)` → `AuEqualsFtu()`, `BranchCondition.Auz`, `AuMinusOne()` (#92, #195) |
| 8 access class | "none" | `AccessClass` (#88) — half: the label's mode × type is still implicit |
| 9 `INL`/`TPEND` | "absent, no latch" | `_inl`, `_tpend` (#87) |

and the §5.2 10 × 16 table's three cells, the summary's aligned/differences columns (§5.2 26/5 → 29/2,
§5.3 3/3 → 5/1, §6.2 1/4 → 4/1, §10.1 3/2 → 4/1, §10.3 1/2 → 2/1 — moved by exactly the rows that
landed, with a note saying whose pass the counts are), and the "four that matter most" list, three of
whose four items were closed tickets. The list now names the rows that are still differences, and row 6's
own cell carries this ticket's counts.

Also corrected: `AuPlusTwo` (gone in #91 — replaced by `AuPlus(AuConstant)`) and `ConstToFtu` (renamed
`FtuConstant` by #91, and not the adder's constants ROM) in `design/cpu-silicon.md` and
`design/cpu-bottom-up.md`, plus `AuZeroOnSixBits` in the latter, which the tree spells
`BranchCondition.Auz`.

Not filed as a ticket because it is not work anyone still has to do: it is a document asserting things
about a tree that changed under it, and the file's own convention (row 7 reads "closed by #88") is to say
so in place.

## 6. The traps that were real, numbered for the next session

1. **The brief's "1 558 sites" is a reading of the file, not a size.** 736 of the 852 `_au` lines are the
   microcode listing transcribed into comments; 116 are code, and 19 statements write the cell. Any plan
   that starts from 1 558 is planning to rewrite a comment block.
2. **A count with a pattern in it is only as good as the pattern.** `(?<![\w.])_au` finds 17 of the 19
   writes; the two it misses are `cpu._au = …` in the harness. Count twice, by name, before quoting.
3. **The two tables this ticket was told to correct had already been overtaken five times.** A brief
   written from a design doc inherits the doc's age; grep every member it names before editing it, or the
   commit that corrects "two rows" leaves four more lying.
4. **`design/emulator-limitations.md` is not where a shape difference goes.** Its §8 says it plainly:
   "the model comparison is `design/cpu-silicon-todo.md`, which is where this part's *code* residue
   lives"; the limitations file carries the part's *evidence* residue (six rows, C1–C7). A landed ruling
   on a shape belongs in the todo's own row, and the brief's "gets the row if it has none" is answered by
   that sentence rather than by adding one.

## 7. The question, and the ruling

**Ruled (b), 2026-12-11 — `AUH`/`AUL` are deliberately not modelled.** The owner's words: "(b), and you can
merge the doc only changes, after making sure once again that you don't impact the code." What that put in
the tree:

- `design/cpu-silicon-todo.md` row 6 — "deliberately not modelled", with ADR 0015 §3 as the rule and this
  record as the study; the 10 × 16 table's two cells and §10.1's adder row carry the same word, the way
  `PSW`'s row always has.
- `design/cpu-silicon.md` — `M68000.Address.cs` no longer claims the two cells (it keeps the couplers, the
  lanes and the constants ROM's arms), and the state table's `_au` row says *one cell*, the halves being
  §3's accessor rule.
- The row left "what matters most now": a decided difference is not a work item, which is why `PSW`'s row
  was never on that list either.
- **No code changed**, and none was going to: the ruling says the code is right as it stands.

What the ruling does *not* repeal: the die's two cells are real, the reading's §5.2 row is still true of
the die, and the difference is recorded as a difference. It is now **accepted**, with a rule that covers
the next 16-bit cell someone proposes, instead of being an open row that invites the same study twice.

### What the other order would have cost (kept for the reader who asks later)

The row's blocker was the owner's, and it was asked in one question with the counts above.

**(a) the split.** Two `ushort` cells behind the atoms, the carry explicit, in the file that owns the
adder (`M68000.ControlStores.cs`, where the atoms live) — 19 statements touched, 6 of them atom bodies
where `AUL`'s carry into `AUH` becomes the die's own carry, and 13 that go through a whole-value
accessor (11 in `M68000.cs`, 2 in `SingleStep`). The witness is the only one that can prove a
representation moved and a machine did not: `cpu-tests --clocks` and `--reads` dumps, `cmp`-identical per
record against the parent's, **plus** the corpus both columns, the two folds and G8 — because §3's "costs
G8 for nothing" is a prediction this landing would put a number on.

**(b) recorded as accepted.** `design/cpu-silicon-todo.md`'s row 6 gets the verdict row 10 has
("deliberately not modelled — the corpus compares one 32-bit `AU`; ADR 0015 §3 gives every register one
field with the halves as accessors"), `design/cpu-silicon.md`'s `M68000.Address.cs` row loses `AUH`/`AUL`
from what that file is owed (keeping the couplers and the lanes, which are #87/#91's and row 11's), and
the ticket is then three doc files with no code line and no witness to re-take.

The recommendation on the evidence in §2 and §3 was (b) — the split is ADR 0015 §3's own case, the corpus
cannot see either outcome, and the six lanes that would make the carry matter are out of scope — and the
owner took it, for the same reason plus a cheaper one: (b) is three doc files and no witness to re-take,
while (a) is nineteen statements and a G8 number the campaign would then have to re-cut.

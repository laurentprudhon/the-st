# #682 — the design docs' old answer rule: slot schedule, slot phase, next external slot

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` branch `475-book-answering-rule`
> tip `c9aed830` (the book's #475 corrections; the brief for #682 lands above it). Docs only
> (`design/`, `docs/adr/`): no code, no test, no fold. Ticket body: #682.

## Next ticket

**#682.** #467 corrected the answering instant in `design/system-control-unit.md`, ADR 0011 and the
GSTMCU study; #475 corrected the book. These design and ADR sentences still carry the old reading
(an answer on the external slot grid, a "slot phase" wait). Docs only; the authority is
`design/system-control-unit.md` §3's answer bullet and ADR 0011's 2026-12-20 correction blockquote.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 682-old-answer-rule-in-design /opt/data/the-st-wt/682-old-answer-rule-in-design origin/main
cd /opt/data/the-st-wt/682-old-answer-rule-in-design
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame   # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
bash scripts/verify-book.sh          # today: the book is green (48/48)
grep -rn -E "next external slot|external slot boundary|slot schedule|slot phase" \
  design/subsystems-spec.md design/cpu-core.md design/crossings.md \
  docs/adr/0009-the-68000-core-on-the-bus-contract.md docs/adr/0005-memory-on-the-same-wire-rules.md \
  | wc -l                            # today: 13 hits, the eight rows below among them
```

No dotnet build, no gate run: nothing here is code.

## 1. What the tree hands you

**The authority (read the first two).**

- `design/system-control-unit.md` §3's answer bullet (lines 137–147): an answering instant is one
  full bus cycle past the assertion on the CPU clock's own 4-tick grid — 16 ticks (4 clocks) later,
  whichever slot of the 16-tick window it stood in; the CPU's own cycle has no slot to lose; a
  granted master still waits on the grant, and a contended slot still costs 250 ns (two clocks).
  §5's client table (line 190) carries the same sentence.
- `docs/adr/0011-memory-owns-the-slot.md` lines 15–30: the 2026-12-20 correction blockquote —
  "a phase-0 answer is a legal `ICLK8B` edge too … one full bus cycle past the assertion on the CPU
  clock's own 4-tick grid … no count moves."

**The sites, at `c9aed830`** (`git grep -n` them again — lines move):

| file:line | what it says today |
|---|---|
| `design/subsystems-spec.md:167` | "the CPU/DMA answered at the next external slot" (within §3's item 6, the per-line slot placement answered by #20) |
| `design/cpu-core.md:31` | "the System Control Unit chooses the instant from its slot schedule" |
| `design/cpu-core.md:40` | "The \"round up to 4 clocks\" rule is the System Control Unit's slot phase and is invisible here." |
| `design/cpu-core.md:349–350` | "the System Control Unit chooses `t_answer` from its slot schedule … The 4-clock cycle is a minimum, not a constant (slot phase, overscan, bus grant)." |
| `design/crossings.md:146` (`AS` row) | "the exchange is bounded by the System Control Unit's slot schedule" |
| `design/crossings.md:148` (`DTACK` row) | "computed from the slot schedule; the CPU's wait state is its clock advancing to this record" |
| `docs/adr/0009-the-68000-core-on-the-bus-contract.md:48, 57, 325` | "from its own slot schedule"; "the \"round up to 4 clocks\" rule is the System Control Unit's slot phase"; "it chooses `t_answer` from its slot schedule" |
| `docs/adr/0005-memory-on-the-same-wire-rules.md:155` | "the cycle's *minimum*, with the answer instant (slot phase, overscan, bus grant) deciding the actual value" |

Not these (true of the chip's own timetable or the wire's vocabulary, leave them): `design/crossings.md:313`
("the slot scheduler" among the GSTMCU's blocks), ADR 0005's other "slot schedule" sentences about
the wire and the chip's clock (`:50, :84, :148, :167, :171`), `design/system-control-unit.md:326`
(the `next external slot owed` deadline name — the deadline list is unchanged), ADR 0008's and
`design/scheduler.md`'s "next external slot owed" rows.

## 2. The asks — the order to take them

1. **Rewrite the design sentences in place** (`design/subsystems-spec.md` §3 item 6;
   `design/cpu-core.md` §1 steps 2 and the wait-state paragraph, and Consequences #20;
   `design/crossings.md` §3's `AS` and `DTACK` basis cells). Keep each sentence's own claim label
   and say the corrected rule once: one full bus cycle past the assertion on the CPU clock's 4-tick
   grid (16 ticks), the CPU's own cycle has no slot to lose; a granted master waits on the grant, a
   contended slot costs 250 ns (two clocks).
2. **ADR 0009 and ADR 0005 keep their decision text.** Add one dated correction blockquote at the
   head of each, right after the Status line (the house shape — see ADR 0011 lines 15–30), pointing
   at ADR 0011's 2026-12-20 blockquote and `design/system-control-unit.md` §3; it names what did
   *not* move (no count, no rate, the 4 000 deliveries / 16 000 records, the crossing catalogue).
   The `#20` Consequences bullet in ADR 0009 is a consequence, not the decision: correct its
   sentence in the blockquote, not in place (ADR 0005's §Revision — 2026-11-07 line is a revision
   and may be corrected the same way).
   *Witness:* the grep in §0 returns only the sites left above (design/crossings.md:313, ADR 0005's
   wire sentences, the deadline names); `git grep -n "slot phase" design/ docs/adr/` is empty.
3. **No book edit.** The book was corrected by #475 and its `*Sources:*` lines cite ADR 0011's
   correction and design §3 directly; the sources check only resolves paths.

## 3. The bar to reproduce

- `bash scripts/verify-book.sh` → `the book is green` (`48/48 files pass`, appendices current, six
  fixtures `ok`), unmoved.
- `python3 scripts/check-book-sources.py --all` → `48/48 files pass`; `generate-book-manifest.py
  --check` current.
- `src`, `tools`, `tests` unchanged: `git diff --stat <base>..HEAD -- src tools tests` empty;
  `git ls-tree -r HEAD -- src/TheST.Machine | sha256sum` =
  `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9`.
- The record: `docs/handoffs/the-st-682-after-old-answer-rule-in-design.md`.

## 4. Traps

1. **ADRs keep their text** — a correction is a dated blockquote at the head, right after the Status
   line, pointing at the authority; the decision text below stays as written.
2. **Do not widen "slot schedule" into a lie in the other direction.** The chip's timetable is still
   a slot schedule for its internal clients (video, sound, refresh) and the deadline list still
   holds "next external slot owed". Only the *answering instant* is on the CPU clock's 4-tick grid;
   rewrite that claim and no other.
3. **`design/cpu-core.md:350`'s "(slot phase, overscan, bus grant)" names three causes that are not
   all the model's:** overscan is a recorded gap (the model gives the processor its slot on every
   line), a bus grant is real, the slot phase is the retired reading. Rely on ADR 0011 §2 point 3
   for the overscan wording.
4. **A correction that leaves counts alone should say so** — the ADR blockquotes name what did not
   move (deliveries, records, catalogue rows, rates).

## 5. Reading list

- **#682** (filed from #475's record); **#475** and its record
  `docs/handoffs/the-st-475-after-book-answering-rule.md`.
- `design/system-control-unit.md` §3 (lines 137–147) and §5 (line 190);
  `docs/adr/0011-memory-owns-the-slot.md` lines 15–30.
- `design/subsystems-spec.md` §3 item 6; `design/cpu-core.md` §1 and Consequences;
  `design/crossings.md` §3's `AS`/`DTACK` rows; ADR 0009 §1 and Consequences; ADR 0005 §Revision —
  2026-11-07.

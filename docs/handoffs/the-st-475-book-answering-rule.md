# #475 — closing state: the book's bus chapters state the 4-tick-grid answer

> **Executed and closed 2026-12-28** on `origin/main` **`99038be9`** (the merge of PR #684), branch
> `475-book-answering-rule` off `ece14cff` (the merge of PR #681, this brief), host wslc; commits
> `458f5ccc` (the five sites and the sweep) and `c9aed830` (the C7 fold and the appendices). Every
> count below was re-taken on `c9aed830`. This file was the brief and is now the closing state; the
> record is `the-st-475-after-book-answering-rule.md`, and the record and this file landed in PR
> #684 above `c9aed830`. **#475 is done.**

**In one paragraph.** The book's bus chapters now state the answering rule that design §3's answer
bullet and ADR 0011's 2026-12-20 correction carry: the `DTACK` flip-flop is clocked on `ICLK8B`,
whose edges are one processor clock apart, so an assertion on the processor's own 4-tick grid is
answered one full bus cycle later — 16 ticks (four clocks), whichever slot of the 16-tick window it
stood in, the zero-wait cycle; the processor's own cycle has no slot to lose. A granted master
still waits on the grant, and a contended slot still costs 250 ns (two clocks). Seven book places
were rewritten: the ticket's five (3.3 §2 and §4, 3.4 §3, 4.2 §5, 4.3 §5, plus 4.2's "In one page"),
and three found by sweeping the claim (3.2 §4, 3.3 §4's "loses its slot" paragraph, 3.3's
where-this-comes-from item 7). The ROM/cartridge sentence at 3.3 §2 is corrected, not labelled: no
slot alignment exists for it to be an exception to. The book's gate went from `45/48` RED to green:
the optional C7 fold was taken, and it needed the register's §10 closing-list table to gain C7 as
well as 4.7's table (`render-appendices.py`'s open set reads §10). Sources lines gained
`design/system-control-unit.md` §3 (§5 where the client table is cited) and ADR 0011's 2026-12-20
correction; no figure moved (4 000 deliveries, 16 000 records, 4 MB/s).

## 1. what the tree hands you (re-taken on `c9aed830`)

- **The book gate is green:** `bash scripts/verify-book.sh` → `48/48 files pass`, `appendices
  current: A-pin-tables.md, B-the-unknowns.md, D-sources.md`, six fixtures `ok`, `the book is green`;
  `check-book-sources.py --all` → `48/48 files pass`, 71 reserved-word warnings (warnings never
  fail); `generate-book-manifest.py --check` → current (44 chapters, 4 appendices).
- **The register and 4.7 were stale together:** `design/emulator-limitations.md` §10's closing-list
  table lacked C7 (added to §8 on 2026-12-10, `93491d7f`), its count sentence said "thirty-three"
  over a 34-row table, and 4.7 lacked the row, its counts and its classification buckets. All fixed
  in `c9aed830`: 35 open rows, 57 questions, §3's buckets 8, 15, 4 and 8 (P6, P7 and C7 named among
  the observables).
- **Code untouched:** `git diff --stat ece14cff..c9aed830 -- src tools tests` empty;
  `git ls-tree -r c9aed830 -- src/TheST.Machine | sha256sum` =
  `1cfd9ee2f836e819ed53ffbcc66fcdb0eae60ae35d9f87aab3a6f72d87666ae9` (same on `origin/main`).
- **`book/.audit/`** not regenerated (the ticket says not to).

## 2. residue (not #475's)

- **#682** — the design docs that still state the old rule: `design/subsystems-spec.md:167`,
  `design/cpu-core.md:31, 40, 349–350`, `design/crossings.md:146, 148`,
  `docs/adr/0009-the-68000-core-on-the-bus-contract.md:48, 57, 325` and
  `docs/adr/0005-memory-on-the-same-wire-rules.md:155`. Docs only; the brief for it is
  `the-st-682-old-answer-rule-in-design.md` (design sentences rewritten in place; ADR text stays and
  a dated correction blockquote goes at the head, pointing at ADR 0011's 2026-12-20 blockquote).
- No other book residue: the ticket's own scope is closed and the gate is green.

## 3. reading list

- `docs/handoffs/the-st-475-after-book-answering-rule.md` — the record: the seven before/after
  sentences, the ROM decision, the gate's before/after, the four real traps.
- `design/system-control-unit.md` §3's answer bullet and §5's client table;
  `docs/adr/0011-memory-owns-the-slot.md` lines 15–30 (the 2026-12-20 correction).
- #682 (the design sweep) and `book/part-4/4.7-what-we-do-not-know.md` §2–§3 (the counts the C7 fold
  moved).

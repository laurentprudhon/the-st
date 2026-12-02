# Handoff — after the input path's design: the build is charted, the 6850 is the frontier

Written 2026-12-01 UTC, at the end of the session that executed `book-after-keyboard-layouts.md` by taking
**#21** — *specify the IKBD link and the input path* — to a closed design. **#21 is CLOSED**, the design is on
`main`, and the build is a map of its own. Everything below was read from the tree or the tracker in this
session, at the commits named.

## 0. Where the tree is

```bash
cd /opt/data/the-st && git log --oneline -8
# 5bc8b70 design(#21): two sentences still said 'pad' where the scope ruling means 'joystick'
# 011ca7d docs(handoff): the scope ruling — three input devices, no pads, no pen
# 1535f71 scope(#21): the keyboard, the mouse and joysticks are emulated — not pads, not the pen
# 24e3f10 design(#21): two stale cross-references, and the clock is §5.4
# 5b99bd8 docs(handoff): after the input path's design — the build charted, the 6850 the frontier
# 58e8edd design(#21): the licence position, corrected to Apache-2.0
# a5569bf licence: Apache-2.0, with the third-party notices that go beside it
# 0c33ede design(#21): the ROM transposed, the scan modelled, the pointer its port's lines
scripts/verify-book.sh          # unchanged by this session: the book was not touched
```

Worktree used: `/opt/data/the-st-wt/21-input-path` (branch `21-input-path`, pushed `HEAD:main`, shared tree
fast-forwarded). The design work is docs-only; a build session works in its own worktree as usual.

## 1. The frontier, counted on the tracker (2026-12-01)

| ticket | type | blocked_by | assignee | takeable |
|---|---|---|---|---|
| **#145** the 6850 as a part — the keyboard's ACIA, MIDI's, and the pacing | task (build) | 0 | — | **yes** |
| **#148** the resolver — character → a position in the image's own table | task (build) | 0 | — | **yes** |
| #146 the ROM's first half — receive path, command table, the matrix and its scan | task (build) | 1 (#145) | — | no |
| #147 the ROM's second half — quadrature pointer, reporting rules, reset window, port block | task (build) | 2 (#145, #146) | — | no |
| #149 typed at the desktop — the acceptance row | task (build) | 3 (#145, #146, #148) | — | no |
| **#12** design the host layer: display, input, audio | grilling (HITL) | 0 | — | **yes, and it needs you** |
| #143 a 6801 core and the IKBD ROM image | defer | 0 | — | **not work** — body says "not on the frontier" |

Two sessions can start at once: **#145** (machine side) and **#148** (Emulator side) meet at the design's own
seam and neither blocks the other. **#12 is a HITL ticket** and needs an interactive session, not a one-shot.

## 2. What is established, so the next session does not re-derive it

1. **`design/input-path.md` is the spec**, and its rulings are quoted in it. The five that shape code:
   `Controllers` carries **the mask ROM's program transposed into C#** (one method per routine, its address in
   a comment, the RAM map as fields); the wire paces **one character at a time** (40 960 ticks) with the
   **7-usable command buffer and the 21-cell / 20-usable ring**; the **matrix scan is modelled** (120 cells,
   the 120-byte table, the five-step walk, the stuck-key scan before `$F1`); the **pointer and the joystick
   are their port lines** (two quadrature pairs, four switches, sampled every column, decoded by the firmware's
   algorithm); the **reset window** is modelled as two latches inside the reset's own window.
2. **The cadences are derived, once**: the column period is 44 µs (1 408 ticks, the column block's 44 machine
   cycles), a pass 660 µs, ≈454 self-wakes a frame; a character is 40 960 ticks; the port lines are sampled
   every column because a pass would fail the guide's own 2 000 counts/s (8 000 samples/s needed, 22 700 got).
3. **The decode defect is still in the tree**: `SystemControlUnit.cs:866` routes `$FF9200–$FF9217` to Sound
   with a "Microwire" comment. It is #147's to fix; no digest moves either way.
4. **The resolver needs a table the data does not carry**: a 94-entry position → block (main/keypad), witness
   Hatari's `sdl/keymap.c:199-218`. And it is per image, never per language (the two `se` images differ in six
   shifted positions; `1.62-cz` prints nothing above `$7F`).
5. **The seam**: events posted between machine runs, stamped with the machine's own drained instant, drained in
   arrival order; no host clock inside the machine. `TheST.Machine` has no `System.IO` and no window (ADR 0016).
6. **The emulated input devices are three: the keyboard, the mouse and a joystick** (four directions and its
   first fire button). **Pads and the pen are not emulated** (owner, 2026-12-01); their registers decode and
   answer the idle state of an empty port, and no host control produces them — `design/input-path.md` §8,
   ADR 0017 §3.7's dated correction, `crossings.md` §8's note that `PEN`/`PAD*` have no producer. A pad's
   second button and an analogue stick read as directions are **out**, which narrows ADR 0017 §3.7's original
   paragraph.
7. **The project is Apache-2.0** (this session's correction, `a5569bf`): `LICENSE` was GPL-3 from the initial
   commit. `NOTICE` now opens with the project's licence and declares the firmware transcription. **Steem's
   6301 core is GPL-3 and cannot be ported into this tree**; the ROM image is not in the tree at all
   (`ikbd.cpp:1550-1571` loads it from a file beside the binary and CRC-checks it).

## 3. The traps this session added to the method

- **The `clarify` form times out on this owner; ask in prose and end the turn.** The first question went into
  the multi-question form and came back *unanswered* after the window closed; the same question in prose got an
  answer with a paragraph of reasoning. Never re-issue it in the form to "collect" it.
- **Never write an issue number you have not created.** A document was drafted with `issues/577` as a
  placeholder and corrected to `/143` in the same turn; the safe order is *create, read the URL, then write the
  link*, and `grep -n 'issues/' <file>` before the commit catches the slip.
- **A non-exact patch can eat the sentence it lands in.** `design/crossings.md` §8's "belong to" became "walked
  on for" under a context-aware match and had to be repaired; the diff of a fuzzy match is required reading,
  not a formality — and re-read the region afterwards, not just the diff.
- **A licence read off `LICENSE` is a claim about intent, and it can be wrong.** The tree carried GNU GPL v3
  from its initial commit; the project is **Apache-2.0**. A licence question goes to the owner, and a derived
  artefact (a transcription of someone's firmware) gets a `NOTICE` section in the project's own voice.
- **"The oracle has no rule" is a premise to check, not a finding.** The reset window was about to be ruled
  "not modelled, since a model would be inventing a rule from four observations"; Hatari has a *general* rule
  (two latches inside a window, `ikbd.c:1822-1848`). The check the owner asked for inverted the recommendation,
  and the record now says which premise was false.
- **An oracle's cadence can be its stand-in for a mechanism you are about to model.** Hatari's `150 000`-cycle
  auto-send is how it fakes the scan; copying the number would have hidden the matrix the owner wanted in.
- **A bound in a study can be contradicted by another number in the same study.** The 0.7–5 ms pass and the
  guide's 2 000 counts/s cannot both hold with one sample a pass; the contradiction is what justified sampling
  per column and what *narrowed* K1 without closing it.
- **A table the data does not carry is a design item, not a detail.** `keyboard-layouts.json` has characters
  per position and nothing about blocks; without the 94-entry table, `1` types from the keypad or the main row
  by accident, and no check could say which.

## 4. Stale premises to correct before designing over them

- **#21's own body** still asks "does the model emulate the 6301 or synthesise its output?" — answered: the
  firmware's program is transposed, the core is #143. Do not re-open it.
- **`design/crossings.md` §8's basis line** "the walking skeleton has to be typed on" was withdrawn on
  2026-11-11 and the rate is now filled (2026-12-01). The crossing itself never moved.
- **`design/walking-skeleton.md` §1's Controllers row** is still the stub's contract; it stays valid for that
  map and #149 is where typing is accepted.
- **#21's 2026-11-01 comment** said `$FF9200`/`$FF9202` would be implemented and the ADC stubbed; the scope
  ruling of 2026-12-01 supersedes it with idle answers only (a comment on the closed ticket records it). Read
  the ticket's newest comment, not the older ones.
- **`book/part-1/1.5` §3** still describes plugging a pad into a socket and its second fire line; it is the
  reader's chapter and follows the scope ruling at the next book pass — do not "fix" it here.
- **`book/part-2/2.8` §5 and §8** describe a stub and four open questions; the design has now answered the
  shape of K1 (narrowed), K4's rule (modelled on Hatari's), and added the matrix, the quadrature and the
  transcription the chapter does not describe. **Do not rewrite the book for a design** — the build's ticket
  updates 2.8 and 4.6 when the stub is replaced.
- **The Sound stub's comment** (`Chips/Stubs.cs`) and `SystemControlUnit.cs:866` still call `$FF9200–$FF9217`
  "Microwire" — a pre-2026-11-11 label. #147 owns the correction.

## 5. The build, and the two falsifiers this session added

Stages and their Done-when lists are in #145–#149. Two rows are new and both are the owner's:

1. **the 120-byte table's 94 non-zero entries agree with Hatari's named keys cell by cell** — a transcription
   error becomes a failure rather than a warning (#146).
2. **a 2 000-count run in one second loses no count** — the guide's own 10 in/s at 200 cpi, which is the
   reason the port lines are sampled every column (#147).

## 6. First three moves

1. Take **#145** (or **#148** if the human wants the Emulator side first): claim, worktree, read
   `design/input-path.md` §2 and §5.5 (the pacing, the two instances, the unprogrammed gate), then its Done-when
   list — which is the `check-acia` assertion list.
2. Before writing `Acia6850`, grep the vendored 6850 datasheet's divisor and status tables in
   `research/standard-parts-implementation.md` §5.2 and Hatari's `acia.c`; the status byte's bit 7 must be a
   **level**, and the first boot must keep `digest_sha256` byte-identical.
3. When a stage changes the boot, quote both sentences — the digest pair **and** the record stream (ADR 0008) —
   and remember the scan appends no records: a scan that moves the digest has emitted something it should not.

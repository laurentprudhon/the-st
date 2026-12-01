# ADR 0017 after #106: the keyboard types characters, and the image says through which key

Written 2026-12-01 UTC, after the session that settled `#106`'s host-input decision. The tree the gate was green at is
`ca07777`; this file lands in the commit after it. Every number below was read from the tree at that sha.

## 0. Where the tree is — landed on `main`

```bash
cd /opt/data/the-st                        # shared checkout; fast-forwarded, clean at ca07777
git log --oneline -6                       # ca07777, 850f0b1, 410be53, 133509a, 2609fd7, 713a438
cd /opt/data/the-st-wt/adr0017             # this session's worktree, branch `adr0017`
git rev-parse HEAD origin/main             # ca07777 / ca07777
```

| commit | what |
|---|---|
| `f1149b5` | register row **M9** amended: the oracle's reset path answers by *copying* the vector, not by decoding it |
| `116ef03` | the two copies of `the-st-research-studies` merged — the union, superset decided by the token count |
| `850f0b1` | **ADR 0017**, `1.5` §§1–3 rewritten to it, `0010` §3's dated note, `GLOSSARY.md`'s three entries |
| `ca07777` | the second read of the image's decoder: the layout is **three columns + an Alt list**, not "both shift states" |

`410be53` and `133509a` are another session's (`#94`'s twelve families and its handoff): they landed between two of this
session's pushes, and the shared tree took them in the fast-forward. **The gate, green on the tree as landed:**
`48/48 files pass (238 external citations listed, not resolved)`, six fixtures failing as they should, appendices
A/B/D current.

## 1. What exists now, and what each thing owns

| file | lines | owns |
|---|---|---|
| `docs/adr/0017-how-the-host-becomes-the-machine.md` | 285 | the five rulings (quoted), the character correspondence and its three policies, the image read before boot, the keystroke's path, the pointer's unit, the four keys, the emulator's own controls, the pad's socket, five invariants, eight consequences, the ticket corrections, four falsifiers |
| `book/part-1/1.5-the-emulator-from-where-you-sit.md` | 182 | §§2–3 rewritten to the record; §1 gained the action-versus-setting sentence; the status box now names 0017; the sources lists 0017 and `keyb_*.h` |
| `book/.audit/part-1/1.5-the-emulator-from-where-you-sit.md` | 49 | the **third read**, 18 rows; the keyboard row fell from `ours` to `found`, two `ours` remain (paddles/pen, no smoothing) |
| `docs/adr/0010-tos-image-provisioning.md` §3 | — | its "so host keystrokes reach the IKBD as the right scancodes" sentence carries a dated note: the image still chooses the language; the layout is read by character |
| `GLOSSARY.md` | 450 | **scancode**, **key layout**, **mouse count** — the three words the record could not be written without |
| `design/emulator-limitations.md` §5 row **M9** | — | the finding: `hatari/src/stMemory.c:251–252` plants the ROM's first two longwords at `$00`/`$04`, the ROM bank is mapped only at `$E00000`, and the ROM is built for either entry (`bra.s _main` at 0, `reseth: dc.l _main` at 4). The state stays `read` — *which part* presents the bytes is U400's sheet, the one route the row's "what settles it" cell now names |
| `.hermes/skills/the-st-research-studies/` | 641 | identical to the profile's copy, `diff -r` clean |

The two comments that carry the rulings to their tickets:
[#106](https://github.com/laurentprudhon/the-st/issues/106#issuecomment-7325927786) (the record landed, and what it
bought) and [#25](https://github.com/laurentprudhon/the-st/issues/25#issuecomment-7325923220) (the table's shape, which
is now the deliverable).

## 2. The rulings that now decide arguments

1. **A keystroke that carries a character is typed; one that does not is sent by position.** No third case. On AZERTY
   the `a` key sends `a` on a French image *and* on a UK one, because the host supplies the character and the image
   says which key prints it.
2. **The emulator reads the image and never the host's layout.** The image's language is the OS header's `os_conf` at
   `$1C` — PAL in bit 0, country in `os_conf >> 1`, `$FF` (`OS_CONF_MULTILANG`) deferring to the NVRAM — and it is read
   before the machine's first fetch (`bios/country.c`, `include/ctrycodes.h`). The image's identity (ADR 0010's hash
   accept-list) corrects a header that disagrees with its table, which is `#25`'s `no`/`se` case.
3. **The image's decoder is `shifty`, not a shift bit** — Shift, Caps, Alt and Ctrl, with the BIOS picking a table by
   it (`bios/ikbd.c:580-680`). Its layout is **three 128-byte tables** (unshifted, shifted, Caps), an **Alt pair list**
   and the **dead-key lists** (`keyb_fr.h` is eight arrays). The Caps column is never used to type: it is what the
   machine prints while its own Caps key has latched (`ikbd.c:849-851`).
4. **No key chord belongs to the emulator.** Its controls are the reset (which asserts the machine's reset input at an
   instant — the switch is host input, `design/partition-audit.md`), a mount, and the pad's socket; the owner builds
   the visual selector, and the record fixes what each action does, not how it looks.
5. **One mouse count per emulated pixel of displayed motion**, `counts += Δhost / scale`, remainder carried. No
   sensitivity control: the desktop's own speed setting is the knob.
6. **`#25` is on the critical path.** With a logical mapping, typing needs the per-image table; until it lands the
   emulator types nothing. The position fallback is a last resort *inside* the lookup, not a mapping that works
   without it.

The costs, stated in §5 of the record and not to be rediscovered as bugs: a printed ST keyboard diagram no longer
matches the reader's keys; Ctrl/Alt chords are positional; dead keys are composed by the host, so the image's own
composition lists are unreachable; a character the image's set lacks falls back to the key's position.

## 3. What is left, in order

1. **`#117` — the phase's verification sweep.** It is the last item of the documentation map and the only one open.
   Its three deliverables are in its body: `docs/handoffs/documentation-audit.md` (one row per chapter), the re-read of
   each chapter's `In one page` box and first section plus every paragraph the checker flagged, and the phase's DoD
   walked with the map closed. Its own work, per its comments: regenerate `book/appendix/D-sources.md` (its index
   stops at #116's 34 chapters; the book has 44) and re-check the redirect sweep after Part 6's citations landed.
   **`#117` is plan-first like every chapter ticket** — its body carries the rule, so the next artefact is a plan
   comment, not prose.
2. **One question that belongs in that plan, and is the owner's**: `1.5`'s provisional status box. Its keyboard and
   pointer sections are now `found` against ADR 0017, but the box's other reason — *no chip boots yet* — still stands.
   The phase has to say whether it closes with one chapter marked provisional, and on what grounds.
3. **After the sweep, the input path's build order is unblocked and ordered**: `#25`'s table, then `#21`'s link and
   ACIA, then `#12`'s window, capture and selector. Nothing in it waits on another decision.

## 4. The traps this session added to the method

- **`keyb_<lang>.h`'s `_alt*` arrays mean two different shapes.** In the ST build they are (scancode, character) pair
  lists for the Alt override; under EmuTOS's `DUAL_KEYBOARD` feature the same names are 128-byte tables for a hot-switch
  layout. Indexing one as the other is a silent wrong answer; read `bios/ikbd.c:620-690` before choosing.
- **A sentence inside an accepted ADR is fair game for a ruling's dated note.** ADR 0010 §3's claim about what the
  layout table is for was true of its own reading and is now half-wrong: the note went under the sentence, the ruling
  above it was not rewritten. A changelog entry would have hidden it from the next reader of that ADR.
- **The oracle's reset path is `stMemory.c`, not `cpu/memory.c`**, and it *copies* the vector into RAM rather than
  decoding a second time (`stMemory.c:251–252`, comment `Mirror ROM boot vectors`). The register row had named the
  wrong file; the row's "what settles it" cell now names neither.
- **A plan's own count must match its questions.** The posted plan said "four things no record decides" and asked five;
  the fix is a `PATCH` of that comment, never a second comment. The owner reads the list and the questions together.
- **The shared tree moves between your pushes.** Another session landed `410be53` (`#94`'s bless) while this one was
  mid-worktree; the push loop rebased, the fast-forward took it, and the gate was re-run on the merged tree. Assume it.
- **A worktree's gate needs `research/vendor/m68000/`** copied in from the shared tree, or 5.3 reads red for reasons
  that have nothing to do with the change.
- **`git commit -F file`, never `-m`**, when the message quotes backticked paths: the shell substitutes them.

## 5. Commands

```bash
cd /opt/data/the-st-wt/adr0017
cp -r /opt/data/the-st/research/vendor research/vendor     # once per fresh worktree
scripts/verify-book.sh                                    # 48/48 + six fixtures
scripts/verify-book.sh book/part-1/1.5-…                  # one chapter
python3 book/tools/render-appendices.py                   # after a register or ledger change
gh api -X POST repos/laurentprudhon/the-st/issues/N/comments -F body=@plan.md
gh api -X PATCH repos/laurentprudhon/the-st/issues/comments/ID -F body=@plan.md
gh api repos/laurentprudhon/the-st/issues/comments/ID -q .body > posted.md   # then compare the text
```

The token for `gh` and `git push` comes out of the clone's own origin URL:
`export GH_TOKEN=$(git remote get-url origin | sed -E 's|https://x-access-token:([^@]*)@.*|\1|')`.

## 6. First three moves for the next session

1. Read this file, `#117`'s body, and its three comments in order — the "what #117 must not redo" block, the order
   correction of 2026-11-30, and `#119`'s counts. The sweep audits 44 chapters and four appendices, not 34.
2. Post `#117`'s plan as **one** comment: the order of its three deliverables, the audit table's columns, which
   chapters' boxes and sections are re-read and by whom, the two regenerations it owns, the four reading paths of
   `book/README.md`, and the `1.5` provisional-box question with its options — then wait.
3. Only after the go: run the sweep in a worktree, regenerate the appendices rather than editing them, and re-run the
   gate on the merged tree before the fast-forward.

**One residue this session checked and did not find:** no chapter makes a positional claim about the host's keyboard —
`grep` over all of `book/` for "key for key", "host key", "keyboard layout" and "scancode" hits only `1.5` and its own
audit, which are this session's revision, and 1.5 deliberately says "key" rather than "scancode" because Part 1's
reader has no use for the word. If the sweep finds a positional sentence anywhere else, it is stale from before ADR
0017, not a second opinion.

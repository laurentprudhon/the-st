# #597 — after: the typed-literal suffix ruling (R1) landed in §5.5.1, the guide and check-reversec

> **Executed and closed 2026-12-28** on `origin/main` **`074f49ea`** (the merge of PR **#670**, code
> commit `b21d4b6c`; parent `beccbe21`), host `7aecd6e9d21c`. Ticket **#597**, one sitting,
> tooling-only. Branch `597-typed-literal-suffix`, worktree
> `/opt/data/the-st-wt/597-typed-literal-suffix`. This record and the closing brief land in the
> docs merge above `074f49ea`.

**Verdict: met.** The owner ruled **R1** on 2026-12-28 — *"i choose R1 for #597 because i want to
maximise readability of decompilation, not new code writing"*: in the post-contraction notation a
hex literal whose last character is a lowercase `b` is a **typed byte literal** (`0x6b` = value
0x06, width 1; `$6b` = 0x06; `0x1b` = 0x01), and a plain hex byte ending in `b` is written
uppercase (`0x6B`), as a decimal, or as a view. R2 and R3 are closed. The sitting landed the three
pieces the brief's §3 names — the §5.5.1 sentence, the guide's notation bullet and the
`check-reversec` rows including the ticket's witness row — plus the ruling in the
`the-st-analysis-toolchain` skill. No source moved; the contraction (§5.5.13, old spellings
refused, `--notation old` retired) was not ruled by R1 and is filed as **#669**.

## Commits

- **`b21d4b6c` — reverse-c: #597 R1 — the typed-literal suffix spelling stands** (PR #670, merged
  at `074f49ea`).
  - `design/analysis-toolchain.md` §5.5.1: the ruled sentence — a hex literal ending in a lowercase
    `b` is a typed byte literal (`0x6b` = 0x06, width 1; `$6b` = 0x06; `0x1b` = 0x01); a plain hex
    byte ending in `b` is written uppercase (`0x6B`), as a decimal literal, or as a view (owner's
    ruling, 2026-12-28, #597).
  - `roms/emutos-1.4/etos256uk-reversec/guide/00-first-steps.md`: the typed-literal bullet — "Hex
    digits are written uppercase; a trailing lowercase `b` is the width suffix — `0x6b` is 0x06,
    width 1 — and a plain hex byte ending in `b` is written `0x6B`, as a decimal, or as a view."
  - `tools/validation-harness/CheckReverseC.cs`: 8 new rows in section 12 — the round-trip row, the
    five per-spelling rows, the witness row and its plain-spelling row.
  - `.hermes/skills/the-st-analysis-toolchain/SKILL.md` and `/opt/data/skills/the-st-analysis-toolchain/SKILL.md`:
    the typed-literal collision bullet now records R1, the before/after table and #669.
- **`074f49ea` — Merge #597: R1 — the typed-literal suffix spelling stands (§5.5.1, the guide,
  check-reversec)** (PR **#670**).
- **docs (this commit)**: this record and the closing brief `the-st-597-typed-literal-suffix.md`.

## Witnesses

| witness | before | after |
|---|---|---|
| `check-reversec` | 165 `ok` | **173 `ok`**, 0 FAIL (+8 rows in section 12) |
| typed-literal suffix row | — | `0x6b`, `0x1b` and `$6b` round-trip as byte-typed literals, `0x6B` as the plain untyped 0x6B and decimal `5b` untouched |
| `0x6b` lowering | — | `d0 = 0x6b` -> `move.b #$06,d0` (103C 0006): typed byte literal value 0x06, width 1 |
| `0x6B` lowering | — | `d0 = 0x6B` -> `moveq #$6B,d0` (706B): the plain untyped value 0x6B, not a byte move |
| `0x1b` lowering | — | `d0 = 0x1b` -> `move.b #$01,d0` (103C 0001) |
| `$6b` lowering | — | `d0 = $6b` -> `move.b #$06,d0` (103C 0006): the `$` form is the same rule |
| decimal `5b` lowering | — | `d0 = 5b` -> `move.b #$05,d0` (103C 0005): unambiguous, untouched |
| witness row (ticket ask) | — | `u8 typed_bytes[2] @ … = { 0x6b, 0x4b };` compiles and round-trips equal to the bytes **0x06, 0x04** |
| plain spellings beside it | — | `u8 plain_bytes[2] @ … = { 0x6B, 0x4B };` compiles to the bytes **0x6B, 0x4B** (uppercase hex is untyped) |
| §0 reproduction | `rickprg` old-notation JSON `compile --verify` `"equal":true`; the same text with `0x6B` -> `0x6b`: `round trip differs: text at 0001C071 (line 312): expected 636B, actual 6306`, exit 1 | same (the ruled reading is what the compiler reads: `0x6b` -> `0x06`) |
| red proof (rows can go red) | — | temporary mutation in `Parser.TrySplitSuffix` (refuse a hex literal ending in `b`) turned the new rows and the existing typed-literal rows red (12 FAIL lines; the run exited 134 because the same one rule also serves `0x80b` etc.); file restored by path, rebuilt, re-read 173 `ok`, PASS |
| shipped projects (`the-st-software` `b9c0509`, clone untouched) | `"equal":true` each | `"equal":true` on `body`, `unpacked`, `rickdat`, `rickprg` |
| `check-lowering-table` / `check-citations` | 17 / 15 `ok` | 17 / 15 `ok` |
| `check-emutos-reversible` / `check-emutos-step` | 18 / 18 `ok` | 18 / 18 `ok` |
| `check-machine-vocabulary` / `check-st-calls` | 21 / 48 `ok` | 21 / 48 `ok` |
| `scripts/census-emutos-unknown.py` / `check-emutos-continuations.py` / `check-layers.sh` | PASS / PASS / PASS | PASS / PASS / PASS |
| EmuTOS artifact | `project.json` 3 973 004 B `623711c656066ff42a0a8c471295b44b53fc8d32e5425ec3eb926b49ab158d09`, `.gz` 836 701 B `48c9918ddbede64fd59c7f80569f88c1c246d09dd27b819f8bf1f36514124a20` | unmoved; `scripts/build-emutos-reversec.sh` run twice, both runs identical |
| `git diff --stat origin/main -- src/TheST.Machine` | empty | empty (and `-- src/` empty) |
| builds | — | Debug solution and harness project: 0 errors |

**The sharpest proof** is the witness row together with the §0 reproduction: the ruled reading is
the compiler's existing one — an old-notation data initialiser holding `0x6b` and `0x4b` compiles
to bytes `0x06, 0x04`, while `0x6B`/`0x4B` beside it compile to `0x6B, 0x4B` — and the same rule
on a statement immediate is `move.b #$06,d0` for `0x6b` against `moveq #$6B,d0` for `0x6B`. The
new rows are **green on the parent by construction** (R1 keeps the parser's existing reading; no
source moved); the temporary `TrySplitSuffix` mutation is the proof they grade that rule and not a
vacuous path. No bless is owed: tooling-only, `src/TheST.Machine` untouched, the EmuTOS artifact
regenerated unmoved. `scripts/validate.sh` was not run end to end (owner's ruling for tooling-only
changes); the affected checks, the EmuTOS scripts and `scripts/check-layers.sh` were run.

## Beside the ticket

- **#669 filed** (open, unassigned): "Reverse C: whether to schedule the contraction (§5.5.13) —
  refuse the old spellings and retire `--notation old`". R1 decided the spelling; the brief's
  consequence question — whether the old-spelling window is closed — is not ruled and now has its
  own ticket (the skill's rule: file an open question immediately, do not fold it into the ruling).
- **Skill updated**: `.hermes/skills/the-st-analysis-toolchain/SKILL.md` and the installed profile
  copy `/opt/data/skills/the-st-analysis-toolchain/SKILL.md`, same bullet. The profile copy was
  ahead of the repo copy with a sibling's unlanded paragraphs, so only the ruling bullet was
  patched in both — a full mirror would have committed text the repo never got and this ticket did
  not author.
- **Not touched**: `src/` (any file), the-st-software clone, `design/reverse-c-notation.md`'s
  generated table (no spelling there moved; `check-lowering-table` 17 `ok`), `§5.5.14` ruling 3
  (the 2026-12-26 typed-literal validation stays as written), `scripts/validate.sh`.
- **The guide found by the brief's "guide's notation chapter"** is the-st's EmuTOS book chapter
  `roms/emutos-1.4/etos256uk-reversec/guide/00-first-steps.md`; the-st-software's Rick Dangerous
  guide has no notation chapter (only two hex-prose mentions in chapters 4 and 11).

## Traps that turned out to be real

1. **The suffix rule is one rule, so no mutation moves `0x6b` alone.** `TrySplitSuffix` serves
   `0x80b`, `0x0Cb` and `0x6b` alike; a temporary mutation refusing a hex `b` suffix reds the new
   rows and the existing typed-literal rows together (12 FAIL, exit 134). The new rows are green on
   the parent because R1 ratifies the current reading — the §0 reproduction and the witness bytes
   are the behaviour witness, and the mutation is only the proof the rows can go red.
2. **`StatementLayout.Text` is rendered, not source text.** The renderer normalises a literal
   (`0x6b` renders as `6b`, `0x6B` as `0x6B`), so the new rows match statements by layout order
   within the function, never by searching `Text` for the source spelling.
3. **A full skill mirror would have swept a sibling's unlanded edits into this ticket.** The
   profile copy of `the-st-analysis-toolchain` was ahead of `.hermes/skills/` (four files and two
   profile-only references). Patch the one bullet in both copies; do not `cp -a` a whole skill tree
   while parallel sittings edit the profile.
4. **The guide line belongs to the EmuTOS guide, not the-st-software's.** The brief said "the
   guide's notation chapter" without a path; grep found one guide directory in `the-st`
   (`roms/emutos-1.4/etos256uk-reversec/guide/`) whose chapter 00 is the notation chapter, while the
   Rick Dangerous guide has none.
5. **The EmuTOS artifact is proved unmoved by two rebuilds, not by the diff alone.** The guide
   markdown sits beside `project.json`, not inside it; `scripts/build-emutos-reversec.sh` twice
   reproduced the two hashes and left the tree clean.

## Bar as it now stands

`check-reversec` **173** `ok`, 0 FAIL; `check-lowering-table` 17; `check-citations` 15;
`check-emutos-reversible` 18; `check-emutos-step` 18; `check-machine-vocabulary` 21;
`check-st-calls` 48; `scripts/census-emutos-unknown.py` PASS;
`scripts/check-emutos-continuations.py` PASS; `scripts/check-layers.sh` PASS; Debug solution and
harness 0 errors; four shipped projects (`the-st-software` `b9c0509`) `"equal":true`;
`src/TheST.Machine` untouched (`git diff --stat origin/main -- src/TheST.Machine` empty, `-- src/`
empty); EmuTOS artifact `project.json` 3 973 004 B `623711c6…` / `.gz` 836 701 B `48c9918d…`,
unmoved; `scripts/validate.sh` not run end to end (tooling-only).

## Files

- `design/analysis-toolchain.md` (§5.5.1 sentence)
- `roms/emutos-1.4/etos256uk-reversec/guide/00-first-steps.md` (the notation bullet)
- `tools/validation-harness/CheckReverseC.cs` (section 12: 8 rows)
- `.hermes/skills/the-st-analysis-toolchain/SKILL.md` (and the installed profile copy)
- this record, `docs/handoffs/the-st-597-typed-literal-suffix.md` (closing state)
- issue **#669** (filed; the contraction question)

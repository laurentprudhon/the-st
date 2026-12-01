# After #25: the layout table exists, and the input path has nothing left in front of it

Written 2026-12-01 UTC, at the end of the session that executed `#25` on the handoff
`book-after-verification.md`. The tree is the commit that carries this file; every number below was read from it.
The work happened in `/opt/data/the-st-wt/kbd25` (branch `kbd25`), merged fast-forward to the shared tree at the end.

## 0. Where the tree is

```bash
cd /opt/data/the-st && git log --oneline -3
scripts/verify-book.sh                              # 48/48 files, six fixtures, 71 warnings
python3 scripts/verify-research.sh --all            # every study, and the layout check with its fixture
python3 scripts/audit-census.py --check             # 48 files, 1 476 units
python3 scripts/derive-keyboard-layouts.py --check  # the study's blocks and the EmuTOS half
```

## 1. What exists now, and what each thing owns

| file | owns |
|---|---|
| `research/keyboard-layouts.md` | the study: 29 image rows (16 EmuTOS + 13 TOS), 22 layouts, 17 distinct unshifted tables; the shape in each family, the remapped positions, the charset, what is out of scope |
| `research/keyboard-layouts.json` | the data #21 consumes: per layout the three tables, the Alt layer (pairs or a second full layer), the dead lists and the charset; per image its `os_conf`, charset, layout and witness (`file@offset`) |
| `scripts/derive-keyboard-layouts.py` | derives both files from the tree and the images, `--check`s them, and needs `--tos-dir` for the TOS half (no TOS image is vendored) |
| `docs/adr/0017` §3.2 | a dated ruling block: the charset is part of what the image declares, and a non-Latin image takes step 4's path (default + flag) |
| `book/part-1/1.5` §2 | one new paragraph — a Greek or Russian image is flagged and runs the default language — and the study on its sources line |
| `scripts/verify-research.sh` | a stage that runs the layout check, and a fixture (`scripts/tests/fixtures/keyboard-layouts-stale.md`) that must fail |

## 2. The rulings that now decide arguments (owner, 2026-12-01)

1. **The deliverable is the study plus the derived JSON plus the checking script** — one data file for the build, one
   readable study for a person, and a `--check` that keeps them one copy.
2. **The character set ships with the table.** Without it a host character has no code to look up; it is three tables
   (`st` from Hatari, `l2` = ISO 8859-2, `tr` = ISO 8859-9) in the same JSON.
3. **Non-Latin images are out of scope.** `etos256gr.img` and `etos256ru.img` are recorded as excluded with their
   reason; the emulator flags such an image and boots the default. This dissolved the hot-switch question: the
   `DUAL_KEYBOARD` second layer needs no resolver rule because the project does not support the two images that use it.
4. **The TOS dumps are fetched for a check, never vendored.** All 13 accepted images were obtained and hash-verified
   (9 from `tos1x`'s release tree, UK variant B and the 262 145-byte French dump from retrobios, the Swedish retail
   dump from atariworld), which turned every TOS row from `inferred` into a reading of the shipped bytes.

## 3. What is left, in order

1. **`#21` — the IKBD link and the input path.** Its build consumes `research/keyboard-layouts.json`; the resolver's
   join is character → the image's code (the charset) → key position, and the states are the image's own. Nothing in
   front of it is undecided any more.
2. **`#12` — the host layer** (window, capture, the selector ADR 0017 §3.6 leaves to the owner).
3. **`#130`, `#120`** — unchanged by this session, still the model map and the disk map.

## 4. The traps this session added

- **A derived record proves itself against two artefacts, not one.** An EmuTOS row is parsed from the source *and*
  found in the shipped image (a table the image does not carry is a failure, not a warning); a TOS row is read out of
  the image the accept-list's hash names. The second half is what turns a transcription into a reading.
- **A TOS table identifies itself.** Three 128-byte runs at a 128-byte stride, first element zero, Escape/Backspace/
  Tab/Space/Delete in place, Caps = the unshifted column with letters upcased, Shift differing: exactly one place in
  each of the fourteen images answered, which is what removes the need for an oracle to find them.
- **Two retail dumps disagree with their reconstruction, and the table prints both.** `1.62-se-retail`'s shifted
  column has six keypad positions where the rebuild has digits — the study carries each image's own bytes rather than
  picking a winner, because both images are accepted.
- **`open(path,'w')` inside a write call truncates before the renderer can fail.** A `--write` that opened the study
  and then computed its body left an empty file when the body raised; compute first, write after.
- **A count lives in several homes.** Adding one audit row moved the phase audit's census (1 475 → 1 476 units) and its
  own prose; `scripts/audit-census.py --write` fixes the table, the prose is the session's.
- **A fresh worktree has no vendored microcode**, and the gate's symptom is `research/vendor/m68000/m68000.lst does
  not exist` in 5.3 and D-sources. Copy `research/vendor/m68000/` from the shared tree and prove it with
  `sha256sum -c SHA256SUMS`.
- **The layout check cannot re-derive the TOS half without the images.** That is why the TOS rows carry their sha256
  and offsets: `--check` alone verifies the EmuTOS half, the charsets, the excluded rows and every number the study
  prints; `--check --tos-dir DIR` verifies the TOS bytes too.

## 5. Commands

```bash
cd /opt/data/the-st-wt/kbd25
python3 scripts/derive-keyboard-layouts.py --write --tos-dir <dir of the accepted TOS images>
python3 scripts/derive-keyboard-layouts.py --check
python3 scripts/derive-keyboard-layouts.py --check --tos-dir <dir>
scripts/verify-book.sh
python3 scripts/verify-research.sh --all          # needs HERMES_CITATION_LEDGER if the ledger is not at $HERMES_HOME
python3 scripts/audit-census.py --check
```

## 6. First three moves for the next session

1. Read this file, then `research/keyboard-layouts.md` §4 (the rows) and `§8` (what is out of scope), and open the
   JSON's `layouts` section once — that is the shape #21 compiles against.
2. Take `#21`: the link and the ACIA first, and the resolver's join when the link can carry a byte.
3. Before any chapter work, run `scripts/verify-book.sh` at the shared tree's tip — another session may have landed a
   chip, and 4.4–4.6's boxes are the first thing it invalidates.

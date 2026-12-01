> **EXECUTED — #21 is CLOSED** (2026-12-01). The session took this file's §3.1 and resolved the ticket:
> `design/input-path.md` (`cc6cb8d`, widened by `0c33ede`), the licence correction (`a5569bf`, `58e8edd`),
> the record on #21 (comment 2026-12-01), the defer at #143, and the build charted at #144 with stages
> #145–#149. This file's §3.2 (#12, the host layer) is now the design map's frontier beside #145/#148; its
> §3.3 (#130, #120) is unchanged. Successor handoff: `docs/handoffs/input-path-designed.md`.
>
> **What changed under the file below**: nothing it asserts was wrong — its §0 gate figures still hold (the book
> was not touched), §1's table and §2's four rulings stand, and §3's ordering stands with one addition: #21's
> build is now charted (#144) instead of implied, so the next session's frontier is a build map as well as #12.
> The project's licence was corrected to Apache-2.0 in the same session (`a5569bf`); it is not recorded here
> because this file never stated one.

# After the keyboard layout table (#25): the input path has nothing left in front of it

Written 2026-12-01 UTC, at the end of the session that executed `#25` on the handoff
`book-after-verification.md`. The tree the gate was green at is `5a3ae96`, and this file lands in the commit after
it; every number below was read from that tree. The work happened in `/opt/data/the-st-wt/kbd25` (branch `kbd25`,
now reset to `origin/main`), merged to the shared tree at the end.

## 0. Where the tree is

```bash
cd /opt/data/the-st && git log --oneline -3
scripts/verify-book.sh                              # 48/48 files, six fixtures, 71 warnings
scripts/verify-research.sh --all                    # every study (33 % on the new one), plus the layout check
python3 scripts/audit-census.py --check             # 48 files, 1 476 units
python3 scripts/derive-keyboard-layouts.py --check  # 29 images, 22 layouts — the study's blocks and the EmuTOS half
```

`scripts/verify-research.sh` finds the ledger at `$HERMES_HOME/cache/citations/ledger.json` on this host
(`HERMES_HOME=/opt/data`); nothing has to be exported, and `HERMES_CITATION_LEDGER` is only for a machine whose
ledger lives elsewhere.

## 1. What exists now, and what each thing owns

| file | owns |
|---|---|
| `research/keyboard-layouts.md` | the study: 29 image rows (16 EmuTOS + 13 TOS), 22 layouts, 17 distinct unshifted tables; the shape in each family, the remapped positions, the charset, what is out of scope (§8) |
| `research/keyboard-layouts.json` | the data #21 consumes: per layout the three 128-byte tables, the Alt layer (a pair list or a second full layer), the dead lists and the charset; per image its `os_conf` country, its charset, its layout and its witness (`file@offset`) |
| `scripts/derive-keyboard-layouts.py` | derives both files from the tree and the images, `--check`s them, renders the study's four generated blocks; the TOS half needs `--tos-dir` because no TOS image is vendored |
| `scripts/tests/fixtures/keyboard-layouts-stale.md` | the fixture the check must fail on, run as a row of `verify-research.sh --all` |
| `docs/adr/0017` §3.2 | a dated ruling block (2026-12-01): the charset is part of what the image declares, and a non-Latin image takes step 4's path — default language, flagged |
| `book/part-1/1.5` §2 | one new paragraph (a Greek or Russian image is flagged and runs the default), the study on its sources line, and audit row 18 |
| `roms/tos-hashes.json` | gained the country code it was missing for Spain (`es`: 9) |
| `research/ledger.json` | the snapshot caught up with the working ledger: ids 113–122 |

## 2. The rulings that now decide arguments (owner, 2026-12-01)

1. **The deliverable is the study, the derived JSON and the checking script** — one data file for the build, one
   readable study for a person, and a `--check` that keeps them one copy.
2. **The character set ships with the table.** Without it a host character has no code to look up; it is three tables
   in the same JSON — `st` read from Hatari's `mapAtariToUnicode[]`, `l2` = ISO 8859-2 (Czech, Hungarian, Polish,
   Romanian), `tr` = ISO 8859-9.
3. **Non-Latin images are out of scope.** `etos256gr.img` and `etos256ru.img` are recorded as excluded with their
   reason, and the emulator flags them and boots the default rather than typing them. This dissolved the hot-switch
   question the plan raised: the `DUAL_KEYBOARD` second layer needs no resolver rule, because the project does not
   support the two images that use it.
4. **The TOS dumps are fetched for the check, never vendored.** All 13 accepted images were obtained and hash-verified
   against the accept-list — ten from `tos1x`'s release tree at the pinned commit, UK variant B and the 262 145-byte
   French dump from retrobios, the Swedish retail dump from atariworld — which turned every TOS row from `inferred`
   into a reading of the shipped bytes. The URLs are in the study's Sources (`[116]`, `[119]`, `[120]`); nothing is
   committed, and the copies this session used are in the scratch cache, which is pruned.

## 3. What is left, in order

1. **`#21` — the IKBD link and the input path.** Its build consumes `research/keyboard-layouts.json`; the resolver's
   join is character → the image's code (the charset) → key position, in the state the image's own decoder uses.
   Nothing in front of it is undecided any more.
2. **`#12` — the host layer** (window, capture, and the selector ADR 0017 §3.6 leaves to the owner).
3. **`#130`, `#120`** — unchanged by this session: still the model map and the disk path's map.

## 4. The traps this session added to the method

- **A derived record proves itself against two artefacts, not one.** An EmuTOS row is parsed from `keyb_*.h` *and*
  found in the shipped image, where a table the image does not carry is a failure and not a warning; a TOS row is read
  out of the image the accept-list's hash names. The second half is what turns a transcription into a reading.
- **A TOS table identifies itself, so the derivation needs no oracle.** Three 128-byte runs at a 128-byte stride,
  first element zero, Escape/Backspace/Tab/Space/Delete in place, Caps = the unshifted column with the letters upcased,
  Shift differing from both: exactly one place answered in every image. Without that, the TOS half would have needed
  `tos1x` in the tree to say where to look.
- **A retail dump and its reconstruction can disagree, and the table prints both.** `1.62-se-retail`'s shifted column
  has six keypad positions where the rebuild maps the digits and the dump maps nothing. Both images are accepted, so
  each carries its own bytes; a table that picked a winner would be wrong about one of them.
- **`open(path,'w')` inside a write call truncates before the renderer can fail.** A `--write` that opened the study
  and then computed its body left an empty file when the body raised: compute first, write after, and treat a
  `--write` that empties a file as a defect of the script rather than of the document.
- **A count lives in several homes.** One audit row added to 1.5 moved the phase audit's census (1 475 → 1 476 units,
  930 → 931 `found`) and the sentence that quotes it; `scripts/audit-census.py --write` fixes the table, the prose is
  the session's.
- **A fresh worktree has no vendored microcode**, and the gate's symptom is `research/vendor/m68000/m68000.lst does
  not exist` in 5.3 and in D-sources. Copy `research/vendor/m68000/` from the shared tree, prove it with
  `sha256sum -c SHA256SUMS`, and re-run the gate before reading a red run as a defect.
- **The layout check cannot re-derive the TOS half without the images.** `--check` alone verifies the EmuTOS half, the
  charsets, the excluded rows and every number the study prints; `--check --tos-dir DIR` verifies the TOS bytes too.
  That is why the TOS rows carry their sha256 and offsets — the same rule the disk images follow.

## 5. Commands

```bash
cd /opt/data/the-st
python3 scripts/derive-keyboard-layouts.py --check
python3 scripts/derive-keyboard-layouts.py --check --tos-dir <a directory of the accepted TOS images>
python3 scripts/derive-keyboard-layouts.py --write --tos-dir <the same directory>   # after a real change
scripts/verify-book.sh
scripts/verify-research.sh --all
python3 scripts/audit-census.py --check
```

The TOS images are not in the tree and never will be: fetch them from the three URLs in the study's Sources, check
each sha256 against `roms/tos-hashes.json` (the script does it and refuses a wrong image), and keep them in a scratch
directory.

## 6. First three moves for the next session

1. Read this file, then `research/keyboard-layouts.md` §4 (the rows) and §8 (what is out of scope), and open the JSON's
   `layouts` section once — that is the shape #21 compiles against.
2. Take `#21`: the link and the ACIA first, and the resolver's join when the link can carry a byte.
3. Before any chapter work, run `scripts/verify-book.sh` at the shared tree's tip — another session may have landed a
   chip, and 4.4–4.6's boxes are the first thing it invalidates.

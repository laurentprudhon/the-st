# #569 — the book standalone: the after-record

> **Executed and landed 2026-12-27** in `the-st-software`: **PR #27** merged as `d8bcdbf`
> (base `6e76ec6`, the #561 tip) with two slices — `b949ddc` (the guide's 17 markdown files and
> `guide/banned-tokens.txt`) and `ee79fce` (the two README line counts). Host `7aecd6e9d21c`.
> Ticket **#569** (map #549), one sitting. `the-st` sources untouched (`git diff` on `src/`,
> `tools/`, `tests/` empty; the only `the-st` commit is this record and the brief's closing
> state).

**Done is met.** The book stands alone: the meta census grep gives 0 lines over `guide/*.md`
(17 before, 16 real + 1 false positive), the banned-token list lands as the gate's input, every
sentence #561 made false is rewritten, `check-citations` with all four projects prints
**0 unresolved** (17 files, 219 address tokens, 332 mentions), the guide is 2 556 lines in 17
files, and no technical claim, figure, code excerpt or *(static)* / *(measured)* label moved.

## The witnesses

| witness | before | after |
|---|---|---|
| meta census grep (`the-st`, `#487`, `#490`, `ticket`, `sitting`, `S[0-9]`, `campaign`, `owner`, `analysis workspace`, `scratch`, `Rendered 2026`, `the project`) | 17 lines (16 real + 1 false positive at `13-sound.md:101`) | **0** |
| banned-token grep over `guide/*.md` (`banned-tokens.txt`, 22 POSIX-ERE patterns, comments stripped, `grep -nEf`) | — | **0 hits** |
| `check-citations . --project ../project/{body,unpacked,rickdat,rickprg} --store … --ledger …` | 17 files / 219 address tokens / 0 pairs / 331 mentions / 0 unresolved | **17 / 219 / 0 / 332 / 0 unresolved**, `clean: true`, `gaps: []` (the one new mention: `sound_instrument_table`) |
| `wc -l *.md` | 2 560 lines in 17 files | **2 556** lines in 17 files |
| `rick-dangerous-guide.html` | 2 602 212 B, sha256 `63d6e250…`, 16 `.md` hrefs | **untouched** — the builder is #565 (open); the page is stale against the markdown and still carries 34 banned-token hits, so its rebuild follows #565 |
| `the-st` trees | — | `src/` `tools/` `tests/` diff empty against `e5dce9c0`; no code gate owed (docs-only) |

**The ticket's sharpest proof** is the pair of counts on the same command: the census grep fell
from 17 lines to 0 while `check-citations` stayed at 0 unresolved over the same 17 files and the
same 219 address tokens — the pass removed words about the project, not the project's facts.
The one number that moved, mentions 331 → 332, is the new name the reword put in the `0xC0`–`0xFD`
row of chapter 13.

## What changed, per file

- `README.md` (guide): "the addresses the code keeps", "the names the functions and variables go
  by"; the "Where the sources are" section replaced by "Where the contents come from" (the code
  excerpts as the game's code compiled back to the original bytes, images decoded from the
  game's data, the 29 rendered clips with `audio/catalogue.json`, the three recorded clips in
  chapter 13); the dated "Rendered 2026-12-22" line dropped. `#487`, `#490`, `the-st`,
  `the-st-analysis`, `work/guide-citations.py` and the workspace path are gone.
- `01-the-game.md` — "the disk image described in chapter 4" (was "the disk the analysis started
  from"). `02-how-to-play.md` — "finished since the machine was switched on" (was "in the
  session"). `04-the-disk-and-the-machine.md` — "two images of the game are known" (was "the
  campaign's starting point was the owner's own `.st` file"); the loader no longer named as "the
  `unpacked` project of the revival", the sha256 `3401459f…` kept without the project name;
  `RUN.S` row without "the author". `05-memory-map.md` — "a byte's offset in that body image"
  (was the extracted `body-015C5A.bin`); "the code shows" for "tells us". `10-the-player.md` —
  "verbatim from the game's code"; "a live run" for "the S6 run" in both `measured` sentences.
  `13-sound.md` — the `0xC0`–`0xFD` row names the channel's own eight-byte slot in
  `sound_instrument_table` (was "the small scratch table"); the SNDH paragraph says "wrapped … it
  makes the file here" (was "the analysis wrapped it"); the closing paragraph now says the
  tracker's stream language is decoded and the 29 clips (nine songs, seventeen effects, three
  timer lanes) come from the re-implementation while the SNDH file itself has no player.
  `14-copy-protection.md` — two known images, no owner, no "analysis exists"; "This book's rule";
  "the plain copy" heading (was "the delivered target"); the stale "rebuild" clause replaced by
  chapters 4 and 6 as the description of the plain image. `15-open-questions.md` — the `#490`
  instrument exists and no run has reached those screens yet; the sound-engine section restated
  from the render; the evidence section says "an emulator of the machine" (no "written for this
  project", no "scratch program").
- `guide/banned-tokens.txt` — 22 POSIX-ERE patterns with `#` comments: `the-st`, `the-st-analysis`,
  `analysis workspace`, `work/guide-citations`, `\bthe project\b`, `this project`, `\brevival\b`,
  `\bthe analysis\b`, `\bthe author\b`, `[Hh]ermes`, `body-015C5A`, `\bticket\b`, `#\d{3,4}\b`,
  `\bsittings?\b`, `\bcampaign\b`, `\bowner\b`, `\bS[1-7]\b`, `\bthe sessions?\b`, `\bscratch\b`,
  `Rendered 20`, `rewritten for human readers`, `\bPR\b`, `\bgithub\b`.
  **`scratch` stayed a banned token and the sentence moved**: the driver's "scratch table" at
  `13-sound.md:101` is now `sound_instrument_table`'s per-channel eight-byte slot, read from the
  code (`channel->table_base`, 0/8/16, low three bits, `u8 sound_instrument_table[24]`).
- `the-st-software` root `README.md` and `revivals/rick-dangerous/README.md`: guide line counts
  2 387 and 2 553 → **2 556**.

## Findings beside the ticket

- **fixed in `b949ddc`**: `15-open-questions.md` said "Two things that puzzled the first live
  runs" and "Both are in the code, and both were measured" over **three** bullets — now "Three"
  and "All three". The two READMEs' stale guide line counts (2 387 / 2 553 against 2 560).
- **not this ticket's**: the committed HTML edition is stale against the markdown (34
  banned-token hits, 16 `.md` hrefs) — the builder is **#565**, open; third-party pictures and a
  credits appendix are **#570**, not landed, so the README names no credits section yet; the
  chapter rewrites are **#572–#575** (briefs not written); the audio players at each mention are
  **#562**.

## The traps that turned out to be real

1. **The shared `the-st-software` clone lags `origin/main`** (it stood at `863f2fd`, #559, with
   2 553 lines and no `audio/catalogue.json`): every reading in the brief was re-taken in the
   fresh `569-book-standalone` worktree off `origin/main` `6e76ec6`, where they all matched.
2. **`0x077F00` needed no spelling change**: `check-citations` with all four projects accepts it
   (0 unresolved), so the value form stays.
3. **The banned-token grep counts comments as patterns** (`grep -f banned-tokens.txt` reads
   `#` lines as regexes): strip them first (`grep -v '^[[:space:]]*#'`), which is the manual
   form of what `guide check` does.
4. **A `the-st` docs worktree that is behind main** can be hard-reset only once its branch is
   already in `origin/main` (`823979c1` was): the briefs worktree was reset to `e5dce9c0` before
   writing this file.

## The bar as it now stands

- the-st-software `main` `d8bcdbf`: 17 guide markdown files, **2 556 lines**, `banned-tokens.txt`
  present, census grep **0**, banned-token grep **0**, `check-citations` four projects
  **0 unresolved** (219 tokens, 332 mentions).
- the HTML edition unchanged at 2 602 212 B, sha256 `63d6e250…`, 16 `.md` hrefs — to be rebuilt by
  #565.
- the-st `src/` `tools/` `tests/` unchanged.

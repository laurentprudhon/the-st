# #569 — the book standalone: remove every trace of the project and the sessions, with a gate

> **Brief written 2026-12-26 on `origin/main` `445e52e8`; re-taken and rewritten 2026-12-27 on
> `origin/main` `291cc929`** (host `7aecd6e9d21c`); the readings below are that run's, on the guide
> as `the-st-software` `main` `6e76ec6` carries it. Ticket **#569** (map #549), open, unassigned —
> one sitting of editing in `the-st-software`, plus a banned-token list the builder's check (#565)
> reads. The other frontier doors are **#563** (level scene data) and **#565** (the guide builder);
> the compiler residue is #612/#616/#620 and #623.
>
> The owner's request (map #549 Notes): the book *"should not be linked to the-st project and our
> discussions, but should be readable as a standalone artifact"*; URLs in credits print as text;
> the *(static)* / *(measured)* labels stay. This ticket is the **only** writer of the guide's
> prose until #572–#575 start; land it first so the chapter tickets rebase on a standalone book.
>
> **Since the filing (2026-12-26 → 2026-12-27):** **#561** landed (the tracker is decoded and the
> 29 bookings are rendered to clips beside the guide, `guide/audio/catalogue.json`, `render.py`),
> **#487 and #490 are closed**, the naming passes (#557–#560) rewrote several chapters (the census
> line numbers moved), the guide is **17 files, 2 560 lines** (was 2 387), and `check-citations` is
> **clean with all four projects** (0 unresolved; the two `0x077F00` tokens resolve once the
> `unpacked` project is passed — the filing's body-only command reported them as gaps). The
> sentences that #561 and #487/#490 made **false** are listed below as well as the meta ones.

## Next ticket

**#569** — the standalone pass. It is the first writer of every chapter; #572–#575 (chapter
rewrites), #570 (external art), #562 (audio), #566–#568 (map/GIF widgets) are blocked by it (some
also by #565 or #574).

## 0. Setup — the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-569; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 569-book-standalone-check \
    /opt/data/the-st-wt/569-book-standalone-check origin/main
dotnet build /opt/data/the-st-wt/569-book-standalone-check/tools/analysis-cli/analysis-cli.csproj -c Release -v q -nologo
CLI=/opt/data/the-st-wt/569-book-standalone-check/tools/analysis-cli/bin/Release/net11.0/analysis-cli
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 569-book-standalone \
    /opt/data/the-st-wt/569-book-standalone origin/main
cd /opt/data/the-st-wt/569-book-standalone/revivals/rick-dangerous/guide
wc -l *.md | tail -1                                        # 2560 lines in 17 files
# the meta census (measured on 6e76ec6's guide, 2026-12-27) — see §1 for the 17 lines
grep -n -iE "the-st|#487|#490|ticket|sitting|\bS[0-9]\b|campaign|owner|analysis workspace|scratch|rendered 2026|the project" *.md
P=../project
$CLI check-citations . --project $P/body --project $P/unpacked --project $P/rickdat --project $P/rickprg \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 220
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":219,"pairs":0,"mentions":331,"unresolved":0,"clean":true …
```

Expected on `291cc929` (2026-12-27): 17 files, 2 560 lines; the grep prints the 17 lines of §1
(16 real + 1 false positive at `13-sound.md:101`); the citation checker prints 17 / 219 / 0 pairs /
331 mentions / **0 unresolved** — **but only with all four `--project` flags**: with `../project/
body` alone it prints 4 gaps (`0x0FFF8240`, `0x077F00` ×2, `unpack_read_bits`), all of which the
`unpacked` project resolves.

## 1. What the tree hands you — the meta census (measured 2026-12-27 on `6e76ec6`'s guide)

Every hit of the meta patterns over the 17 markdown files — **17 matching lines: 16 real hits plus
one false positive at `13-sound.md:101`** (the sound driver's own "scratch table", trap 5 below):

| file:line | what it says (what to do) |
|---|---|
| `04-the-disk-and-the-machine.md:275` | "The campaign's starting point was the owner's own `.st` file — the copy above. Another, older …" → recast as a reader's fact about the game's two known releases (the release described here, and an older copy-protected one); no campaign, no owner |
| `10-the-player.md:66` | "The up-shot branch, verbatim from the project (comments added):" → "verbatim from the game's code (comments added):" |
| `10-the-player.md:142` | `*(measured)*` sentence naming "the S6 run" → name what was measured against the game's behaviour, not a sitting |
| `10-the-player.md:172` | `*(measured: the S6 run saw the request word …)*` → same |
| `13-sound.md:185` | "What is not yet done — the open ticket #487 — is the *tracker decode* and a player that could play the SNDH …" → **#487 is closed and #561 landed**: the tracker is decoded (a re-implementation of the engine renders every booking; 29 clips sit in `audio/` with `catalogue.json`) and the SNDH wrapper itself is still not played as a file. Rewrite the closing state without a ticket number; #562 rewrites this chapter later |
| `14-copy-protection.md:3` | "The analysis exists because the owner had two images of the same game: the release he played as …" → recast so the reader meets two known releases, no owner/no "analysis exists" |
| `14-copy-protection.md:44` | "The campaign's rule is that copy protection is recorded, never defeated." → state it as the book's own rule (the protected original is described, not defeated) |
| `15-open-questions.md:36` | "the open ticket **#490**" → **#490 is closed** (the key/joystick injection instrument exists); drop the ticket number and state what is not known as a fact |
| `15-open-questions.md:44` | "decodes the tracker or plays the SNDH file yet (open ticket **#487**)" → **false since #561**: the tracker is decoded and rendered to clips; the SNDH file is not played as a file. Reword as a fact of the tools |
| `15-open-questions.md:53` | "(**EmuTOS 1.4**) in the emulator written for this project, driven by a small scratch program" → reader-facing: the emulator this book's measurements were run in, without "scratch program" |
| `README.md:53` | "the addresses the project keeps in its comments" → "the addresses the code keeps in its comments" |
| `README.md:64-67` | "The project, the guide, the images and the audio live outside the emulator's repository, in the analysis workspace (`/opt/data/the-st-analysis/rick-dangerous/`). … The witness … is a scratch citation checker (`work/guide-citations.py`)…" → replace the whole "Where the sources are" section with a reader's note: the code excerpts are the game's own code translated back to C statement by statement and verified to compile back to the original bytes; images decoded from the game's data with its palette; audio the game's own sound driver rendered by a re-implementation of it (the 29 clips and `catalogue.json` in `audio/`); third-party pictures credited (when #570 lands a credits appendix, point at it) |
| `README.md:79` | "Rendered 2026-12-22 — rewritten for human readers from the sitting-S6 mechanics guide." → drop the line (or replace with a plain edition note with no session history) |
| the two address tokens | `0x077F00` at `04:249` and `05:80` — a **value** (the top-of-RAM limit where the loader's stub sits), not an image address; today the checker already prints **0 unresolved** with the four projects, so this is optional now: if you keep `0x077F00` and pass all four projects it stays clean; if you prefer the guide-writing value form (`$077F00`), re-run the checker and quote it |

**Sentences #561 made false that no meta pattern catches — read them in the same pass:**

| file:line | what it says (what to do) |
|---|---|
| `15-open-questions.md:41-45` | "The tunes and the sound effects in chapter 13 were recorded from the game running in the emulator, so the output of the sound driver is measured. What is still a reading of the code: the tracker's stream language and the mixer's effect arithmetic — no tool in the emulator decodes the tracker or plays the SNDH file yet" → the 29 clips are now rendered from the driver by the tracker engine re-implementation and the PSG synth (only the three earlier clips were recorded from the machine); the tracker's stream language is decoded. Reword to say what is measured and how |
| `15-open-questions.md:55-57` | "the audio recordings of chapter 13 come from the same instrument, recording the machine's own sound chip output" → true of the three older clips only; the 29 clips are rendered, not recorded |

**Beyond these, read the 17 files for paraphrases the patterns miss:** "we", "our", "the author",
"this rewrite", "as explained in the notes", "the analysis", "this paper's" and any "project" that
means our repo — an editorial pass, not a grep-only one. Also fix the two stale line counts the
`the-st-software` READMEs quote for the guide (root `README.md`: "2 387 lines"; `revivals/
rick-dangerous/README.md`: "2 553 lines"; the guide is **2 560** lines today) — either recompute
them from your own `wc -l` or drop the number.

## 2. The asks, in order

### A1 — the editorial pass

Apply §1's decisions across the 17 files, in `the-st-software` worktree
(`/opt/data/the-st-wt/569-book-standalone`), keeping every technical claim, every *(static)* /
*(measured)* label (the owner's ruling), every figure and every code excerpt untouched otherwise.
The test for a kept sentence: could a reader who has never heard of `the-st`, Hermes or its sessions
read it? Do not add meta-commentary of your own; the book states what is true.

### A2 — the banned-token list

Write `revivals/rick-dangerous/guide/banned-tokens.txt`: one regex per line, `#` comments, plain
POSIX extended regex. Seed it with the classes measured here (`the-st`, `the-st-analysis`,
`\bticket\b`, `#\d{3,4}\b`, `\bsitting\b`, `\bS[1-7]\b`, `\bcampaign\b`, `\bowner\b`,
`analysis workspace`, `\bscratch\b`, `Rendered 2026`, `work/guide-citations`), worded to avoid false
positives a future chapter needs (e.g. "scratch table" of the tracker in `13-sound.md:101` is the
game's own structure — tighten the regex or reword the sentence; record which). `guide check`
(#565) reads this file when present; the file is the gate's input, the grep below is its manual
proof.

### A3 — the witness

- `grep -n -iEf` the final token list over `guide/*.md` → **0 hits** (quote the counts before/after:
  17 lines before, 0 after);
- `check-citations` with the store, the keys ledger and **the four projects** → **0 unresolved**
  over 17 files, 219 address tokens, 331 mentions (quote the tool's own JSON);
- the whole book in one file: every reader-facing claim is still a *reader's* claim — re-read the
  two #561 paragraphs of `15-open-questions.md` and the closing paragraph of `13-sound.md` with
  the catalogue open (`audio/catalogue.json`: 29 bookings, 9 songs, 17 effects, 3 timer lanes);
- the rebuilt HTML is not this ticket's (the builder is #565; the committed page still carries the
  16 `.md` hrefs and is stale against the markdown — if #565 has landed, rebuild it and quote the
  new size/sha once; otherwise state that the HTML rebuild follows #565);
- `wc -l` before/after and the line diff of the review: every changed line is a meta sentence, a
  sentence #561 made false, or the value form — no technical claim edited.

## 3. The bar to reproduce

- On `291cc929` (2026-12-27): 17 files, 2 560 lines; the 17 grep lines of §1 (16 real + 1 false
  positive); `check-citations` (four projects) 17 / 219 / 0 / 331 / **0** unresolved; the HTML
  2 602 212 B, sha256 `63d6e250…`, 16 `.md` hrefs.
- After: `check-citations` **0 unresolved**; the banned-token grep **0**; the guide's technical
  counts unchanged (17 files; line count quoted from your own `wc -l`).
- This ticket touches `the-st-software` only (and no `the-st` source): the-st `git diff` empty.

## 4. Traps

1. **The-st-software's hourly `SNAPSHOT` commit runs `git add -A` on the shared clone.** Edit and
   commit only in the `/opt/data/the-st-wt/569-book-standalone` worktree; push `HEAD:main` and
   rebase if a SNAPSHOT landed between fetch and push.
2. **The `the-st-analysis/rick-dangerous/guide/` copy is scratch and lags** — the authority is the
   `the-st-software` copy (`revivals/<slug>/guide/` is the verified one). Do not edit two copies.
3. **`check-citations` needs all four projects** (`body`, `unpacked`, `rickdat`, `rickprg`): with
   the body alone it prints the loader's addresses (`0x0FFF8240`, `0x077F00` ×2) and
   `unpack_read_bits` as unresolved gaps. The filing's §0 command had only the body project.
4. **`0x077F00` is a value, not an address** (`$077F00` is the guide-writing value form) — the
   checker accepts it today with the four projects, so this is a spelling choice; quote the
   checker's JSON either way.
5. **Do not strip the *(static)* / *(measured)* labels** — the owner ruled they stay. And do not
   change a claim's meaning while removing the sentence around it: the diff review in A3 is what
   proves it.
6. **`13-sound.md:101` "scratch table" is the driver's own structure**, not the agent's scratch —
   a `scratch` token regex hits it; reword or tighten the regex, and say which in the record.
7. **#561 rewrote chapter 13's two table rows and added three `<audio>` players plus the 29 clips
   in `audio/`** — do not undo them; the sentence at 13:139 ("Three audio clips, recorded from the
   game running…") is still true of those three, and the 29 rendered clips are referenced from
   `catalogue.json`, not from the chapter, until #562 places the players.
8. **Do not rebuild the HTML by hand** with the old scratch builder (#565 replaces it; the scratch
   builder is gone from the host) — the committed page still carries the 16 `.md` hrefs and the
   later widget tickets will rebuild it again; quote the builder's sha in the record.
9. **A `#` in a commit message via `-F` is a comment line** — write "the ticket", not a leading
   number sign, and commit messages through `-F <file>`, never `-m` with backticks.

## 5. Reading list

- Ticket **#569**; map **#549** Notes (owner rulings 2026-12-26; the standalone request quoted there).
- `revivals/rick-dangerous/guide/README.md` (front matter and "Where the sources are"),
  `14-copy-protection.md`, `13-sound.md`, `15-open-questions.md`, `04-the-disk-and-the-machine.md`,
  `10-the-player.md`; `audio/catalogue.json` (the 29 clips #561 landed).
- `.hermes/skills/the-st-game-revival/references/guide-writing.md` — the citation checker's token
  rules (values vs addresses) and the standalone rules.
- `revivals/rick-dangerous/guide/rick-dangerous-guide.html` — the 16 `.md` hrefs are #565's, not
  this ticket's.

# #569 — the book standalone: remove every trace of the project and the sessions, with a gate

> **Brief written 2026-12-26 on `origin/main` `445e52e8`** (host `7aecd6e9d21c`); the readings below
> were taken on the shared clone at that sha. Ticket
> **#569** (map #549), open, unassigned — one sitting of editing in `the-st-software`, plus a
> banned-token list the builder's check (#565) reads. The other frontier doors are #550, #551,
> #561, #563, #565.
>
> The owner's request (map #549 Notes): the book *"should not be linked to the-st project and our
> discussions, but should be readable as a standalone artifact"*; URLs in credits print as text;
> the *(static)* / *(measured)* labels stay. This ticket is the **only** writer of the guide's
> prose until #572–#575 start; land it first so the chapter tickets rebase on a standalone book.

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
wc -l *.md | tail -1                                        # 2387 lines in 17 files
# the meta census (measured on 445e52e8's guide copy, 2026-12-26) — see §1 for the 17 lines
grep -n -iE "the-st|#487|#490|ticket|sitting|\bS[0-9]\b|campaign|owner|analysis workspace|scratch|rendered 2026|the project" *.md
$CLI check-citations . --project ../project/body \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 220
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":201,"pairs":0,"mentions":289,"unresolved":2 …
```

Expected on `445e52e8` (2026-12-26): 17 files, 2 387 lines; the grep prints the lines in §1; the
citation checker prints 17 / 201 / 0 pairs / 289 mentions / **2 unresolved** — both `0x077F00`
(`04-the-disk-and-the-machine.md:84`, `05-memory-map.md:80`).

## 1. What the tree hands you — the meta census (measured 2026-12-26)

Every hit of the meta patterns over the 17 markdown files — **17 matching lines: 16 real hits plus
one false positive at `13-sound.md:101`** (the sound driver's own "scratch table", trap 5 below):

| file:line | what it says (what to do) |
|---|---|
| `04-the-disk-and-the-machine.md:110` | "The campaign's starting point was the owner's own `.st` file — the copy above. Another, older …" → recast as a reader's fact about the game's two known releases (the release described here, and an older copy-protected one); no campaign, no owner |
| `10-the-player.md:66` | "The up-shot branch, verbatim from the project (comments added):" → "verbatim from the game's code (comments added):" |
| `10-the-player.md:142` | `*(measured)*` sentence naming "the S6 run" → name what was measured against the game's behaviour, not a sitting |
| `10-the-player.md:172` | `*(measured: the S6 run saw the request word …)*` → same |
| `13-sound.md:185` | "What is not yet done — the open ticket #487 — is the *tracker decode* and a player that could play the SNDH…" → rewrite the chapter's closing state: the decode/player situation is a fact about the tools, not an open ticket |
| `14-copy-protection.md:3` | "The analysis exists because the owner had two images of the same game: the release he played as …" → recast so the reader meets two known releases, no owner/no "analysis exists" |
| `14-copy-protection.md:44` | "The campaign's rule is that copy protection is recorded, never defeated." → state it as the book's own rule (the protected original is described, not defeated) |
| `15-open-questions.md:36` | "the open ticket **#490**" → drop the ticket number; state what is not known as a fact |
| `15-open-questions.md:44` | "decodes the tracker or plays the SNDH file yet (open ticket **#487**)" → drop (and check it is true after #561) |
| `15-open-questions.md:53` | "(**EmuTOS 1.4**) in the emulator written for this project, driven by a small scratch program" → reader-facing: the emulator this book's measurements were run in, without "scratch program" |
| `README.md:53` | "the addresses the project keeps in its comments" → "the addresses the code keeps in its comments" |
| `README.md:64-67` | "The project, the guide, the images and the audio live outside the emulator's repository, in the analysis workspace (`/opt/data/the-st-analysis/rick-dangerous/`). The emulator's repository holds the tooling, the process and the records. The witness … is a scratch citation checker (`work/guide-citations.py`)…" → replace the whole "Where the sources are" section with a reader's note: the code excerpts are the game's own code translated back to C statement by statement and verified to compile back to the original bytes; images decoded from the game's data with its palette; audio from the game itself; third-party pictures credited (when #570 lands a credits appendix, point at it) |
| `README.md:75` | "Rendered 2026-12-22 — rewritten for human readers from the sitting-S6 mechanics guide." → drop the line (or replace with a plain edition note with no session history) |
| the two unresolved address tokens | `0x077F00` at `04:84` and `05:80` (the top-of-RAM limit where the loader's stub sits) is a **value**, not an image address; write it in the form the checker accepts as a value (the guide-writing rule: a value is written `$077F00`, never `0x…`) — confirm `check-citations` then prints **0 unresolved** |

Beyond these 15, read the 17 files for paraphrases the patterns miss: "we", "our", "the author",
"this rewrite", "as explained in the notes", "the analysis" and any "project" that means our
repo — an editorial pass, not a grep-only one.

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

- `grep -n -iEf` the final token list over `guide/*.md` → **0 hits** (quote the counts before/after);
- `check-citations` with the store and keys ledger → **0 unresolved** over 17 files, 201 address
  tokens, 289 mentions (quote the tool's own JSON);
- the rebuilt HTML is not this ticket's (the builder is #565; if #565 has landed, rebuild it and
  quote the new size/sha once; otherwise state that the HTML rebuild follows #565);
- `wc -l` before/after and the line diff of the review: every changed line is a meta sentence or the
  `0x077F00` value form — no technical claim edited.

## 3. The bar to reproduce

- On `445e52e8` (2026-12-26): 17 files, 2 387 lines; the 17 grep lines of §1 (16 real + 1 false
  positive); `check-citations` 17 / 201 / 0 / 289 / **2** unresolved (`0x077F00` ×2).
- After: `check-citations` **0 unresolved**; the banned-token grep **0**; the guide's technical
  counts unchanged (17 files; line count quoted from your own `wc -l`).
- This ticket touches `the-st-software` only (and no `the-st` source): the-st `git diff` empty.

## 4. Traps

1. **The-st-software's hourly `SNAPSHOT` commit runs `git add -A` on the shared clone.** Edit and
   commit only in the `/opt/data/the-st-wt/569-book-standalone` worktree; push `HEAD:main` and
   rebase if a SNAPSHOT landed between fetch and push.
2. **The `the-st-analysis/rick-dangerous/guide/` copy is scratch and lags** — the authority is the
   `the-st-software` copy (`revivals/<slug>/guide/` is the verified one). Do not edit two copies.
3. **The `0x077F00` fix is a spelling of a value, not a citation**: `check-citations` counts every
   `0x…` token as an address; write the tool's value form (`$077F00`) in both places and re-run the
   checker before claiming 0.
4. **Do not strip the *(static)* / *(measured)* labels** — the owner ruled they stay. And do not
   change a claim's meaning while removing the sentence around it: the diff review in A3 is what
   proves it.
5. **`13-sound.md:101` "scratch table" is the driver's own structure**, not the agent's scratch —
   a `scratch` token regex hits it; reword or tighten the regex, and say which in the record.
6. **Do not rebuild the HTML by hand** with the scratch builder unless #565 has landed — a page
   rebuilt by the old script still carries the 16 `.md` hrefs and the four later widget tickets
   will rebuild it again; quote the builder's sha in the record.
7. **A `#` in a commit message via `-F` is a comment line** — write "the ticket", not a leading
   number sign, and commit messages through `-F <file>`, never `-m` with backticks.

## 5. Reading list

- Ticket **#569**; map **#549** Notes (owner rulings 2026-12-26; the standalone request quoted there).
- `revivals/rick-dangerous/guide/README.md` (front matter and "Where the sources are"), `14-copy-protection.md`, `13-sound.md`, `15-open-questions.md`, `04-the-disk-and-the-machine.md`, `10-the-player.md`.
- `.hermes/skills/the-st-game-revival/references/guide-writing.md` — the citation checker's token rules (values vs addresses).
- `revivals/rick-dangerous/guide/rick-dangerous-guide.html` — the 16 `.md` hrefs are #565's, not this ticket's.

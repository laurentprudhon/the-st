# #572 — chapters 4–5 and 15: the machine, the memory map and the boot chain, with diagrams

> **Brief written 2026-12-27 on `origin/main` `13fda083`** (host `7aecd6e9d21c`), from a throwaway
> worktree whose §0 readings were run end to end; the guide is `the-st-software` `main` `c2f3b8c`
> (after #569 `d8bcdbf` and #563 `463743b`/`c2f3b8c`). Ticket **#572** (map #549, handle D4), open,
> unassigned — one sitting in `the-st-software`, `revivals/rick-dangerous/guide/` only.
>
> **Still blocked by #571 (D3, the figure kit)**, which is blocked by **#565** (C3, the guide
> builder, open and assigned). #569 (D1) landed in `d8bcdbf` and is closed. **§0's precondition
> decides whether this sitting may start**: if the builder's `guide` verb or the figure kit is not
> on `main`, take nothing and say so.
>
> It writes chapters **4, 5 and 15** only. #573 (6–7), #574 (8–9) and #575 (10–12) are parallel
> sessions on the other chapters; #570 (external art), #562 (audio), #566–#568 (maps, overlays,
> GIFs), #576 (the v2 excerpts) and #577 (the closing sweep) come after.

## Next ticket

**#572** — the machine, the memory map and the boot chain. The reader who finishes it knows what
an Atari ST is, where the game sits in its memory, and how the disk became the running game —
with four drawings that carry those claims.

## 0. Setup — the one thing first

```sh
export TMPDIR=/opt/data/cache/scratch-572; mkdir -p "$TMPDIR"
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 572-chapters-4-5-15 /opt/data/the-st-wt/572-chapters origin/main
cd /opt/data/the-st-wt/572-chapters
dotnet build tools/analysis-cli/analysis-cli.csproj -c Release -v q -nologo
CLI=$PWD/tools/analysis-cli/bin/Release/net11.0/analysis-cli
git -C /opt/data/the-st-software fetch -q origin
git -C /opt/data/the-st-software worktree add -b 572-chapters-4-5-15 \
    /opt/data/the-st-wt/572-chapters-software origin/main
G=/opt/data/the-st-wt/572-chapters-software/revivals/rick-dangerous/guide
P=/opt/data/the-st-wt/572-chapters-software/revivals/rick-dangerous/project
$CLI check-citations $G --project $P/body --project $P/unpacked --project $P/rickdat --project $P/rickprg \
    --store /opt/data/the-st-analysis/store/analyses/05a43357dff2f9ab.json \
    --ledger /opt/data/the-st-analysis/rick-dangerous/analysis/keys.json | head -c 200
#   {"ok":true,"verb":"check-citations","guideFiles":17,"addressTokens":219,"pairs":0,"mentions":332,"unresolved":0,"clean":true,"gaps":[] …
ls $G/*.md | wc -l; cat $G/*.md | wc -l                  # 17 files, 2556 lines
grep -v '^[[:space:]]*#' $G/banned-tokens.txt | grep -v '^[[:space:]]*$' > "$TMPDIR/tokens.re"
grep -nEf "$TMPDIR/tokens.re" $G/*.md                    # 0 hits
wc -c $G/rick-dangerous-guide.html                       # 2 602 212 B (sha256 63d6e250…) — stale until #565 rebuilds it
$CLI 2>&1 | head -c 200                                  # verb list; today it ends "check-citations, excerpt, rename or retype"
```

**The precondition — run these two before anything else; if either fails the ticket is still
blocked and the numbers above are all this brief has:**

```sh
$CLI 2>&1 | grep -c 'guide'                                         # 0 today: #565 (guide build/check) is not on main
git -C /opt/data/the-st log --oneline origin/main --grep '#571' | head -3   # empty today: the figure kit is not on main
```

If `guide` is absent: **#565 has not landed** — stop, comment one line on #565 saying #572–#575
wait on the builder, and take nothing. If `guide` is present and `#571` is not: **the kit has not
landed** — stop, comment one line on #571 saying #572–#575 wait on it, and take nothing. Do not
hand-draw an SVG and do not rewrite the chapter without its figures: the figures are half the
ticket and #571 exists so they are generated, not drawn.

When both are present, read **#571's brief and the builder's README** for the verb's arguments
and for the fence names and layouts of the kit (the-st's own book is the precedent:
`book/tools/draw-blocks.py` reads fenced `blocks`/`edges`/`layout` tables —
`groups`/`mapping`/`chips`/`sequence` — and `book/tools/draw-timing.py` reads `grid`/`signals`).
The kit's names are the kit's; use what is in the tree.

## 1. What the tree hands you (taken on `13fda083` / `c2f3b8c`)

| chapter | lines | images | ```c blocks | *(measured)* | sections |
|---|---|---|---|---|---|
| `04-the-disk-and-the-machine.md` | 281 | 0 | 1 (`rick_dat_unpack`) | 0 | The machine, in one page · What is on the disk · The envelope `RICK.PRG` · The packed game `RICK.DAT` · The unpacker · The loader · The game body · The protected original |
| `05-memory-map.md` | 104 | 0 | 0 | 0 | How the image is laid out (a 12-row regions table, then a 28-row table/variable list) · The hardware map (11 rows) |
| `15-open-questions.md` | 64 | 0 | 0 | 0 | Settled since the first measurements · Rests on the code alone · The sound engine · How the evidence was gathered |

- **Chapter 4 has no drawing and says it has one**: line 4 reads "This chapter draws it" over
  words only. Its numbers are the figure's rows: three chips (68000, Shifter, PSG YM2149), TOS in
  ROM, 1 MB of RAM `$000000`–`$0FFFFF`, the 50 Hz vertical blank, the traps (`trap #1` GEMDOS,
  `trap #13` BIOS, `trap #14` XBIOS), the vectors, the disk (368 640 B, four files: `AUTO/RICK.PRG`
  198 B, `RICK.PRG` 198 B, `RICK.DAT` 99 762 B, `RUN.S` 463 B), the packed stream (227 278 B) and
  the body (226 120 B, copied `0x015C5A` → `0x00CB04`, entry `0x00CC04`), the loader loaded at
  `0x0157D4` (entry `0x0157F0`), the stub's 25 longwords (100 B) at `0x077F00`.
- **The arithmetic the figures will show** (derived from those numbers, not yet printed anywhere):
  the loaded image `0x0157D4` + 227 278 B ends at `0x04CFA2`, which is exactly
  `0x015C5A` + 226 120 B — the body is the tail of the loaded image; its destination
  `0x00CB04..0x043E4C` lies **over the loader's own load address**, which is why the stub runs
  from `0x077F00`, above the image. The workspace `0x063800` + 116 736 B ends at `0x080000`; its
  two screen pages are `0x070000..0x077D00` and `0x078000..0x07FD00`, and the stub's 100 bytes
  (`0x077F00..0x077F64`) sit in the 0x300-byte hole between them.
- **Chapter 5's hardware table lists `$FFFF8201`, `$FFFF8800`, `$FFFFFC02` without ever saying
  they are above the 1 MB of RAM** — the reader of chapter 4 has no picture in which those
  addresses have a place; that is the progression gap the address-space figure closes.
- Chapter 5's own facts for the map: header 256 B at `0x00CB04`; `font_8x8` 256 × 32 B from
  `0x00CC0A`; `tiles_level_a` and `tiles_level_b` 256 × 32 B each; `level_maps` 47 maps 8 144 B;
  `macro_tile_table` 256 × 16 B; `title_logo_gfx` 32 000 B + 768; `entity_sprite_frames`
  256 × 336 B; three banners 5 120 B each (the table's end `0x0367DA`); code `0x0367DA..0x03FB72`
  (17 640 B of instructions in 132 functions) with the tables interleaved; variables up to
  `0x063800`; the workspace to `0x080000` and "the strip that runs from the top of RAM down to
  `0x077F00`, where the loader's stub sits".
- **The declarations are the authority for every field a figure names**: `project/body/decl/declarations.c`
  (e.g. `struct SubScreen` 14 B, `struct Entity` 76 B, `tilemap_buffer` 44 × 32 B at `0x03BD6A`,
  `entity_array` 76 B records from `0x03C2EE`); `project/body/compile --verify` prints
  `equal: true` on the image sha256 `e4afba32…6ae6b`. The level data is already extracted:
  `revivals/rick-dangerous/tools/levels.json` (236 153 B, sha256 `6e65d07a…7047`, from #563) —
  read it if a figure needs a map offset or a palette word; do not re-derive one by hand.
- **Forward references in these three chapters** (the rewrite's own list): 4 → chapters 5, 6, 14;
  5 → chapters 4 (×2), 7, 12, 13; 15 → chapters 2, 3, 10 (×3), 13 (×4). Each is a later chapter
  the reader has not met: the first use of what they name gets a one-line definition or a
  "chapter N" pointer, never a moved section.
- Chapter 15 after #569 and #561: the sound-engine and evidence sections are true of the 29
  rendered clips and the three recorded ones; the numbered-bullet count now reads "Three" /
  "All three".

## 2. The asks, in order

### A1 — the prose rewrite for progression (chapters 4, 5, then 15)

Keep every claim, every figure of the chapters' tables, the *(static)* / *(measured)* labels
(chapter 4 and 5 carry no `measured` label — do not add one unless you measure, see A3) and the
code excerpt untouched. What moves is **order and first use**:

1. **Chapter 4** — open with the machine and state the shape of its address space before a
   register appears: 1 MB of RAM `$000000`–`$0FFFFF`, the chips above it (`$FFFF8xxx` video and
   sound, `$FFFFFAxx` interrupts, `$FFFFFCxx` the keyboard port), the interrupt vectors down in
   low memory. Then the disk, the envelope, the packed game, the unpacker, the loader, the body,
   the protected original as they stand — with one sentence, where the stub is introduced, that
   the body's destination covers the loader's own load address and that this is why the stub runs
   from the top of RAM (verify the two addresses against the chapter's own numbers before writing
   the sentence).
2. **Chapter 5** — its opening (lines 6–11) is the place the reader is handed three bases: the
   body's `0x00CB04`, the loader's `0x0157D4`, and the top-of-RAM hardware. Say where each sits in
   the 24-bit space once, then let the tables follow; end the workspace paragraph with the screen
   pages and the stub's position already drawn in A2. Do not move the addresses out of this
   chapter — it is the one chapter of addresses.
3. **Chapter 15** — *adjust*: read it after 4 and 5 are rewritten and fix what they falsify or
   contradict (a chapter pointer, a claim a reworded paragraph changed); add nothing new except a
   question that the rewrite itself raises and leaves open, and then only in the same shape as
   the rows already there. Its four sections keep their shape; the sound-engine and evidence
   sections stay as #569 and #561 left them.

### A2 — the figures (the kit's fences, rendered by `guide build`)

Four drawings, each declared in the chapter as the kit's fenced block and rendered to inline SVG
by `guide build` (no separate file in `img/`, no hand-drawn SVG). Kind names below are what each
figure *is*; take the kit's own layout for it:

| figure | kind | the rows it declares (from the chapter) | read back from |
|---|---|---|---|
| 4·1 the machine as this book needs it | block map (groups) | 68000 · 1 MB RAM · TOS ROM · Shifter (video, `$FFFF8201`/`$FFFF8203`/`$FFFF8240`) · PSG YM2149 (`$FFFF8800`/`$FFFF8802`) · MFP (VBL, keyboard/MIDI, Timer A; vectors `$70`/`$118`/`$134`) · IKBD through the ACIA (`$FFFFFC00`/`$FFFFFC02`) · floppy; wires: the bus, the three interrupt sources to their vectors, sound registers, disk to TOS | its render + the rows printed beside it |
| 4·2 the game in memory while it runs | address layout | the loaded loader image `0x0157D4..0x04CFA2` (227 278 B) · the body's destination `0x00CB04..0x043E4C` (226 120 B) · the stub `0x077F00..0x077F64` (100 B) · the workspace `0x063800..0x080000` with its two screen pages `0x070000..0x077D00` and `0x078000..0x07FD00` · the stack above | same |
| 4·3 the boot chain | chain (sequence) | power-on → TOS boot → `AUTO\RICK.PRG` → `Mshrink`, `Cconws`, `Pexec` → `RICK.DAT`'s stub → unpack (backwards) → the loader `0x0157F0` → cracktro (`Cconws`) and key (`Crawcin`; `t` = trainer) → stub: 25 longwords to `0x077F00` → 226 120 B `0x015C5A` → `0x00CB04` → `jmp 0x00CC04` → `game_main` (chapter 6) | same |
| 5·1 the body image's layout | address layout | header 256 B (`0x00CB04`) · font, tiles A, tiles B, 47 maps, macro tiles, title logo, 256 sprite frames, the three banners (to `0x0367DA`) · code and its tables to `0x063800` (17 640 B of instructions, 132 functions) · the workspace `0x063800..0x080000` with the two screen pages and the stub | same |

- Every figure's rows are the chapter's own numbers (and the declarations where a size is
  quoted). A row you cannot source from the chapter, the declarations or `levels.json` is a row
  you drop, not invent.
- A figure with no rows (or a malformed row) must fail the build — that is the kit's contract;
  do not hand-patch its SVG.
- The hardware table of chapter 5 may fold into 4·1's details or become a fifth plate; the
  session's call, said in the record.

### A3 — the witnesses and the landing

- `$CLI guide build` then `$CLI guide check` on the guide (args as #565's README gives them):
  **0 failures**; the rebuilt page carries **0** non-anchor hrefs and every figure's inline SVG.
  Quote the page's new byte count and sha256 once, after the last edit; if `guide build` is not in
  the tree the sitting did not start (§0).
- `check-citations` with the **four** projects, the store and the ledger: **0 unresolved**; quote
  the tool's JSON (`guideFiles`, `addressTokens`, `mentions` move with the rewrite).
- the banned-token grep over `guide/*.md` (comments stripped from `banned-tokens.txt`): **0**.
- **every figure read back from its render**: open the built page (or the SVG the kit writes),
  check each figure's boxes and wires against its declared rows, and put the reading in the
  record (what the picture shows vs the rows). A figure nobody read is a caption nobody checked.
- `wc -l` before/after per file; `git diff --stat` of the branch lists **only** the ticket's
  chapters (plus a README TOC line if one became false — say so).
- The record: `docs/handoffs/the-st-572-after-chapters-4-5-15.md` and the brief rewritten as the
  closing state, in a `the-st` worktree off `origin/main`, pushed `HEAD:main`; PR in
  `the-st-software` merged as `Merge #572: …`; ticket closed with the table.

## 3. The bar to reproduce

- On `13fda083` / `c2f3b8c`: 17 files, 2 556 lines; `check-citations` 17 / 219 / 0 / 332 / **0
  unresolved**; banned-token grep **0**; page 2 602 212 B, sha256 `63d6e250…`; `img/` 65 files,
  `audio/` 35; `levels.json` sha256 `6e65d07a…7047`; `the-st` sources `src/ tools/ tests/ *.sln`
  content-address `5dfcaf98…`.
- After: `guide check` **0 failures** on the rebuilt page; `check-citations` **0 unresolved**;
  banned grep **0**; four figures declared and rendered, each read back; chapters 4, 5 and 15
  only; `the-st` sources unchanged (no `the-st` source edit is owed; the docs commit is the only
  `the-st` change); the page's size/sha quoted from the run after the last edit.

## 4. Traps

1. **Do not edit the code excerpts.** #576 (E1) converts them to the v2 notation later; in these
   chapters they stay verbatim with their comments. The one exception: if a comment states a
   claim the rewrite corrects, fix the comment word and say so in the record.
2. **Labels stay; a new timing or size claim is labelled.** *(static)* for what is read from the
   code or a declaration, *(measured)* only for what a run in this sitting saw — name the
   instrument and the run where it was seen. Chapter 4 and 5 have no `measured` sentence today.
3. **The banned-token list is the gate's input, not the session's.** `banned-tokens.txt` (22
   POSIX-ERE patterns) is read by `guide check`; do not edit it. Prefer rewording a true hit; if a
   pattern is wrong, file it.
4. **No addresses outside chapter 5 and the excerpts** (the book's own rule): the machine and
   boot-chain figures in chapter 4 show the addresses that chapter already prints (it prints them
   in its loader and body sections); a figure in any other chapter would need a different spelling.
5. **Do not add the later tickets' widgets**: no audio players (#562), no stitched or interactive
   maps (#566), no overlays (#567), no GIFs (#568), no external art or credits (#570), no v2
   excerpts (#576). This ticket leaves words and four diagrams.
6. **`the-st-software` is swept by an hourly `SNAPSHOT` `git add -A`**: edit and commit only in
   `/opt/data/the-st-wt/572-chapters-software`, push `HEAD:main`, and rebase if a SNAPSHOT landed
   between fetch and push.
7. **`TMPDIR` must exist before any `dotnet` call** (`MSB4014`/`MSB4223`; `dotnet build-server
   shutdown` then re-run if it bites).
8. **The kit's fence names and layouts are #571's.** Read #571's brief and the builder's README;
   do not copy the-st's `book/tools` names into the guide if the kit named them otherwise.
9. **Sibling sessions edit the other chapters.** Do not edit chapter 6–14 prose; if `README.md`'s
   table of contents line for chapter 4 or 5 became false, fix that one line and say so — and
   rebase if a sibling changed the same file.
10. **The page is stale until rebuilt.** Rebuild it with `guide build` after the last text edit and
    quote its size and sha once; never rebuild by hand and never claim the page matches before it
    does.

## 5. Reading list

- Ticket **#572**; map **#549** (Notes: rulings 1–8; handles D4–D7; the "Not yet specified" list);
  the figure kit **#571** and the builder **#565** (their briefs and the builder's README).
- `revivals/rick-dangerous/guide/04-the-disk-and-the-machine.md`, `05-memory-map.md`,
  `15-open-questions.md` — read them whole before cutting a section.
- `.hermes/skills/the-st-game-revival/references/guide-writing.md` — the six rules, the second
  pass's rules 1–6 ("Every chapter carries its own pictures", "The builders are tooling in the
  tree"), the pitfalls and the checklist.
- `the-st/book/tools/draw-blocks.py` and `draw-timing.py` — the precedent the kit mirrors
  (`blocks`/`edges`/`layout`, `grid`/`signals`).
- `revivals/rick-dangerous/project/body/decl/declarations.c`, `revivals/rick-dangerous/tools/levels.json`,
  `revivals/rick-dangerous/guide/README.md` (the TOC lines of chapters 4, 5, 15).

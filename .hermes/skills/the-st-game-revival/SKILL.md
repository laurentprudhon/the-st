---
name: the-st-game-revival
description: "Use when reviving an ST game from the owner's disk image: unpack, decompile, rebuild."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, game-revival, packer, unpack, decompile, rebuild, analysis]
    related_skills: [the-st-disk-analysis, the-st-analysis-toolchain, the-st-machine-debugging, the-st-handoffs]
---

# Game revival — the owner's disk image to reversible C, a rebuilt disk and a player's guide

Ticket **#477** is the campaign; `design/game-revival.md` is the repository-side process and this
skill is its operating instructions. Sitting 1 (S1) measured the unpack and the process kernel;
sitting 2 (S2) measured the game body's reversible-C project at scale and the naming pass; sitting
3 (S3) measured the assets — the four screen PNG round trips, the palettes, the font/tilesets, the
macro tiles and level maps, the entity sprite frames and the sound engine/tables; sitting 4 (S4)
measured the inputs — the IKBD handler's ACIA ledger with its reading PCs, the stick/scancode
storage and every control's read site on the live title; sitting 5 (S5, #478) landed the rebuild —
the FAT12 volume writer (`VolumeWriter.ReplaceFile`), the `.st` encoder (`StWriter`), `analysis-cli
rebuild` and `check-rebuild`, and reproduced the owner's image byte-identically; sitting 6 (S6,
#496) wrote the guide — the mechanics document cited into the reversible C, now in `the-st-software`
under `revivals/rick-dangerous/guide/` (17 markdown files, 2 387 lines, `img/`, `audio/`; its
citations are graded by the tree's `analysis-cli check-citations`, 0 unresolved), with the fresh
measurement of the P-pause death request `0x3DB1A` and the store revisions (`player_type_word`, the
HUD counters, `spawn_records`); the guide also has a
self-contained HTML edition (`guide/rick-dangerous-guide.html`), built by the tree's own
`analysis-cli guide build` (the builder landed as #565; `guide check` grades the page and
`scripts/guide-check.sh` runs it on the real guide). Sitting 7 (S7, #498) closed the #477 campaign with the screen —
re-reading this skill, `design/game-revival.md` and the README row against what S1–S6 landed,
correcting the stale rows in place and recording it (`docs/handoffs/the-st-498-after-s7-campaign-screen.md`).

**Since the #477 campaign closed**, its follow-ons all landed (#479 `depack`; #485/#486/#487 the
plane decoders and the tracker port; #490 raw IKBD injection on a floppy boot; #516/#517/#518/#519
the store/guide checks, `check-citations` and `excerpt`, `assets map`, the run conditions), and the
projects became **v2** (#552 the compiler, #553 the emitter/rename/retype, #554 EmuTOS, #555 the
four Rick Dangerous projects, #556 the game's shared structures and tables, #557–#560 the four
naming passes N1–N4 — the body reads by name: 776 store names, no `field_` placeholder, 0 `d_`
names, 4 563 statements). The body-side work continues in the map **#549**'s book tickets
(#561 sound render, #562 the book's sound, #563 level scene data, #565 the guide builder, #569 the
standalone book, #570–#577 the chapters, figures and the closing sweep); the compiler residue is
**#612/#616/#620**. **The last pass** brought the four projects onto the notation features that landed after the
#555 migration: the emitter's register-alias locals (#595; 78 in the body, 2 in `rickdat`, 2 in
`unpacked`; a register already bound by a hand-written local is left alone), `rickdat`'s
`u32 base_page @ sp + 4;` argument (#604) and `rickprg`'s `pea(rick_params.text/file/com)` (#620).
Then the residue was cleared: the 82 automatic `reg_dN` locals were renamed for their role
(`booking_id`, `red_threshold`, `phase`, `item_kind`, …) with a variable row each, and the two
stubs' data views were split into named pieces with rows — `rickdat`: `slide_stub`, `saved_ssp`,
`stream_end`, `unpacked_header`, `unpacked_length`, `text_base`, `saved_palette0`, `unpacked_end`,
`physbase`, `packer_banner`, `packed_stream`; `unpacked`: `body_copy_stub`, `cracktro_text`,
`body_image`. The guide's fenced excerpts were re-taken from the projects (`analysis-cli excerpt
--book`) on the five changed functions and the fragment, and the page rebuilt; `check-citations`
flags a stale fence line-for-line (`the excerpt of … has N lines against the function's M`), and
after a rebase on a sibling landing rebuild the page last so the README numbers match it.

A sitting takes its slice, files the next ticket and brief, and writes down what
it measured.

## When to Use

- Executing a Rick Dangerous / #477 sitting (or any revived title) from a brief
  `docs/handoffs/the-st-<n>-*.md`.
- A packed GEMDOS PRG on an ST disk image has to be unpacked from the machine's own RAM or the
  loader's depacker reversed.
- A rebuilt PRG or a rebuilt `.st` disk image has to be proven byte-identical to the owner's image.

## The rules that run the campaign

- **Analysis and instrumentation only.** `src/TheST.Machine` stays untouched
  (`git diff --stat <base> HEAD -- src/TheST.Machine` empty); a machine defect found on the way is
  its own ticket. Analysis-layer code (Emulator/CLI/harness) is only landed by a ticket that owns it.
- **The owner's images and the derived game code never enter `the-st`.** The projects and the guide
  live in `the-st-software` (`/opt/data/the-st-software/revivals/rick-dangerous/project/{body,unpacked,rickdat,rickprg}`
  and `.../guide/`, tracked in that repo, so a migration's before-state is in its git history); the
  session store and the ledgers stay under `/opt/data/the-st-analysis/` (`store/analyses/<image id>.json`).
  The image copy lives in a project's own `disks/` — `project/disks/05a43357dff2f9ab.st`. `the-st`
  carries the tooling, the process, the records and the briefs.
- **No circumvention.** Copy protection is recorded as a fact, never defeated. Running the title's
  own depacker (the loader the packer put in the file) is the title's own code path — allowed and
  required.
- **The process is the deliverable.** Update `design/game-revival.md` and this skill with what the
  sitting measured; file the missing tooling the sitting hit (review every scratch script the
  sitting ran against the tree: an instrument that had to be built outside the-st — a recorder, a
  renderer, a checker, a driver — is a ticket, not a footnote); write the sitting's record and the
  next ticket + brief. **This skill lives in two copies** — the repository's
  `.hermes/skills/the-st-game-revival/` (the deliverable, committed with the sitting) and the
  installed profile copy sessions actually load: reconcile them both ways first (`diff -rq`; a hunk
  written only in the profile copy is a correction the repo never received), edit the repo copy,
  then copy it over the profile copy and confirm `diff -rq` clean — a sitting that edits one copy
  leaves the next session loading the other. **The profile copy is shared by every sitting on the host:** concurrent sibling sessions copy their own worktree's skills over it between your sync and your close, so at the end the installed copy can be older than `main` or carry a sibling's in-flight notes a branch has not landed — compare against the merged repo copies at closing (`diff -rq .hermes/skills/<name> /opt/data/skills/<name>`), sync only when the repo copy is strictly ahead, and when the profile copy holds notes `main` lacks, report the drift instead of overwriting a sibling's work in progress; the repo (and `main`) copy is the authority.
- **Tooling tickets and the register are title-agnostic.** A missing-tool ticket asks for a
  general instrument — a verb over any boot, any frames, any project, any guide — never a
  Rick Dangerous shaped ask: no frame numbers, no one game's state bytes or record layouts, no
  guide's counts in the ask. A register row says what instrument is missing and what it blocks
  for any title; the proof — addresses, frames, counts — lives in `formats.md` and
  `witnesses.md` (the worked example's ledger). The rules state the reusable process first and
  point at the example second.
- **A sitting lands in the same session.** Its docs commit goes on a branch off `origin/main`, a PR
  opens naming the ticket, the record is amended with the PR number (amend, then force-push the
  unmerged branch) before the merge, the merge commit's subject names the ticket (`Merge
  #<ticket>: …` — `gh pr merge` writes GitHub's default subject and goes through GraphQL; use the
  REST merge payload with `commit_title`), the ticket closes, and the next sitting's ticket is
  filed and assigned in the same turn — file the ticket *first* and use the number the create call
  returns (the next free number is not `last+1` when siblings file in parallel), then write its
  brief with that number. The campaign's last sitting files no successor: it closes the campaign
  ticket with the graded table and recites the follow-on tickets that own the residue. Mechanics:
  `the-st-handoffs` → "Landing: the gate, the blessing, the merge". A PR body goes through a file
  too (`--body-file`), never a double-quoted `--body` with backticks — the shell substitutes them;
  a body mangled that way is repaired with `gh api --method PATCH
  repos/<owner>/<repo>/pulls/<n> --input <json>` (`gh pr edit` asks for `read:org`, which the token
  taken from the clone's remote URL does not carry). An issue body is rewritten the same way
  (`gh issue edit <n> --body-file <file> [--title …]`, then read it back with `gh issue view <n>
  --json body --jq .body`): the file must hold the new text — a batch whose `write_file` was
  refused (an existing path the session has not read) leaves the old file in place, and the edit
  then changes the title while silently keeping the old body; write to a fresh path or read the
  file first.
- **The load base is a RAM reading, not a constant.** Settle it from the dump (`file offset delta
  = base`), not from the phase map's first DMA destination: a base off by `$400` decompiles
  plausibly and moves every absolute address (`RICK.DAT`: true base `0x0157D4`; #431's `0x015BD4`
  was `$400` high).
- **A packer's re-implementation is proved against the machine's RAM, byte for byte.** Write the
  depacker in a scratch script, decode the file alone, and compare the output text with a RAM dump
  at the text's address (two frames, with 0 diffs). A `compile --verify` `equal: true` alone does
  not prove the decode (a wrong stream can round-trip).
- **A flat body image whose entry is not its base needs symbol seeds, not a wrapper.** The game
  body is a bare memory image (no GEMDOS header): `init --rom <block.bin> --base <base>
  --symbols <seeds.sym>`; the real entry (`block + 0x100` in the Rick Dangerous body) and every
  handler reached only by table/`lea`+`jsr (a2)` are `T` rows. The CLI's `rom` manifest records
  `entry = loadBase`, a recorded deviation; the pointer table at the base is data, never code.
- **The C keeps what, the store keeps why.** Names with evidence live in the session store
  (`<store>/analyses/<image-id>.json`, `the-st/analysis/1`), `session --lint` clean; apply a name
  to the project only for declared symbols (`void` functions and whole-extent `d_` blobs) and
  re-run `./verify`; named variables inside a larger blob stay literals until a retype pass.
- **A real title's asset shape may be one the `assets` verbs cannot express — file the decoder.**
  `assets screen`/`tile` know word-interleaved (width % 16) and contiguous-planes only; `assets
  sprite` knows five-field masked 16-px groups; `assets sndh` wraps an unmodified driver. The
  first real title's font/tilesets are 8-px **row-interleaved plane bytes** and its entity frames
  are **unmasked 32-px longword rows** — neither fits, so S3 filed #485 (tile layout), #486
  (sprite layout) and #487 (tracker decode + a real SNDH player) and put raw slices + the
  documented decode in the project, not a hand-rolled PNG hash in the record. A decode confirmed
  by a scratch script is documentation, never a tooling witness.
- **A guide's every claim names its source and says how it was known** (the S6 rule, the guide's
  `README.md`). Each claim carries a function + address (`src/statements.c`), a declaration +
  address (`decl/declarations.c`), a data-vocabulary name + address (the store), or a bare
  address — body addresses at base `0x00CB04`, loader addresses at `0x0157D4` named as such, never
  mixed — and each paragraph says **(static)** (the C and tables) or **(measured)** (the run
  named). **A chapter that presents a packaged program says that the file on disk is not the
  program in memory**: the packer stub, the algorithm (the bit stream and the token kinds in
  words), the decompiled unpacker quoted from the packer's own project, and the proof that
  unpacking from the file alone yields the unpacked project's image; the section that describes
  what the loader does then says which program does it. A chapter that skips the unpack step reads
  as if the packed file ran as written. Check it with `analysis-cli check-citations <guide-dir> --project <project> --store
  <store>/analyses/<id>.json --ledger <analysis>/keys.json` (and `analysis-cli excerpt <project>
  <function>` for a fenced block) — the scratch `work/guide-citations.py` was the first version of
  the same check. **Sweep the guide after every naming pass**: a renamed function or a corrected
  store row's name leaves the prose naming the old `fn_…`/`sub_…` or a dropped region row, and
  those read as unresolved citations; replace each stale fenced block with a fresh `excerpt`, and
  reword region rows that name no C symbol to the symbols the C carries. **Pass both `--store` and `--ledger`: without them every symbol and address reads
  unresolved (storeNames 0, ledgers 0, 72 gaps on the Rick Dangerous guide, against 2 with them)**, and
  take the verdict from this tool, not from the scratch checker's old 0 — a value written `0x…`
  outside the image (the top-of-RAM limit) is a gap here and is fixed by writing it `$…`. It must print
  **0 unresolved** over its own counts, and it must separate the three address
  classes — a small constant (`0x80`, `0xFF`) is not an address, S4/S6 ledger PCs
  (`0x03AE68`/`0x03AEA2`/`0x03AEBE`/`0xE00DC0`) resolve in the ledger JSONs not in
  `statements.c`, and a blob's exclusive end or an out-of-image header value is a value, written
  `…h`, never `0x…`.
- **The guide is written for a human reader, not for the author** (the owner's six rules,
  2026-12-22, ticket #505 — `references/guide-writing.md`): outside the memory map, no addresses
  (name the routines and variables the analysis devised); a vocabulary for someone who never saw
  an Atari ST, every machine mechanism introduced before it is used; explain instead of
  compressing; the sound as artefacts as well as the images; the reversible C quoted verbatim in
  fenced sections for the critical algorithms; and — because every map, trap and enemy was
  reversed — the player's part (the game, how to play, a **walkthrough** generated from the sub-
  screen/exit/spawn records) before the technical part. It opens with a **one-page manual**
  (`00-manual.md`): the story from the original manual and the reviews, the goal, the controls to
  start and during play, how to make progress without spoiling — `references/guide-writing.md`
  "The one-page manual". The rewritten guide is 17 markdown files, 2 387 lines, `img/` + `audio/`
  + the rebuilt HTML edition.
- **The book is a standalone artefact, written for a reader who owns only the file** (the
  owner's rules on the second pass, `references/guide-writing.md` → "The second pass"): it never
  mentions the project, the analysis, tickets, sittings, the owner or the writing of the book
  itself; every chapter carries its own figures — decoded images, attributed box/manual/disk
  crops, and drawn schemas, state diagrams and timing graphs as the visual form of the
  explanation; the whole sound table is playable at each mention, not a sampler; level maps are
  stitched per level from the exit-row / entry-scroll alignment, scaled in the text and
  clickable to a 1:1 scrollable view, with enemy/item and collision-mask overlay layers and a
  GIF for every animation the text names; and code excerpts are quoted in the typed, named
  notation with the provenance comment above each line. **The builders (HTML edition, walkthrough,
  map stitcher, audio renderer, figure generators) are tooling in the tree — `analysis-cli
  guide …` verbs or the book's committed tools — never scratch scripts**: the next title must
  not rebuild them.
- **A book chapter's figures are the builder's fences, never hand-drawn SVG and never a file in
  `img/`.** A chapter declares its state diagram, chain, bit plate, record or timing graph as
  fenced tables (`blocks`/`edges`/`layout`/`figure`, `bands`, `records`, `bits`,
  `grid`/`signals`); `analysis-cli guide build` renders each in place as inline SVG and fails
  naming the chapter, rule and line when a row is malformed or a label collides. The kit's
  vocabulary is `src/TheST.Emulator/Analysis/Guide/README.md` (not the-st's book's); every figure
  is read back from its render against its rows, every code excerpt is diffed against the parent
  revision (only the comment word the brief names may differ), and a timing claim the chapter
  rests on is measured (`keys` + `--peek-diff` over a per-pass variable) rather than asserted.
  The full loop — precondition, bar on the tip, read-back, rebuild last, a sibling landing
  mid-sitting — is `references/guide-writing.md` → "A chapter ticket's loop with the figure kit".
- **Committed title data is a script plus the JSON it writes, with `--check`.** `revivals/<title>/tools/`
  (outside `guide/`: it serves the map/figure work, not the book text) holds a plain-Python stdlib
  extractor and its output. The extractor reads the project's `manifest.original.image` + `loadBase`
  (or a bare image and `--base`), records the input's sha256 and base and never a host path,
  documents the JSON shape in its module docstring, asserts every count it reports, and checks its
  census against the guide's own bullet lines. `--check` re-extracts into a temporary file and
  compares byte-for-byte; the bare-image path must yield the same bytes as the project path (names
  derived by rule where the project's `declarations.c` is absent). The README row names the input
  sha256, the base and the directory choice.
- **Writing the sitting's documents is file-tool work, not shell work.** The guide, the record,
  the briefs and the design/skill edits go through `write_file`/`patch` (tracked, no approval
  wait); a multi-line `python3 - <<'EOF' … EOF` edit script in a terminal command can be flagged
  for approval and come back as a `BLOCKED` timed-out call, losing the edit. When that happens do
  not retry the command — make the same edit with the `patch` tool (or `write_file` the script
  to scratch and run `python3 <path>`, reading the file first).

## The pipeline (each step: command → witness; depth in `references/process.md`)

1. **intake** — copy the image from `/opt/data/the-st/store/` into a project's `disks/` (each
   `init`'d project has its own; the copy is `project/disks/05a43357dff2f9ab.st`), never
   commit it; record sha256, size and spool name.
2. **survey** — `analysis-cli survey|files|extract <image>` → container, geometry, BPB, FAT copies,
   root, boot checksum, diagnostics; files' sha256.
3. **layout** — `analysis-cli run <image> --rom <rom> --frames N` → the loading phase map (DMA
   ranges, bytes, sector reads, tracks); read the DMA destinations as file offsets before trusting
   a base.
4. **unpack** — `analysis-cli probe --rom <rom> --floppy <image> --frames F --ram-at F --no-digest
   --dir <dir>`; search the 1 MiB dump; reverse the loader; re-implement the depacker; compare the
   output text with RAM byte-for-byte; write the format down. A packed PRG the tree has a decoder
   for is decoded in-tree: `analysis-cli depack <packed PRG> [--out <out.prg>]` (#479, the Medway
   packer — the scratch script stays as the S1 measurement, not the route).
5. **decompile** — `analysis-cli prg|disasm|cfg|decompile [--base <addr>]` → census (functions,
   instructions, tiers, codeBytes, unknownBytes and their reasons); for a flat body image pass
   `init/decompile --rom <block.bin> --base <addr> --symbols <seeds.sym>` (see `process.md` §4.1).
6. **project/init** — `analysis-cli init <dir> --prg <file> --base <addr> [--disks <image>]` or
   `--rom <block.bin> --base <addr> --symbols <seeds.sym>`; `ANALYSIS_CLI=<cli> ./verify` →
   `equal: true`.
7. **naming with evidence** — `session <image> --store <dir>`, `--lint`; edit
   `decl/declarations.c` + `src/statements.c`; `./verify` after every edit (scale pass: `process.md` §5).
   The v2 project reads by name: `rename`/`retype` record both the C and the store row, the store
   resolves a project's body/PRG document through the `--derive` rows (`the-st-disk-analysis`
   `references/naming-with-evidence.md`), and a pass at scale follows
   `the-st-analysis-toolchain/references/naming-passes.md` (cut the project's worktree, write the
   name table, probe the spellings in scratch with `scripts/apply-v2-edits.py`, land per function,
   correct store rows in place, sweep the guide, re-take the gates).
8. **assets** — `analysis-cli assets screen|sprite|tile|sndh|rsc … --png … --png-roundtrip` → each
   asset round-trips identical. On the title: `assets screen <body> --width 320 --height 200|32
   --planes 4 --layout word-interleaved --offset <addr-0xCB04> --palette <16 words> --png <out>
   --png-roundtrip` for the title screen and the three banners, and `assets sndh <driver> --init
   <off> --exit <off> --play <off> --write <out>` for the 8 070-byte sound engine (`process.md`
   §4.2, `formats.md` §5); what the verbs cannot express is #485/#486/#487.
9. **inputs** — the game's own read sites (`statements.c`) + the ACIA ledger on the live title:
   `analysis-cli keys <rom> --floppy <image> --frames N --scancode MAKE:DOWN:UP --stick PORT:LEVELS:DOWN:UP
   --peek FRAME:ADDR:LEN --expect ADDR:MASK:VALUE --stop-when ADDR:MASK:VALUE` (#490, #519) mounts the
   disk in drive 0 and posts the raw schedule on the frame clock. Each control is attributed to its
   reading PC (the ledger's prefetch PC) and its byte/bit (`process.md` §4.3, `formats.md` §5.6).
10. **rebuild PRG** — the `rebuild` verb (landed S5, #478): `analysis-cli rebuild <project>
    --image <image.st> [--write <out.st>] [--path <volume path>]` compiles the project, replaces
    every volume entry whose 8.3 name equals the project's source name (`project.json`
    `prg.name`/`rom.name`, case-insensitive, any directory — `RICK.PRG` replaces `RICK.PRG` *and*
    `AUTO/RICK.PRG`) or the one at `--path`, reads every touched and untouched file back through
    a fresh volume and reports `replaced[]`/`preserved[]` with `originalSha256` = `compiledSha256`
    = `rebuiltSha256` (the witness: each rebuilt file's sha256 equals the original's).
11. **rewrite the disk image** — `VolumeWriter.ReplaceFile` (a same-size in-place replace on the
    file's own chain, the rest of the volume byte-for-byte) + `StWriter.Encode` (a `.st` is the
    logical dump verbatim, its length naming a geometry row); the `rebuild` verb's `--write` does
    both. Witness: the rebuilt image's sha256 equals the original's (`05a43357…f580` after
    `rebuild work/rickdat-project` then `rebuild project`; `RUN.S` preserved).
12. **verify the image** — boot the rebuilt image in the machine → same boot/probe witness
    (`probe --rom roms/emutos-1.4/etos256uk.img --floppy <rebuilt> --frames 1400`: pc `e13ca2`,
    12 410 921 instructions; `boot --floppy <rebuilt> --frames 1300`: the machine counters
    identical, `frames_to_desktop=never` — the cracktro waits for a key, S4).
13. **the guide** — the book in `the-st-software`
    (`revivals/rick-dangerous/guide/`: `README.md` + `00-manual.md` (the one-page
    manual for the player) + 15 chapters = 17 markdown files, 2 387 lines, `img/` (65 files),
    `audio/` (3 clips + the SNDH) and the self-contained HTML edition `rick-dangerous-guide.html`,
    built 2026-12-22 by a scratch builder — **no HTML builder ships in the tree yet (#565)**).
    **Part I — Playing** (01 the game, 02 how to play,
    03 the walkthrough generated from the sub-screen/exit/spawn records), **Part II — Inside the
    machine** (04 the disk and the machine, 05 the memory map — the one chapter of addresses — 06
    boot and screens, 07 graphics, 08 the levels, 09 the cast, 10 the player, 11 score/lives/high
    scores, 12 input, 13 sound with the audio players, 14 copy protection, 15 open questions).
    Rules in `references/guide-writing.md` and the chapter-figure loop ("A chapter ticket's loop
    with the figure kit" there); the extracts come verbatim from `statements.c`; the graders are
    the tree's `analysis-cli check-citations <guide-dir> --project …/body --project …/unpacked
    --project …/rickdat --project …/rickprg --store <analysis>.json --ledger keys.json` and
    `analysis-cli guide build` / `guide check` (the builder, the figure kit and the check landed
    as #565 and #571; `scripts/guide-check.sh` runs the check on the real guide): quote their own
    JSON after the last edit — the counts move with every prose edit, so a pinned figure goes
    stale. A markdown edit leaves the page stale: rebuild it with `guide build` after the last
    edit, commit the rebuilt page beside its markdown, and quote its size and sha once. The
    reading is `design/game-revival.md` §4.7 and §4.8, the witness `witnesses.md`, the HTML
    edition `process.md` §4.6.

## Traps index (all measured; the mechanism is in the reference)

| trap | what bites | where |
|---|---|---|
| base `$400` high | `RICK.DAT` loads at `0x0157D4` (text `0x0157F0`); #431's `0x015BD4` decompiles plausibly and shifts every absolute address by `$400` | `formats.md` |
| stub address off by a digit | the 49-byte stub runs at `0x0FFF00` (`Physbase()+0x7F00`, last 256 B of 1 MiB), not `$0FFFF00`; its copy source is `0x01593E`, not `0x015D3E` | `formats.md` |
| the unpacked image is already a PRG | it carries its own GEMDOS header (`601A`, tlen 227 246, empty reloc stream) — no synthetic wrapper and no project kind needed | `formats.md` |
| an absolute `jmp` stops the decompile closure | the entry ends `jmp $00077F00`; 227 174 bytes are unknown (`decodes but is not reached from the entry or a seed`); the body is reached through `0x00CB04` | `process.md` |
| the cracktro screen is console text | the "picture" is the TOS console rendering of the `Cconws` string at `0x015864`; it is not a bitmap asset | `formats.md` |
| dead XOR accumulator | the loader's `d5` XOR is never read; a depacker that ignores it matches the RAM byte-for-byte | `formats.md` |
| `.stx` garbage volume is protection | the copylock disk boots by its own `Getbpb`/`Rwabs` loader; its FAT/root bytes are scrambled data, not a reader flattening | `formats.md` |
| `compile --verify` is not a decode witness | a wrong decode can round-trip; compare the decoded text with the RAM dump (0 diffs) | `witnesses.md` |
| the check counts and the tree move | quote the check's own run (`grep -c '^  ok  '`), never arithmetic; the brief's bar constants may be stale after a landed CPU ticket — re-take on the tip | `witnesses.md` |
| `verify` needs `ANALYSIS_CLI` | the project's `./verify` execs `analysis-cli` from `PATH` or `ANALYSIS_CLI`; set it to the worktree's Release binary | `process.md` |
| re-decompiling a project loses the relocation stream | a PRG rebuilt from `manifest.original` without `relocations` decodes the pointer low-words as code and yields a plausible wrong text with no error (`manifest.relocations: []` in the output is the tell); concatenate header+text+data+relocations, or `image` for a ROM | `the-st-analysis-toolchain` |
| a fresh worktree's `cp -a /opt/data/the-st/roms/. roms/` overwrites tracked ROM files | the copy exists for the untracked TOS image and `.sym`, but the shared clone's checkout can sit on a sibling's older branch, so the copy also replaces the tracked EmuTOS artifact and `check-emutos-reversible` reds on a tree that is fine; follow it with `git checkout -- roms/emutos-1.4/etos256uk-reversec/` | `the-st-handoffs` gate-merge-traps §14 |
| a pointer into the code range is not a function | data tables point at variables and code operand immediates trial-decode to terminators; the trial gate alone accepts zeros/ASCII. Filter candidate storage sites to non-instruction bytes and targets to the code range (`0x367DA..0x3FB72` here), then gate and re-gate against the kept set | `process.md` §4.1 |
| raw body entry is a symbol seed | `init --rom` records `entry = loadBase` (0x00CB04), not the real entry (0x00CC04); seed the entry and the `0x3C6CC` handler-table pointers plus the four `lea a2`/`jsr (a2)` callbacks as `T` rows, or pointer-table data gets decoded as code | `process.md` §4.1 |
| rename a `d_` blob only when its extent is the object | the blob at `0xCC0A` is 170 960 B of font plus graphics, not the 8 KB `font_8x8` (256 glyphs × 32 B at `0xCC0A..0xEC0A`, followed by the two 8 KB tilesets `0xEC0A`/`0x10C0A`); renaming is free (verify proves it) but a misleading name sticks | `process.md` §5 |
| 8×8 tiles are 32 B, not 16 B | `0x14BDA` is a 16-byte **macro-tile index table** (4×4 blocks of tile indices, `byte<<4`) — S2 called it `tile_gfx_8x8`; the tile pixels are 32 B each (8 rows × 4 plane bytes, row-interleaved; font `0xCC0A`, tilesets `0xEC0A`/`0x10C0A`, index `byte<<5`) | `formats.md` §5 |
| a screen copy can overshoot the page | `draw_title_logo 0x3FB46` copies `0x400`×8 longs = 32 768 B: the 32 000 B 320×200 screen at `0x15BDA` plus 768 zero bytes at `0x1D8DA`; `0x3FA8E` and `0x3FACE` are the same 16 words at reset, `0x3FAAE` is the alternate palette | `formats.md` §5 |
| `0x3AE17` is the joystick port 1 record, `0x3AE18` the scancode | `ikbd_init 0x3AE1A` sends `$12` (mouse off) and `$14` (joystick event reporting); `ikbd_isr 0x3AE4E` stores the byte after `$FE` at `0x3AE16`, after `$FF` at `0x3AE17`, bare keyboard scancodes at `0x3AE18` (bit 7 = break) | `formats.md` §4 |
| the ledger's `readingPc` is the prefetch address | `0x3AE68` is the read at `0x3AE60`, `0x3AEA2` the read at `0x3AE9A`, `0x3AEBE` the read at `0x3AEB6` — the CPU's `_au` at the read's boundary; resolve the instruction from the project's statements, never by subtracting a constant | `formats.md` §5.6 |
| the title blocks before the game starts | the cracktro's `Crawcin` (TOS console read) sits at pc `e13ca2` from frame 2 and `0x3AE16..18` stay `00`; `boot --floppy --type` reports `frames_to_desktop=never`, `type_frame=never`, `type_bytes=0` (its frame needs the desktop) — no input, no body; the instrument is **#490** | `process.md` §4.3 |
| the trainer `'t'` is input-driven | the stub patches `0x6606` at `0x3E204`/`0x3E130`/`0x3E3D8` *because* `Crawcin` returned `0x74` (the loader's `cmp.b #$74,d0` at `0x15804`); injecting scancode `0x14` make / `0x94` break at the cracktro sets the three words (measured) | `formats.md` §5.6 |
| the level select is skipped on a fresh boot | `level_intro_screen 0x3B4B2` tests `*(u16*)0x3B4AE` at `0x3B4C0`; `game_main` clears it (`0x3F826`) and `check_level_exit 0x3B698` raises it — with 0 the SELECT LEVEL screen does not appear and the up/down bits clamp (`0x3B4AC` stays 0); the flow is title → briefing (`0x3D1E0`, trigger `0x3D360`) → play. S6: 0x03B4C0 needs **both** `0x3B4B0` **and** `0x3B4AE` non-zero, and the name-entry cheat `POOKY999` sets `0x3B4B0 = 0xFF` (`0x3AD9C`) — a second reason the screen never appears untricked | `formats.md` §5.6 |
| the dispatch table is 74 entries, not 25 | `entity_handler_table 0x3C6CC` is 74 longwords indexed `(type-1)*4` at `0x3CC5E`; types 24–73 all point at the generic object handler `fn_03ed48 0x3ED48`, type 74 at `level_script_step 0x3D442`; there is no `0xFFFF` sentinel. The S2 seed list's "25 handler pointers" is the count of *unique* targets, not the table's length | `formats.md` §5.4 |
| the level list has a fifth record | `0x3D10E` holds five 20-byte records: four levels plus the `LONDON` epilogue at `0x3D15E` (text `0x3D900`, script `0x38954`), loaded by `level_load 0x3D174` after level 3; the level counter stops at 4 | `formats.md` §5.4 |
| the animation block is two halves, with a null frame | the five level scripts sit at `0x388CE..0x389AA` between `anim_list_388C2` and `anim_list_389AA` — one range walk reads a script word (`0x006C0063`) as a frame; a `0x00000000` element is a **null frame** (no sprite: `patrol_handler_N` sets `frame = 0`), 18 entries in 16 lists, counted in the 49 lists' 132 / 84 distinct values | `formats.md` §5.4 |
| a map row is 32 px tall | screen height px = `rows × 32` (eight 32-px macro tiles across a row, not eight 8-px tiles); `scroll_x` and `exit.x` are 8-px rows (`y = x × 8`, `rows × 4` of them) | `formats.md` §5.3 |
| spawn records are 476 + 47 slots | `spawn_records[523]` = 476 six-byte records + 47 terminator slots (`00 FF 00 00 00 00`, one per screen), tiling the array in screen order; `pos_x`/`pos_y` mix axes (`x = pos_x & 0xF8`, `y = (world_x + (pos_x & 7)) × 8`; `pos_y & 0xF8` is `rect_x1`, its low bits the rect row and `stun_timer × 0x19`) | `formats.md` §5.4 |
| a citation checker must separate three address classes | small constants (`0x80`, `0xFF`), ledger PCs (`0x03AE68`/`0x03AEA2`/`0x03AEBE`/`0xE00DC0` — resolve in the ledger JSONs), and body/loader addresses (`statements.c` literals / declared blob ranges) are different namespaces; a blob's exclusive end or an out-of-image header value is a value (`…h`), not `0x…`; a name used for a function and a word (`bonus_timer_tick` `0x3DA14` / `0x3DA06`) makes a `name 0x…` pair ambiguous | `witnesses.md` |
| a pending death request can wait behind the P pause | `0x3DB1A` is raised by the hazard handlers and tested first in `player_update_handler` (`0x03DC56`); the play loop tests P after the entity pass (`0x03F978`) and enters the wait loop `0x03F98C` before the next player update — on resume `player_die 0x3E3D0` runs, `0x3DB04` becomes `0xFF`, and the "input ignored" frames are the death animation (`0x3C33C = 3`, x +3/call); `game_main` `0x03F932` skips the Esc test `0x03F968` while `0x3DB04` is set | `formats.md` §5.6 |
| the Space cheat is level-triggered | `palette_cheat_toggle 0x3FA44` compares `0x3AE18` with `0x39` on every call: a held make toggles per call, a 1-frame make once (`0x3FA42` 0x00FF, `0x3FACE` the alternate palette) | `formats.md` §5.6 |
| the real title's bitmap shapes have no `assets` verb | 8-px row-interleaved plane-byte tiles and unmasked 32-px longword sprite frames cannot be expressed by `assets tile`/`sprite`; S3 filed #485/#486 (and #487 for the tracker/SNDH player) rather than hashing a scratch decode | `tooling-gaps.md` |
| a `StopWhen` break condition is not a witness | the engine offers the condition only at the boundaries it hands out, so a hit list is phase-dependent (a site executed every frame can read 0 hits), and the same boundary re-fires on every resume unless the hit is deduped per (frame, pc); use the ledger's reading PCs and the state words at frame boundaries | `process.md` §4.3 |
| `RICK.PRG` and `AUTO/RICK.PRG` are the same file twice | `rebuild`'s name rule replaces every volume entry with the project's 8.3 source name — both (the envelope lists `AUTO/RICK.PRG`, `RICK.PRG`); `--path` names exactly one; replacing one only leaves the other stale and still bootable (TOS runs `AUTO/RICK.PRG`) | `formats.md` §6 |
| the writer is same-size only | `VolumeWriter.ReplaceFile` refuses a size change by name (grow/shrink would need cluster allocation, a FAT and a directory-entry rewrite); the rebuild's files round-trip to the same size; the plan is validated before a byte moves so a refusal leaves the image byte-identical | `formats.md` §6 |
| a directory matched the source name in a naive tree flatten | collecting the preserved files walks every entry — filter `IsDirectory` (and when matching targets): `Volume.ReadFile` refuses a directory by design (`'AUTO' is a directory`) | `process.md` §4.4 |
| `rebuild`'s `--out` is not the image | the generic `--out` pre-parse takes the payload file for every verb but `extract`; the rebuilt image needs `--write <out.st>` (the `assets sndh`/`assets screen` convention) | `process.md` §4.4 |
| a `.st` carries no geometry | `StWriter.Encode` validates the length against `DiskImageLoader.LookupSize` (the reader's own table); 368 639 bytes is refused by name — never "pad" a logical image into a container | `formats.md` §6 |
| `boot --floppy` on the title exits 2 | the image never reaches the desktop: the cracktro's `Crawcin` waits at pc `e13ca2` (S4), so the boot rows read `frames_to_desktop=never` and the exit is 2 on the original too — the identical reading is the witness | `process.md` §4.4 |
| building the guide's HTML edition | a wrapped markdown line starting with `#<digits>` becomes an H1 (splits the paragraph, duplicates a chapter id — grep `^#[0-9]`); palette channels scale `n * 0x22` to match the S3 round-trip; `loading="lazy"` on base64 data-URI images reads as broken in headless checks; serve the file on localhost rather than `file://` for browser verification | `process.md` §4.6 |
| a chapter's figure fails the build or drifts from its rows | the kit routes wires through 64 px gaps: a label on a same-row adjacent edge has ≈ 8 characters, a two-line label cannot share a 56 px row gap with a second, multi-column and diagonal edges fit any label; a malformed fence or a colliding label fails `figure-geometry` naming the wire and the line. A figure is a fence the builder renders; read it back from the built page's inline SVG | `guide-writing.md` |
| a sub-list under a numbered item collapses | Python-Markdown (`sane_lists`) needs **4 spaces** for the sub-list of a `2.` item; 3 spaces turns every bullet into one paragraph (`- while … - once …`), which reads as broken prose in the HTML — fix the markdown, not the CSS | `guide-writing.md` |
| audio in the guide's HTML edition | `preload="none"` leaves the player at `0:00 / 0:00` (duration unknown) — use `preload="metadata"`; a headless browser's `<audio>` element does not load at all (`readyState 0` / `networkState 2` for `data:`, `blob:` and `http:` alike, MP3 or Ogg), while WebAudio `decodeAudioData` on the same bytes works — verify a clip by `ffprobe` + the browser's decoder, never by a headless `<audio>` probe | `guide-writing.md` |
| `assets sndh decode` takes the driver slice, not the SNDH | the SNDH wrapper adds a header and is refused (`channel-table entry 0 carries command 34816`); pass the raw 8 070-byte extract (`sound_engine.bin`). The decode's channel table is the truth: 29 bookings = 9 music + 17 effect bookings + 3 timer lanes over a 20-record effect table, and song→booking is not in order | `guide-writing.md` |
| the tracker engine port stopped at `sound_tick` | **ported since #561** (`TrackerEngine.TimerInterrupt`): but the ISR belongs to command 2 (the timer lanes), not to the effects — an effect booking (command 1) is continued by `sound_mix_update` in the following `Tick`s (the voice's volume ramp and its duration countdown), end at flag bit 7 clearing. A guide that says "the effects' continuation is the Timer A ISR" has the two commands swapped | `assets-and-inputs.md` (`the-st-analysis-toolchain`) |
| an injection run that never reaches play | the game needs every press of the known-good script's prefix — the working script pressed fire three times (before the briefing, to leave it, to start play); a script missing the middle press leaves the level unstarted and reads exactly like "the game ignores the stick" — diff the event list against a working script before changing any timing | `process.md` §4.3 |
| a revival project's manifest holds a body or a PRG, not the disk | `rename`/`retype --store` resolves the owning analysis document by content: without a `--derive` row for the project's bytes the run writes a stray `analyses/<projectId>.json` (or fails "more than one document"); run `session <spool.st> --store <dir> --derive <file>…` once per project image | `the-st-disk-analysis` `naming-with-evidence.md` |
| a store row is a citation | dropping or renaming a row (or renaming a function in the C) leaves the guide's backticked mentions unresolved; sweep the chapters in the same pass and re-run `check-citations` — the store's 776 names are graded, not just filed. **The row and the C must agree by name, and neither `--lint` nor `check-citations` compares the two**: when you rename or split a local/data piece, grep the store for the new spelling first (a name already used by another row, e.g. `screen_base` for the body's word, makes the row ambiguous), change the declaration, the statements and the row's `name` in one pass, and re-read both files. A new local name must also not collide with the function's existing parameters/locals (`'x' is already a parameter`), and a `uses(...)` list is documentation the compiler does not validate — update it by hand when a symbol is renamed or split, or the head lies about the body. `lea(pc + symbol + offset)` and `pea(pc + symbol)` lower correctly for a byte inside a named piece. | `process.md` §4.5, `the-st-analysis-toolchain` `naming-passes.md` |
| a table's numbers are its bytes, not the prose that quotes them | the high-score table's `008000`..`001000` was read as 800 000..100 000 in the guide (chapters 2 and 11) and in the field comment — decode the glyphs and read the compare rule (`score_high` +0x02 word, `score_low` +0x04 long) before repeating a figure | `the-st-analysis-toolchain` `naming-passes.md` |

## References

- `references/process.md` — each pipeline step with its exact commands, the probe/RAM method, the
  decompile/init/verify details, §4.2 the assets (S3), §4.3 the inputs (S4), §4.4 the rebuild (S5),
  §4.5 the guide (S6: its shape, citation rule, the scratch checker and the driver-with-peeks
  recipe), §4.6 the guide's self-contained HTML edition (preview decoding, embedding, verification),
  and the per-sitting deliverables.
- `references/formats.md` — the Medway Boys / Zippy packer format measured on `RICK.DAT`, the
  addresses and sizes of the unpacked image, the `.stx` track map, the `.st` volume, §5 the
  title's asset and input shapes (screens/palettes, 8×8 row-interleaved tiles, macro tiles/maps,
  entity frames, the sound engine/tracker tables, the IKBD storage; S6's corrections: five level
  records, the 74-entry handler table, the three HUD counters, `POOKY999`, `0x3DB1A`) and §6 the
  rebuild's shapes (the in-place same-size writer, the `.st` encoder's length rule).
- `references/tooling-gaps.md` — the missing-tooling register (what landed: #479, #485–#487, #490,
  #516–#519 and #561 (the 29-booking render, `guide/audio/catalogue.json` + `render.py`); what the book
  tickets own: #562 the book's sound players, #563 level scenes, #565 guide builder,
  #569 standalone, #570–#575 figures, and the compiler residue #612/#616/#620) and the workarounds
  available today.
- `references/witnesses.md` — the readings a sitting must reproduce, the bar commands, the S6
  guide/citation rows, and what a docs-only landing must prove.
- `the-st-analysis-toolchain/references/naming-passes.md` — the naming pass at scale (the four
  passes N1–N4, the CLI facts, the v2 spelling limits, the guide sweep, the store hygiene).
- `references/guide-writing.md` — the owner's six rules for a guide written for a human reader,
  the book's shape, how the walkthrough / the excerpts / the audio / the HTML edition are made,
  the builder's hooks for chapter media (directives, the asset cache, media types, the check's SVG
  and data-URI rules), external credited illustrations (sourcing, cropping, credits appendix, the
  git exception), the pitfalls measured on the rewrite and the closing checklist.
- `design/game-revival.md` (the repository-side pipeline and campaign map),
  `design/analysis-toolchain.md` §5–§7, and the skills `the-st-disk-analysis`,
  `the-st-analysis-toolchain`, `the-st-machine-debugging`, `the-st-handoffs`.

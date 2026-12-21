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
rebuild` and `check-rebuild`, and reproduced the owner's image byte-identically. Slices S6–S7
remain (S6 is #496, the guide); each sitting takes one, files the next ticket and brief, and writes
down what it measured.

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
- **The owner's images and the derived game code never enter `the-st`.** The project lives outside
  the repository (`/opt/data/the-st-analysis/rick-dangerous/`: `disks/`, `work/`, `project/`,
  `analysis/`). `the-st` carries the tooling, the process, the records and the briefs.
- **No circumvention.** Copy protection is recorded as a fact, never defeated. Running the title's
  own depacker (the loader the packer put in the file) is the title's own code path — allowed and
  required.
- **The process is the deliverable.** Update `design/game-revival.md` and this skill with what the
  sitting measured; file the missing tooling the sitting hit; write the sitting's record and the
  next ticket + brief. **This skill lives in two copies** — the repository's
  `.hermes/skills/the-st-game-revival/` (the deliverable, committed with the sitting) and the
  installed profile copy sessions actually load: reconcile them both ways first (`diff -rq`; a hunk
  written only in the profile copy is a correction the repo never received), edit the repo copy,
  then copy it over the profile copy and confirm `diff -rq` clean — a sitting that edits one copy
  leaves the next session loading the other.
- **A sitting lands in the same session.** Its docs commit goes on a branch off `origin/main`, a PR
  opens naming the ticket, the record is amended with the PR number (amend, then force-push the
  unmerged branch) before the merge, the merge commit's subject names the ticket (`Merge
  #<ticket>: …` — `gh pr merge` writes GitHub's default subject and goes through GraphQL; use the
  REST merge payload with `commit_title`), the ticket closes, and the next sitting's ticket is
  filed and assigned in the same turn. Mechanics: `the-st-handoffs` → "Landing: the gate, the
  blessing, the merge".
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

## The pipeline (each step: command → witness; depth in `references/process.md`)

1. **intake** — copy the image from `/opt/data/the-st/store/` into the project's `disks/`, never
   commit it; record sha256, size and spool name.
2. **survey** — `analysis-cli survey|files|extract <image>` → container, geometry, BPB, FAT copies,
   root, boot checksum, diagnostics; files' sha256.
3. **layout** — `analysis-cli run <image> --rom <rom> --frames N` → the loading phase map (DMA
   ranges, bytes, sector reads, tracks); read the DMA destinations as file offsets before trusting
   a base.
4. **unpack** — `analysis-cli probe --rom <rom> --floppy <image> --frames F --ram-at F --no-digest
   --dir <dir>`; search the 1 MiB dump; reverse the loader; re-implement the depacker; compare the
   output text with RAM byte-for-byte; write the format down.
5. **decompile** — `analysis-cli prg|disasm|cfg|decompile [--base <addr>]` → census (functions,
   instructions, tiers, codeBytes, unknownBytes and their reasons); for a flat body image pass
   `init/decompile --rom <block.bin> --base <addr> --symbols <seeds.sym>` (see `process.md` §4.1).
6. **project/init** — `analysis-cli init <dir> --prg <file> --base <addr> [--disks <image>]` or
   `--rom <block.bin> --base <addr> --symbols <seeds.sym>`; `ANALYSIS_CLI=<cli> ./verify` →
   `equal: true`.
7. **naming with evidence** — `session <image> --store <dir>`, `--lint`; edit
   `decl/declarations.c` + `src/statements.c`; `./verify` after every edit (scale pass: `process.md` §5).
8. **assets** — `analysis-cli assets screen|sprite|tile|sndh|rsc … --png … --png-roundtrip` → each
   asset round-trips identical. On the title: `assets screen <body> --width 320 --height 200|32
   --planes 4 --layout word-interleaved --offset <addr-0xCB04> --palette <16 words> --png <out>
   --png-roundtrip` for the title screen and the three banners, and `assets sndh <driver> --init
   <off> --exit <off> --play <off> --write <out>` for the 8 070-byte sound engine (`process.md`
   §4.2, `formats.md` §5); what the verbs cannot express is #485/#486/#487.
9. **inputs** — the game's own read sites (`statements.c`) + the ACIA ledger on the live title: no
   CLI verb injects into a floppy boot today (**#490**); S4 drove `Controllers.Press/Release` /
   `Controllers.Stick` + `MachineDebugger` from a scratch driver outside the-st and emitted the
   `keys`-shaped JSON (`process.md` §4.3, `formats.md` §5.6). Each control is attributed to its
   reading PC (the ledger's prefetch PC) and its byte/bit.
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
13. **the guide** — mechanics document, cited into the reversible C → every claim names its
    function or address.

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
| a pointer into the code range is not a function | data tables point at variables and code operand immediates trial-decode to terminators; the trial gate alone accepts zeros/ASCII. Filter candidate storage sites to non-instruction bytes and targets to the code range (`0x367DA..0x3FB72` here), then gate and re-gate against the kept set | `process.md` §4.1 |
| raw body entry is a symbol seed | `init --rom` records `entry = loadBase` (0x00CB04), not the real entry (0x00CC04); seed the entry and the `0x3C6CC` handler-table pointers plus the four `lea a2`/`jsr (a2)` callbacks as `T` rows, or pointer-table data gets decoded as code | `process.md` §4.1 |
| rename a `d_` blob only when its extent is the object | the blob at `0xCC0A` is 170 960 B of font plus graphics, not the 8 KB `font_8x8` (256 glyphs × 32 B at `0xCC0A..0xEC0A`, followed by the two 8 KB tilesets `0xEC0A`/`0x10C0A`); renaming is free (verify proves it) but a misleading name sticks | `process.md` §5 |
| 8×8 tiles are 32 B, not 16 B | `0x14BDA` is a 16-byte **macro-tile index table** (4×4 blocks of tile indices, `byte<<4`) — S2 called it `tile_gfx_8x8`; the tile pixels are 32 B each (8 rows × 4 plane bytes, row-interleaved; font `0xCC0A`, tilesets `0xEC0A`/`0x10C0A`, index `byte<<5`) | `formats.md` §5 |
| a screen copy can overshoot the page | `draw_title_logo 0x3FB46` copies `0x400`×8 longs = 32 768 B: the 32 000 B 320×200 screen at `0x15BDA` plus 768 zero bytes at `0x1D8DA`; `0x3FA8E` and `0x3FACE` are the same 16 words at reset, `0x3FAAE` is the alternate palette | `formats.md` §5 |
| `0x3AE17` is the joystick port 1 record, `0x3AE18` the scancode | `ikbd_init 0x3AE1A` sends `$12` (mouse off) and `$14` (joystick event reporting); `ikbd_isr 0x3AE4E` stores the byte after `$FE` at `0x3AE16`, after `$FF` at `0x3AE17`, bare keyboard scancodes at `0x3AE18` (bit 7 = break) | `formats.md` §4 |
| the ledger's `readingPc` is the prefetch address | `0x3AE68` is the read at `0x3AE60`, `0x3AEA2` the read at `0x3AE9A`, `0x3AEBE` the read at `0x3AEB6` — the CPU's `_au` at the read's boundary; resolve the instruction from the project's statements, never by subtracting a constant | `formats.md` §5.6 |
| the title blocks before the game starts | the cracktro's `Crawcin` (TOS console read) sits at pc `e13ca2` from frame 2 and `0x3AE16..18` stay `00`; `boot --floppy --type` reports `frames_to_desktop=never`, `type_frame=never`, `type_bytes=0` (its frame needs the desktop) — no input, no body; the instrument is **#490** | `process.md` §4.3 |
| the trainer `'t'` is input-driven | the stub patches `0x6606` at `0x3E204`/`0x3E130`/`0x3E3D8` *because* `Crawcin` returned `0x74` (the loader's `cmp.b #$74,d0` at `0x15804`); injecting scancode `0x14` make / `0x94` break at the cracktro sets the three words (measured) | `formats.md` §5.6 |
| the level select is skipped on a fresh boot | `level_intro_screen 0x3B4B2` tests `*(u16*)0x3B4AE` at `0x3B4C0`; `game_main` clears it (`0x3F826`) and `check_level_exit 0x3B698` raises it — with 0 the SELECT LEVEL screen does not appear and the up/down bits clamp (`0x3B4AC` stays 0); the flow is title → briefing (`0x3D1E0`, trigger `0x3D360`) → play | `formats.md` §5.6 |
| the Space cheat is level-triggered | `palette_cheat_toggle 0x3FA44` compares `0x3AE18` with `0x39` on every call: a held make toggles per call, a 1-frame make once (`0x3FA42` 0x00FF, `0x3FACE` the alternate palette) | `formats.md` §5.6 |
| the real title's bitmap shapes have no `assets` verb | 8-px row-interleaved plane-byte tiles and unmasked 32-px longword sprite frames cannot be expressed by `assets tile`/`sprite`; S3 filed #485/#486 (and #487 for the tracker/SNDH player) rather than hashing a scratch decode | `tooling-gaps.md` |
| a `StopWhen` break condition is not a witness | the engine offers the condition only at the boundaries it hands out, so a hit list is phase-dependent (a site executed every frame can read 0 hits), and the same boundary re-fires on every resume unless the hit is deduped per (frame, pc); use the ledger's reading PCs and the state words at frame boundaries | `process.md` §4.3 |
| `RICK.PRG` and `AUTO/RICK.PRG` are the same file twice | `rebuild`'s name rule replaces every volume entry with the project's 8.3 source name — both (the envelope lists `AUTO/RICK.PRG`, `RICK.PRG`); `--path` names exactly one; replacing one only leaves the other stale and still bootable (TOS runs `AUTO/RICK.PRG`) | `formats.md` §6 |
| the writer is same-size only | `VolumeWriter.ReplaceFile` refuses a size change by name (grow/shrink would need cluster allocation, a FAT and a directory-entry rewrite); the rebuild's files round-trip to the same size; the plan is validated before a byte moves so a refusal leaves the image byte-identical | `formats.md` §6 |
| a directory matched the source name in a naive tree flatten | collecting the preserved files walks every entry — filter `IsDirectory` (and when matching targets): `Volume.ReadFile` refuses a directory by design (`'AUTO' is a directory`) | `process.md` §4.4 |
| `rebuild`'s `--out` is not the image | the generic `--out` pre-parse takes the payload file for every verb but `extract`; the rebuilt image needs `--write <out.st>` (the `assets sndh`/`assets screen` convention) | `process.md` §4.4 |
| a `.st` carries no geometry | `StWriter.Encode` validates the length against `DiskImageLoader.LookupSize` (the reader's own table); 368 639 bytes is refused by name — never "pad" a logical image into a container | `formats.md` §6 |
| `boot --floppy` on the title exits 2 | the image never reaches the desktop: the cracktro's `Crawcin` waits at pc `e13ca2` (S4), so the boot rows read `frames_to_desktop=never` and the exit is 2 on the original too — the identical reading is the witness | `process.md` §4.4 |

## References

- `references/process.md` — each pipeline step with its exact commands, the probe/RAM method, the
  decompile/init/verify details, §4.2 the assets (S3), §4.3 the inputs (S4), §4.4 the rebuild (S5),
  and the per-sitting deliverables.
- `references/formats.md` — the Medway Boys / Zippy packer format measured on `RICK.DAT`, the
  addresses and sizes of the unpacked image, the `.stx` track map, the `.st` volume, §5 the
  title's asset and input shapes (screens/palettes, 8×8 row-interleaved tiles, macro tiles/maps,
  entity frames, the sound engine/tracker tables, the IKBD storage) and §6 the rebuild's shapes
  (the in-place same-size writer, the `.st` encoder's length rule).
- `references/tooling-gaps.md` — the missing-tooling register (#478/#479/#485/#486/#487, the S4
  input-injection note) and the workarounds available today; #478 landed in S5.
- `references/witnesses.md` — the readings a sitting must reproduce, the bar commands, and what a
  docs-only landing must prove.
- `design/game-revival.md` (the repository-side pipeline and campaign map),
  `design/analysis-toolchain.md` §5–§7, and the skills `the-st-disk-analysis`,
  `the-st-analysis-toolchain`, `the-st-machine-debugging`, `the-st-handoffs`.

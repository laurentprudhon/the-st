# Game revival — from the owner's disk image to reversible C, a rebuilt disk and a player's guide

Ticket **#477** (the campaign; wayfinder map and deliverables in its body). This is the repeatable
process measured so far: sitting 1 (S1, 2026-12-21, tree `0d98cd1e`) took the unpack and the process
kernel. The skill `.hermes/skills/the-st-game-revival/` carries the same process as operating
instructions (commands, traps, formats, witnesses); the sitting records live beside this file under
`docs/handoffs/` (`the-st-477-after-s1-the-unpack.md`).

## 1. The rules the campaign runs on

- **Analysis and instrumentation only.** `src/TheST.Machine` stays untouched in every sitting
  (`git diff --stat <base> HEAD -- src/TheST.Machine` empty) unless a ticket owns analysis-layer code;
  a machine defect found on the way is its own ticket, never fixed here.
- **The owner's images and the derived game code never enter `the-st`.** The project lives outside
  the repository (`/opt/data/the-st-analysis/rick-dangerous/`: its `disks/` holds the copied image,
  its `work/` the unpacked image and probes). `the-st` carries the tooling, the process, the records
  and the briefs.
- **No circumvention.** Copy protection is recorded as a fact, never defeated. Running the title's
  own depacker (the loader the packer put in the file) is the title's own code path — allowed, and
  required.
- **The process is the deliverable.** Every sitting updates this document and the skill with what it
  measured, and files the missing tooling it hit.
- **The witness column of the slice table (§3) does not move**, though the order S2–S6 may shift as
  the tree dictates.

## 2. The pipeline — each step with its command, its witness and the format it pins

| # | step | command | witness | formats pinned |
|---|---|---|---|---|
| 1 | **intake** | copy the owner's image from `/opt/data/the-st/store/` into the project's `disks/`; never commit it; name it by the spool handle (first 16 hex of sha256) | the image's sha256, size and spool name recorded in the project's `analysis/` | the store's handle convention (`design/host-layer.md` §9) |
| 2 | **survey** | `analysis-cli survey <image>`, `files`, `extract --file all --out <dir>` | container, geometry, BPB, FAT copies, root, boot checksum, diagnostics, entropy; the files' sha256 | disk containers (`design/disk-loader.md`); `.stx` track map measured in S1 (`formats.md`) |
| 3 | **layout** | `analysis-cli run <image> --rom <rom> --frames N [--dump addr:len]` | the 7-row loading phase map: issuing PC, contiguous DMA range, bytes, sector reads, tracks; the files' load addresses | the TOS loading phases (`design/analysis-toolchain.md` §7.4 step 2) |
| 4 | **unpack** | `analysis-cli probe --rom <rom> --floppy <image> --frames F --ram-at F --no-digest --dir <dir>`; then search the RAM dump and reverse the loader; re-implement the depacker in a scratch script and compare | the unpacked file's load base, range and sha256; the depacker output equals the RAM text byte-for-byte; the format written down | `RICK.DAT`'s packed format (S1: `formats.md`) |
| 5 | **decompile** | `analysis-cli prg <file>`; `disasm`/`cfg`/`decompile [--base <addr>]` | the census (functions, instructions, tiers, codeBytes, unknownBytes and their reasons); `compile --verify` equal on the result | the reversible C (`design/analysis-toolchain.md` §5) |
| 6 | **project/init** | `analysis-cli init <dir> --prg <file> --base <addr> [--disks <image>]`; `./verify` (`ANALYSIS_CLI`) | the project shape (`decl/ src/ assets/ analysis/ skills/ project.json verify`) and `equal: true` at once | the project shape (`design/analysis-toolchain.md` §7.3) |
| 7 | **naming with evidence** | `session <image> --store <dir>`; `--lint`; edit `decl/declarations.c` + `src/statements.c`; `./verify` after every edit | names with a body fact (trap, operand, string, caller); `session --lint` clean | the evidence rule (`the-st-disk-analysis` → `references/naming-with-evidence.md`; `design/analysis-toolchain.md` §4.3) |
| 8 | **assets** | `analysis-cli assets screen\|sprite\|tile\|sndh\|rsc <file> … --png <out> --png-roundtrip` | each asset PNG/SND round trip identical | the asset formats (`design/analysis-toolchain.md` §6; `the-st-analysis-toolchain` → `references/assets-and-inputs.md`) |
| 9 | **inputs** | `analysis-cli keys <rom> …`; the game's own read sites | the key map resolved against the live machine and the game's read sites: each control attributed to its reading PC | the input ledger (`design/analysis-toolchain.md` §6) |
| 10 | **rebuild PRG** | the `rebuild` verb (not landed: **#478**) | rebuilt PRG bytes equal the original files | the PRG container (`formats.md`) |
| 11 | **rewrite the disk image** | the FAT12 volume writer + `.st` encoder (not landed: **#478**) | rebuilt disk image sha256 equal to the original's (`05a43357…f580` for the target) | FAT12 volume + `.st` (`formats.md`) |
| 12 | **verify the image** | boot the rebuilt image in the machine and probe it | the same boot/probe witness as the original; the title reaches its desktop/screen | the witness agreement (`the-st-machine-debugging`) |
| 13 | **the guide** | write the mechanics document, cited into the reversible C | every claim names its function or address (reviewed against the code) | — |

## 3. The campaign map (slices S1–S7, #477's body)

| slice | the ask | witness | state |
|---|---|---|---|
| **S1** | the unpack and the process kernel: A1–A4 | unpacked image (base, range, sha256) + `compile --verify` equal on it; `design/game-revival.md` + `.hermes/skills/the-st-game-revival/` seeded; missing-tooling tickets filed | **landed 2026-12-21** (`docs/handoffs/the-st-477-after-s1-the-unpack.md`) |
| **S2** | the game's reversible-C project(s): the decompiled title named with evidence (session store `session --lint` clean at scale), every function equal under `compile --verify`; the naming workflow written down | project(s) at scale: functions/statements verified equal, lint clean, the naming rules in the skill | **filed #480**, brief `docs/handoffs/the-st-480-rick-dangerous-s2.md` |
| S3 | the assets: screens, sprites/tiles, palettes, sounds/music extracted and round-tripped; the format documented | each asset PNG/SND round trip identical; the decode documented with its addresses | named in #477 |
| S4 | the inputs: the key map resolved against the live machine and the game's own read sites | `keys` on the rebuilt title; each control attributed to its reading PC | named in #477 |
| S5 | the rebuild: FAT12 volume writer, `.st` encoder, `rebuild` verb, `check-rebuild` rows, `validate.sh` row; rebuilt PRG bytes equal original files and rebuilt image sha256 equal `05a43357…f580` | the image hash equals the original's; the rebuilt disk boots the title with the same boot/probe witness | **filed #478** |
| S6 | the guide: mechanics, level/entity formats, engine loops, interrupts/sound, screen flow, scoring/timer, controls, cited into the reversible C | the document reviewed against the code: every claim names its function or address | named in #477 |
| S7 | the campaign screen: re-read the skill/design against what the sessions actually did; close #477 | the process doc and skill match the landed tooling and its evidence | named in #477 |

## 4. What sitting 1 measured (2026-12-21 on `0d98cd1e`)

### 4.1 the two images

- **Target**: `05a43357dff2f9ab.st` — "Rick Dangerous (1989)(Core Design - Firebird)[cr Medway Boys][t].st",
  sha256 `05a43357dff2f9ab5479733ca9ba17f1a2a753309d828c4de1f8ddb21550f580`, 368 640 B, 80×1×9×512,
  BPB agrees, boot checksum `$6EB0` (not bootable; TOS mounts and runs `AUTO/RICK.PRG`), 0 diagnostics,
  0 flags, 4 files: `AUTO/RICK.PRG` 198 B, `RICK.PRG` 198 B (same bytes, sha256 `ab932481…`),
  `RICK.DAT` 99 762 B, `RUN.S` 463 B.
- **The original** `79c2d1d15e908ed2.stx` (Firebird UK/FR) — 943 464 B, `.stx` 83×1×10, track length
  6 233, boot checksum `$1234`, "Protection (C)1989 Rob Northen Computing", 80 diagnostics, boot
  800 frames never reaches the desktop (pc `$E13CA2` in the ROM FDC wait, 30 disk commands, fdc
  track 54, 28 interrupts, 0 dropouts). **Its garbage volume is the protection, not a reader
  defect**: every descriptor payload is returned as the file stores it (the survey's boot bytes =
  track 0 sector 1's descriptor payload byte-for-byte; the root garbage = the descriptor payload at
  logical offset 5632), the file carries no FAT12 signature, and its boot sector is the copylock's
  first loader stage (BIOS `Getbpb`/`Rwabs` reads logical sectors 482/484/486/488 = track 48
  sectors 3..10 two at a time to `_membot`, whose first word is `60 00 00 88`). Protection
  documented, not bypassed; `.stx` not the target.

### 4.2 the unpack (`RICK.DAT` → the game)

- `RICK.DAT` (sha256 `f5d3676b5a8ce71d76745446f7ed73082241d91ee315245de2fac39793c080da`, magic `601A`,
  absflag `$FFFF`, text 99 730 B, 0 fixups) is loaded at **base `0x0157D4`** (text at `0x0157F0`,
  `p_tbase = 0x0157F0`, `p_dbase = 0x02DD82`). #431's `0x015BD4` / entry `0x015BF0` was `$400` high
  (every absolute address in that decompile is `$400` too high); the base is a RAM reading, not a
  constant.
- The loader (552 code bytes, 4 functions, 177 instructions) unpacks in place to
  `0x015AF0..0x0004D2BE` via a 49-byte stub copied from `0x01593E` to `0x0FFF00` (`Physbase() +
  0x7F00`, the last 256 bytes of a 1 MiB machine; the brief's `$0FFFF00` has an extra F); the stub
  slides the unpacked text down over the loader (to `0x0157F0`) and jumps there.
- The depacker reads its bit stream **backwards** from the end of TEXT (`outlen` u32 at
  `text_end-4`, two seed words below; 32-bit big-endian words; refill XOR/ROXR sentinel; tokens:
  short literal run, 2-byte copy, 3/4-byte copies, long copy, long literal run). Format in
  `formats.md`; re-implementation `/opt/data/the-st-analysis/rick-dangerous/work/depack-rick.py`
  (file-only). Its output, `rick-unpacked.prg` (227 278 B, sha256
  `3401459fc7ffeb2752f8b899b2ab8dc32ab77e56088809ccab463c72f8798ab7`), is a **standard GEMDOS PRG**:
  magic `601A`, tlen 227 246, dlen/blen/slen 0, flags 0, absflag 0, empty relocation stream — no
  synthetic wrapper or project kind needed. **Proof**: its text (227 246 B) equals RAM at `0x0157F0`
  at frames 1200 and 1600 byte-for-byte.
- The unpacked entry (`0x0157F0`, 72 code bytes, 1 function, 19 instructions, 16 statements)
  prints the cracktro via `Cconws(0x015864)` — the "screen" is the TOS console's rendering of that
  text, not a bitmap — waits in `Crawcin` (`'t'`/0x74 sets the trainer flag), copies a 100-byte stub
  from `0x015838` to `0x00077F00`, and `jmp $00077F00`. The stub copies 0xDCD2 longwords
  (226 120 B) from `0x015C5A` to **`0x0000CB04`** (with three `move.w #$6606` trainer patches at
  `0x03E204`, `0x03E130`, `0x03E3D8` when the trainer is on) and jumps to `0x00CC04` — the game
  body's working base is `0x00CB04`, which is S2's decompile target. `compile --verify` on the
  unpacked bootstrap project: `equal: true` (header 28/28, text 227 246/227 246, reloc 4/4);
  `cfg`'s unknown ranges are `0x0157D4..0x0157F0` (28 B) and `0x015838..0x04CFA2` (227 178 B).
- The packed `RICK.DAT` itself also round-trips as a PRG at base `0x0157D4` (177 instructions,
  4 functions, 552 code bytes, 99 178 payload bytes as data, `compile --verify` `equal: true`,
  rebuilt sha256 = the file's) — so a byte-identical `RICK.DAT` rebuild needs no packer.

## 5. The missing-tooling register

| tool | state today (measured on `0d98cd1e`) | what it blocks | ticket |
|---|---|---|---|
| FAT12 volume writer (`Volume` is read-only: `Open`/`Report`/`Files`/`Find`/`ReadFile`/`ExtractTo`) | missing | putting a rebuilt file's bytes back on its cluster chain | **#478** |
| `.st` raw encoder (`MsaWriter.Encode` and `StxWriter.Encode` exist; `StReader` has no writer) | missing | writing a rebuilt `.st` container | **#478** |
| `analysis-cli rebuild` verb (no verb takes a project + image, replaces files and re-encodes) | missing | the S5 round trip `PRG bytes equal, image sha256 equal` | **#478** |
| `analysis-cli depack` (the Medway packer decoder) + `check-depack` | format written (`formats.md`), re-implemented in the project's `work/depack-rick.py`; no in-tree decoder/verb | re-unpacking a packed title from the tree alone | **#479** |
| unpacked-image project kind (`init`/`decompile` take `prg` or `rom` only) | **not needed** — the unpacked image carries its own GEMDOS PRG header (S1 settled) | — | none |
| the process (was one record, `/opt/data/the-st-analysis/rick-dangerous/analysis/report.md`) | landed in S1: this document + the skill | — | #477 |

## 6. Formats pinned so far

Short index; the full tables are in `.hermes/skills/the-st-game-revival/references/formats.md`.

- **The Medway Boys / Zippy packer** (measured on `RICK.DAT`): backwards bit stream from TEXT's end,
  big-endian 32-bit words, `outlen` at `text_end-4`, dead XOR accumulator, ROXR sentinel refill,
  the token table; the loader's placement (`p_tbase+0x300`, slide-down via a stub at `Physbase()+
  0x7F00`) and the two-stage body copy to `0x00CB04`.
- **`.stx` track map** (measured on `79c2…stx`): 83 image+sector tracks (flags `0x0061`), 10
  descriptors × 512 B per track, bit positions 4 832 bits apart (604-byte fields), image size =
  `MFMSize`, three image-only extra tracks (80–82), and the copylock boot chain (boot → track 48
  sectors 3..10 → stage 2).
- **FAT12 `.st` volume** (target): 80×1×9×512 = 368 640 B; boot checksum `$6EB0`; 2 FAT copies
  agree; 4 files; cluster-chained data.

## 7. Reading list

- #477 body (the campaign), the sitting records under `docs/handoffs/` (`the-st-431-after-agent-kit.md`,
  `the-st-477-after-s1-the-unpack.md`), the successor briefs (`the-st-480-rick-dangerous-s2.md`).
- `design/analysis-toolchain.md` §1.4 (address classes), §4.3 (session store), §5 (the reversible C),
  §6 (assets and inputs), §7 (the kit and the process), §9 (checks), §10–§11 (what is open).
- `design/disk-loader.md` (containers, BPB, root), `design/machine-debugging.md` §4 (the probe and
  its dumps), `design/host-layer.md` §9 (the content-addressed store).
- Skills: `.hermes/skills/the-st-game-revival/`, `the-st-disk-analysis`, `the-st-analysis-toolchain`,
  `the-st-machine-debugging`.

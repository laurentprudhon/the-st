# EmuTOS 1.4 and TOS 1.62 — the incompatibility register and the per-image patch plan

Ticket #695 (from the M1 sitting #412, at the owner's ask of 2026-12-28: *"can't we list these
incompatibilities between emutos 1.4 and tos 1.62 in great details in a dedicated design document, so that
we can then try to develop special case patches for the disk images involved ?"*). Measurements dated
2026-12-28, taken on `main` `7ddb7bff` (`00ad9ee0` above it is #690's EmuTOS-names pass: analysis sources and
harness only — the machine, seam, input and page are unchanged). The probe scripts and dumps are kept in
`/opt/data/cache/the-st-wordplus-sitting/`.

The shell boots one of two operating-system families (ADR 0010): **EmuTOS 1.4**, shipped in
`roms/emutos-1.4/` (`etos256uk.img`, `etos256fr.img`, 262 144 bytes, with `.sym` and `.src`), and the
owner's **TOS 1.62** dumps in `--tos-dir /opt/data/cache/tos162-owner` (`tos162uk.rom`, `tos162fr.img`,
identified by `roms/tos-hashes.json`; no `.sym`, anchors in `roms/tos-1.62-anchors.json`).

## 1. The rule

- **An incompatibility is a guest's expectation of what its operating system does**, met by one image and
  not the other: a TOS internal reached through a system vector, a table the guest walks, a ROM header
  field, an OS answer. The emulator answers with the image's own bytes; where the images differ, the
  difference is the guest's environment, not a chip defect.
- **A special-case patch is a change of the media, never of the machine**: a documented byte patch to a
  disk image, identified by its content hash. No branch in a chip, no title check in `MachineHost` or the
  seam, no edited OS ROM. The machine stays faithful; the guest's disk is the guest's.
- **Each failing title gets a dossier** with the guest's own bytes, what each OS answers at the same step,
  and the candidate patch with its price — so a patching session starts with the numbers rather than a
  symptom.

## 2. The register

| # | the guest | fails on | the measured signature | the OS-side difference | ticket | patch |
|---|---|---|---|---|---|---|
| C1 | Spectrum 512 (`spectrum_512_antic_software.st`, handle `1a6a7c18938e6678`, 737 280 bytes; `SPECTRUM.PRG`) | EmuTOS 1.4 UK | `Panic: Address Error`, `misc=33F1 opcode=33E8 addr=00E03DE3 sr=0310 pc=text+$2BA`; deterministic; TOS 1.62 runs | `Kbdvbase` → `kbdvecs.vkbderr`: EmuTOS answers a two-byte `just_rts`, TOS 1.62 answers TOS code; the app's word-offset arithmetic lands odd inside EmuTOS's `_ascii_out` (§3) | #693 | candidate, §3.3 |
| C2 | 1st Word Plus 2.02 disk 1 (`718297d3b38e787b`; `WORDPLUS.PRG`) | TOS 1.62 UK | halt at `$00171A`: `cpu stuck`, `halted: true`, `pc 0x00171A`, word `illegal`, `sp 0xFFFFFFEE`; 38 952 368 instructions; the same halt on a TOS 1.62 boot with the Spectrum disk in drive A (11 057 618 instructions, frame 2810) | open (#687) | #687 | not yet — cause open (§5) |
| C3 | 1st Word Plus 2.02 (same) | EmuTOS 1.4 UK | the line's tail as dither/noise cells; screen memory holds them (paint = memory, 256 000/256 000); VDI blitter flag off changes nothing | not shown to be an OS difference; its TOS 1.62 comparison waits on C2 | #686 | not this register's |
| C4 | the shell's typed characters | — | UK/NL: identical tables in both families (`e105f5a25ec0`); FR: one position differs (`$1A`) plus the Alt/dead lists (§4) | keyboard-table data | — | note, §4 |
| C5 | any guest reading the ROM header at `$E00000` | both | version word `$0206` (EmuTOS 1.4) vs `$0162` (TOS 1.62) (§4) | ROM header | — | note, §4 |

C1 is the worked dossier; it shows the shape the others will take.

## 3. C1 — Spectrum 512 under EmuTOS 1.4: the `Kbdvbase` chain

### 3.1 The app's own code

Relocated by GEMDOS: the owner's run had `basepage=$15AF0 text=$15BF0`; the probe run `basepage=$132F0
text=$133F0` — the same code, the same crash, base-independent. Read from the crashed probe
(`debug-disasm` + `debug-mem`; offsets below are from `text`):

| at | words (as read) | instruction |
|---|---|---|
| `text+$29C` | `3F3C 0022` | `move.w #$0022,-(sp)` — XBIOS function 34 = `Kbdvbase` |
| `text+$2A0` | `4E4E` | `trap #14` (XBIOS) |
| `text+$2A2` | `548F` | `addq.l #2,a7` |
| `text+$2A4` | `2040` | `movea.l d0,a0` — `&kbdvecs` |
| `text+$2A6` | `2068 0004` | `movea.l 4(a0),a0` — `vkbderr`, the second long |
| `text+$2AA` | `3028 001C` | `move.w 28(a0),d0` — a word at `+$1C`, taken as an offset |
| `text+$2AE` | `41F0 001C` | `lea 28(a0,d0.w),a0` |
| `text+$2B2` | `23C8 0001 E2CA` | `move.l a0,$01E2CA` — an app global |
| `text+$2B8` | `33E8 0002 0001 E3FC` | `move.w 2(a0),$0001E3FC` — **the fault** |
| `text+$2C0` | `2F3C … 3F3C 0026 4E4E 5C8F 600C` | XBIOS(38) `Supexec` with `text+$2D0` |
| `text+$2D0` | `23F9 0000 0070 0000 0070 4E75` | `move.l $70,$70; rts` — the no-op supervisor stub |
| `text+$2DC` | `2079 … 0C58 6100 66FA 3010 43F0 0000 45D1 3E3C 0006 0C5A 8606 57CF FFFA 4A47 6BE2 23C9 …` | a ROM scan: walks for the word `$6100` (`bsr.s`), reads the displacement word, then looks for `$8606` within seven words |

The panic's `D0=0000301F` is the word read at `text+$2AA`; the panic's `pc=text+$2BA` is the 68000's
address-error saved PC, two bytes past the faulting opcode word `$33E8` at `text+$2B8` (its destination
`$0001E3FC` is an even app-BSS cell; only the **source** `2(a0)` is odd).

### 3.2 What each OS answers at the same step

| the step | EmuTOS 1.4 UK | TOS 1.62 UK |
|---|---|---|
| XBIOS(34) `Kbdvbase` returns | `$00002588` (`_kbdvecs`, in EmuTOS's `.sym`) | `$00000E6E` |
| the nine vector longs there (midivec, vkbderr, vmiderr, statvec, mousevec, clockvec, joyvec, midisys, ikbdsys) | `$E00D70, $E00DA6, $E00DA6, $E16930, $E16878, $E03256, $E00DA6, $E00D40, $E00DA8` | `$E0412E, $E03D08, $E03D08, $E03814, $E10C32, $E03336, $E03814, $E03CC6, $E03CD4` |
| the bytes at `vkbderr` | `4E 75` — `rts` (`just_rts`), the next routine's code from `$E00DA8` on (`70 00 12 38 FC 00 …`) | `4E 75` — `rts`, then TOS's keyboard-error code (`10 29 00 02 B1 FC 00 00 0C D2 66 00 04 12 …`) |
| the word at `vkbderr+$1C` | `$301F` | `$0100` (the low word of a `bsr.w` displacement at `$E03D22`) |
| `a0 = vkbderr+$1C+word` | `$E03DE1` — **odd**, inside `_ascii_out` (`$E03CC6+$11B`) | `$E03E24` — even, in TOS 1.62's keyboard code |
| `word at a0+2` | would read `$E03DE3` → **address error** (odd) | `$0EBD` — read, no fault; the app goes on to the `Supexec` stub and the `$6100`/`$8606` scan |

So the same arithmetic yields an even in-ROM address on TOS 1.62 and an odd address inside unrelated
EmuTOS code on EmuTOS 1.4: the app takes whatever word sits at `vkbderr+$1C` as an offset, and only its
parity decides the fault. The emulator executed EmuTOS faithfully — `_kbdvecs` is EmuTOS's own symbol and
the values read are its own bytes; the same program on a real ST running EmuTOS 1.4 reads the same.

### 3.3 What a patch would have to answer

**Open measurement first.** The app's continuation on TOS 1.62 was not traced: what it does with the two
cells (`$01E2CA` the computed pointer, `$01E3FC` the word) and what the `$6100`/`$8606` scan finds. The
next session measures it on a probe shell under TOS 1.62 (launch `SPECTRUM.PRG`, read the process's
basepage, break at `text+$2C0`/`text+$2E0` with `debug-break pc:<relocated>` once the base is known, or
watch the two cells with `debug-mem`'s `setAt`).

**Candidate patches**, once that is known — all of them to the disk image, none to the machine or an OS:

- **P1 (skip the chain).** Replace the 16 bytes `text+$2A4..$2B3` (`movea.l d0,a0; movea.l 4(a0),a0;
  move.w 28(a0),d0; lea 28(a0,d0.w),a0; move.l a0,$01E2CA`) with a load of what the TOS 1.62 run yields
  (or with `movea.l #<addr>,a0; move.l a0,$01E2CA`) — the patch's bytes depend on the open measurement,
  and its file offset depends on the PRG's load/relocation layout (the image is one 737 280-byte `.st`
  with `SPECTRUM.PRG` in its directory).
- **P2 (parity guard).** `bclr #0,a0` or `and.w #$FFFE,d0` before the `lea` — cheap, but only safe if the
  read value is a pointer the app later treats loosely; it may not be.
- **P3 (steer to the other OS).** The same image under TOS 1.62 opens `SPECTRUM.PRG`'s window without the
  panic (measured, §2 C1). If the app's full function under TOS 1.62 is not confirmed, this is the
  zero-patch option: the page's `images` selector already offers the four start-up images.

A patched image is a new file with a new content hash (the store is content-addressed: its id is the hash
of its bytes), so the store sees a second entry, never a rewrite of the original.

## 4. The differences the two OSes show, measured

- **Keyboard tables** (`research/keyboard-layouts.json`, §5/§8 there):
  - UK and NL: one layout in both families — `emutos-uk`, `tos162-uk-a/b`, `tos162-nl` all carry
    `e105f5a25ec0`; 0 positions differ from the machine's QWERTY.
  - FR: `emutos-fr` is `18c4c2259c94`, `tos162-fr` is `df0051f2f3ec`; they differ at position `$1A` in all
    three columns: EmuTOS `norm $01, shift $02, caps $01` (dead-key markers) plus an Alt pair list
    (`1A→5B`, `1B→5D`, `28→5C`, `2B→40` = `[ ] \ @`) and two dead lists; TOS 1.62 `norm $5E` (`^`),
    `shift $B9` (`¹`), `caps $5E`, no Alt list and no dead list.
  - The two Swedish TOS 1.62 images differ from each other in six shifted keypad positions, and
    `1.62-cz` prints no code above `$7F` except `§` (§8 there) — outside the shell's four images, noted
    for completeness.
  - Consequence for the resolver: the join reads the image's own tables, so typing `^`, `¹`, `[`, `]`,
    `\`, `@` on the French image resolves differently under the two OSes (on EmuTOS FR they are Alt/dead
    entries, on TOS 1.62 `^` and `¹` print from position `$1A`; the others have no position in either
    column and take the position rule). `boot --type --tos` still refuses by name
    (`tools/validation-harness/BootCommand.cs:423`), so no typed TOS row has measured this yet.
- **ROM header** (`$E00000`, first long): EmuTOS 1.4 `60 2E 02 06 00 E0 00 30 …` — version word `$0206`;
  TOS 1.62 `60 2E 01 62 00 E0 00 30 …` — `$0162`. A guest that reads the header to pick a TOS-internals
  layout (as C1 does through the vectors) sees two different numbers.
- **AES desktop identity** (`design/validation.md` §3.1): EmuTOS's `_gl_apid` is the AES's id for its
  client desktop, TOS 1.62's desktop is the AES's own application inside the ROM and `_gl_apid` stays 0
  by construction, the witness being `_thedesk`; the frame counts to the desktop are 789 (EmuTOS) and
  759 (TOS 1.62) at `--frames 1400`.
- **Kbdvbase** (C1, §3.2): the RAM address returned (`$002588` vs `$000E6E`), the vector contents (EmuTOS's
  `just_rts` vs TOS code) — the one measured incompatibility so far.

## 5. C2 — 1st Word Plus under TOS 1.62 (open)

Measured, not yet explained (#687 owns the search): launching `WORDPLUS.PRG` from `DISK A` under TOS 1.62
UK mono halts the CPU at `$00171A` — `status.cpu: "stuck"`, `debug-cpu` `halted: true`, `pc 0x00171A`, its
`next` decoded as an illegal opcode, `sp 0xFFFFFFEE` with the stack top four longs `$FFFFFFFF`, and the
`$1700` window read as repeating `$26000000 $171A`; 38 952 368 instructions; EmuTOS 1.4 runs the same disk
to its editor. The same halt signature was seen on a TOS 1.62 boot with the Spectrum 512 disk still in
drive A (11 057 618 instructions, frame 2810, white screen; booting again after ejecting the disk reached
the desktop).

What this buys the register: the halt is not one program's jump to a bad pointer — two different guests
reach the same `$171A`/`illegal`/`$FFFFFFEE` state — so the cause is likely a shared TOS 1.62 path (or its
exception vectors) under this machine. A patch to the 1st Word Plus disk is only sized once #687 names the
instruction that jumps there; a patch to the TOS image is not on the table (§6).

C3 (#686, the 1st Word Plus line tail under EmuTOS) is not in this register until a screen-memory reading
says the two OSes draw it differently; its TOS 1.62 comparison is blocked by C2.

## 6. The per-image patch plan

**Identity.** The store is content-addressed: a file's 16-hex handle is a prefix of the hash of its bytes
(`SpoolStore`), and a write-back renames the file to its new hash. A patched image is therefore a *new*
entry; the original is never rewritten in place. The spool's sidecar keeps the display name; a patched
copy wants its own name and its parent's hash beside it.

**A patch record** (checked in as data, one file or one array under a documented path — the owner picks):

| field | meaning |
|---|---|
| `source_sha256` | the image the patch applies to (full hash; the store handle is its 16-hex prefix) |
| `case` | the register's row (`C1` …) |
| `format`, `size` | as the loader identifies them (`.st`, 737 280 bytes) |
| `patches[]` | `{offset, original, patched}` — the original bytes are checked before writing, so a wrong or already-patched image is refused by name |
| `reason` | one sentence, naming the OS difference it works around |
| `witness` | the row or record that grades it (a check name, a seam scenario, a dated record) |
| `date`, `author` | provenance |

**Applying it.** Three shapes, the owner's ruling (§7):

- **(a) offline script.** A `scripts/` tool reads the record, verifies the source hash and the original
  bytes, writes a patched copy into the store (new hash, new handle), and the page lists it. Nothing
  automatic; the owner inserts it as he does any disk. *Recommended first*: it keeps the host free of any
  title knowledge, and the patch table stays reviewable data.
- **(b) host-side at upload/insert.** The host reads the table and offers the patched image beside the
  original (`Spectrum 512 — patched`); automatic, but it is title-specific behaviour entering the host,
  and the page must say what was changed (a silent byte change on a disk is what a store must not do).
- **(c) no patch — the other OS.** Where the title runs under the other image (C1 under TOS 1.62), the
  selector already does it; the register records the cross-OS status per title so this stays a choice.

**Rules that do not move.** The machine stays faithful; patches live in the media or in data about media;
no chip gains a conditional, no `MachineHost` verb grows a title table; an OS ROM is never patched (the TOS
image is the owner's file, and the EmuTOS image is the project's reference guest).

**Witness per patch.** (1) a pure check of the table: every record's `source_sha256` matches the image it
names, every `original` matches the bytes at `offset`, and the patched output hashes to the recorded new
hash; (2) the seam scenario on a probe shell with a copy of the store: EmuTOS 1.4 UK mono runs the patched
image past the C1 panic to `SPECTRUM.PRG`'s window; (3) the record's before/after (the panic screen, the
window).

## 7. Open questions for the owner

- **Q1 — where the patch table lives and who applies it:** (a) an offline script and an uploaded patched
  copy (recommended), (b) the host applying it at upload/insert with a page badge, or (c) no patches —
  use the other OS where it runs.
- **Q2 — how a patched image is listed:** under its own name with the parent hash beside it and the
  original entry untouched (recommended), or replacing the original in the selector.
- **Q3 — when a title works under TOS 1.62, is that the answer or is a patch preferred?** (Recommendation:
  both; the register carries the cross-OS status and the choice stays visible.)
- **Q4 — may a patch ever touch an OS image** (the EmuTOS ROM, a TOS 1.62 dump)? Recommendation: no — the
  project's premise is that the images answer for themselves; C2 is a machine/OS-boot search, not a ROM
  patch.

## 8. What to measure next, in order

1. **C2** — what is at `$00171A` in TOS 1.62, what jumps there, and why the same signature appears at boot
   and on a launch (#687 owns; the register takes its answer).
2. **C1** — the post-chain behaviour under TOS 1.62 (the basepage, what `$01E2CA`/`$01E3FC` feed, the
   `$6100`/`$8606` scan's target), then P1's exact bytes and file offset.
3. **C3** — the writer of the 1st Word Plus line tail (#686 owns).
4. **Every further title from the sitting** — same dossier: the guest's code, both OSes' answers at the
   same step, the parity of the fault, the patch candidate.

## 9. Instruments and reading list

- **Probe shell (the sitting's recipe):** a Release `TheST.Host` on another port with a copy of the store
  and `--tos-dir /opt/data/cache/tos162-owner`; the seam client in
  `/opt/data/cache/the-st-wordplus-sitting/seam-client.py` (env `SEAM_PORT`, `SEAM_TOKEN`); `monitor mono`,
  `boot-image tos162-uk` or `emutos-uk`, `power off` / `disk-insert 0:<handle>` / `power on`; the desktop
  is driven by `pointer` posts (mono at zoom 1: one count = 1 host px in x, 1.108 in y, `screen-geometry`);
  `pause` then `debug-disasm <addr>:<n>` (a command, needs the host pause), `debug-mem <addr>:<len>` (a
  projection whose argument field is `arg`), `debug-cpu`, `debug-state`, `debug-break mem:<addr>|pc:<addr>`
  and `debug-poke <addr>:<hex>` (both need pause or a condition).
- **The images' own material:** `roms/emutos-1.4/etos256*.sym` (`_kbdvecs`, `_ascii_out`, `_keytbl`),
  `roms/emutos-1.4/etos256uk.src`, `roms/tos-1.62-anchors.json`, `roms/tos-hashes.json`, the ROM header read
  at `$E00000`; `research/keyboard-layouts.json` + `.md` §5, §8; `design/validation.md` §3.1;
  `design/emulator-limitations.md`; `docs/adr/0010-tos-image-provisioning.md`.
- **Tickets:** #693 (C1), #687 (C2), #686 (C3), #685 (the seam Shift, not an OS difference), #412 (the
  sitting), #695 (this document).

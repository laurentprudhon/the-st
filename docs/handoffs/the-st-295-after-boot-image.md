# #295 — the page chooses its operating system: the record

**Session** 2026-12-13, `/opt/data/the-st-wt/295-boot-image` (branch `295-boot-image`), base
`1339fb8` (the tip #294 merged into). **Verdict: met.** The bar has a second start-up input beside the
tube's — four images, EmuTOS and TOS 1.62 in two languages each — live only while the machine is off,
and the witness that matters is not the label: after `boot-image` and `power on` the machine's ROM
holds the chosen file byte for byte, and the page draws a different desktop for each.

The ticket is `#295`; the gate it sits on is `#294`'s (`scripts/tos162-check.sh`, merged as `1339fb8`).

## What landed, by slice

| commit | what it is |
|---|---|
| `7c77487` | **the Emulator**: `TosImage` moves in from the harness (one verifier for the gate and the shell), the catalogue `BootImages.cs`, the `images` projection, `boot-image` in the command set |
| `99aa7fa` | **the shell**: `--tos-dir`, the four entries it offers, and the bar's own line that names them |
| `4e1a96b` | **the page**: `#boot-image` beside `#monitor`, the same disabled-while-on rule |
| `6a9d3ae` | **the row**: `check-boot-image` — the list, the three refusals, the bytes in the ROM |
| `df8c752` | **docs**: `design/host-layer.md` §2 and §8, `design/validation.md`'s note |

## The shape

- **`images`** is a seventh projection: `{current, images[{id, os, version, language, available, reason}]}`.
  `current` is the id the next `power on` boots, so a page that reloads shows the machine's image rather
  than the first in the list.
- **`boot-image <id>`** is the tube's rule one word further: refused while the machine is on
  (*"a start-up input — chosen while the machine is off"*), refused by name for an id the catalogue does
  not carry, refused with its reason for a file the shell could not vouch for — three mistakes, three
  sentences. `reset` is not this verb: a warm reset stays on the bytes the machine booted.
- **An entry the shell cannot vouch for is listed, never dropped.** No `--tos-dir`, a TOS dump the
  accept-list refuses, an EmuTOS file whose hash disagrees with its manifest: each is an entry with
  `available: false` and the sentence, `disabled` in the page with that sentence in its `title`. The
  owner's question is "why can I not pick TOS", and a missing option answers it with silence.
- **One verifier.** `TosImage` left the harness for `TheST.Emulator/Media`; the gate's `boot --tos` and
  the shell's catalogue call the same `TryLoad`. Its `TryLoad` gained a sentence for a missing
  accept-list instead of an exception, because a shell started from another directory has none.

## The witnesses

| witness | reading |
|---|---|
| the bar, machine on | `#boot-image` **disabled**, `current` = `emutos-uk`, status bar `EmuTOS 1.4 · English (UK)` |
| the bar, machine off | **enabled**; choosing `tos162-fr` posts `{"type":"command","name":"boot-image","arg":"tos162-fr"}` and the bar reads `TOS 1.62 · France` |
| `power on` on that choice | the canvas holds **TOS 1.62's French GEM desktop** — `#00FF00` 226 020, `#FFFFFF` 182 728, `#000000` 8 252 of 750 × 556, 7 662 791 instructions, `cpu running` |
| back to `emutos-uk` | the canvas holds **EmuTOS's desktop** — `#FFFFFF` 298 128, `#00FF00` 110 808, `#000000` 8 064, the census `#235` recorded |
| `check-boot-image` | **PASS**, 23 assertions with `--tos-dir`: the four entries, the three refusals, and *"the machine's ROM holds the French file — every byte of it — 262,144 bytes identical"*, *"not the UK image it was started with — differs at $E00016"*, *"a warm reset keeps it"*, then TOS's *"$602E0162 at the ROM's first word, every byte of the file"* |
| without `--tos-dir` | **PASS**, 21 assertions, the TOS half a documented skip |

Two desktops, two colour censuses, one selector — that pair is what says the page is not drawing a
label.

## The trap that cost the row two rewrites

**`Machine.PeekByte` reads RAM only** (`Machine.cs:191`: `Ram.MachineBytes[address & 0xFFFFF]`). At
`$E00000` it answers the boot's own shadow — measured `602e0206 00e00030 00e00664…` where the file has
`…00000000 0084c4` — and zeroes from `$E04000` up. A row written against it grades a memory the
selector never touched, and it *nearly* passes: the first four bytes of both EmuTOS images are identical
(`602e0206`), and so are TOS's (`602e0162`), so a four-byte peek looks like proof.

The witness is `Machine.Rom` — what `PowerOn` loaded — and it compares **all 262 144 bytes**. The
EmuTOS pair differs first at `$E00016`, which is also why the row computes its comparison region from
the two files instead of writing an offset down.

## Beside the ticket

- **The four images are not alike, and the catalogue says so once.** EmuTOS's pair is verified against
  its packaging's manifest (the manifest sits in `roms/`, its images one level down in
  `roms/emutos-1.4/` — `Locate` looks in both); TOS's pair against the accept-list over `--tos-dir`,
  where the accept-list's entry name decides which language a file is, not its file name.
- **`--image` still wins the machine's first boot.** The catalogue's `current` follows it when it is one
  of the four; a shell started on something else prints `the boot image is not one of the four the
  page's selector offers` rather than pretending.
- **The selector is the shell's; the machine is untouched.** No file under `src/TheST.Machine` moved, and
  the boot's blessed pair is the tip's (`2eb7e7e2… / 5c84df90…`, desktop 789).
- **A second `MachineHost` in a row costs a boot.** `check-boot-image` powers one machine twice (once per
  language pair) and reads no desktop, so it runs in seconds — the desktop frames stay
  `scripts/tos162-check.sh`'s.

## Traps that were real

1. **`PeekByte` is RAM.** The ROM's own store is `Machine.Rom`; a peek at `$E00000` is a shadow that
   matches the file's first bytes and nothing else.
2. **The manifest is not beside its images.** `roms/emutos-1.4-manifest.json` sits one directory above
   `roms/emutos-1.4/`, so `Path.Combine(manifestDirectory, file)` names a file that is not there.
3. **Two images of one build start with the same sixteen bytes.** A witness must pick a region where
   they differ — computed, not remembered.
4. **`git add <deleted path>` fails the whole slice.** After a `git mv`, staging the old path aborts the
   commit and the remaining slices land first, out of order; stage by directory and rebuild the history
   with `reset --soft` when it happens.

## The bar

`scripts/validate.sh` with `TOS162_DIR` set: **PASS**, stamp `runs/20261213T135855Z`, 1 680 `ok` rows and 0 `FAIL`; `boot-image` green (23 assertions), the TOS 1.62 row green, G8 **6.70 ms** of the 7.00 budget (6.29 on the desktop, 37 641.0 pops a frame, 2.49 a bus cycle). `scripts/check-layers.sh` PASS.
`check-boot-image` PASS (23 assertions). `check-seam` PASS. The boot's pair unmoved.

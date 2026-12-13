# #294 — TOS 1.62 boots under the gate: the record

**Session** 2026-12-13, `/opt/data/the-st-wt/292-tos162` (branch `292-tos162-boot`), base
`e6333c9` (`main` that morning), reference host the laptop (12th Gen Intel i7-12700H × 20).
**Verdict: met.** TOS 1.62 — the operating system the STE actually shipped with — boots to its own
GEM desktop under the campaign's instrument, in both languages, deterministically; the refusals
ADR 0010 §4.2 wrote on 2026-11-07 are now executed by code; and EmuTOS's fold did not move.

The ticket that carried it is `#294`; the page's OS selector is `#295`, filed the same session.

## What landed, by slice

| commit | what it is | what moved |
|---|---|---|
| `31e2930` | **the machine**: an MFP data-register write loads a stopped timer's counter at once (`Chips/TimersAndEvents.cs`, `LoadStoppedCounter`) | TOS 1.62 goes from "never leaves `$E038D6`" to a desktop at frame 759. EmuTOS's fold unmoved |
| `7612211` | **the harness**: `TosImage` (the accept-list's first reader), `boot --tos`, `roms/tos-1.62-anchors.json` | no reading changes; four refusal sentences that had never been executed |
| `71f1e73` | **the gate**: `scripts/tos162-check.sh`, the `TOS162_DIR` row in `validate.sh`, `design/validation.md` §3.1, the ADR amendment, `roms/README.md` | the TOS rows' first blessed constants |
| `3fa7e9d` | **the harness again**: `TosImage` is a class and its hash is `Sha256` | the Release row went from 2 `Digest` strings to 0 |
| `ecb5d2e` | **bless(#294)**: `scu-scripted.trace.gz`, `mfp-scripted.trace.gz`, `boot-mfp-wakes.txt` | the corrected device answer, in the two traces that record one; wakes identical |
| `79a43b6` | **docs**: the anchors count is seven in the three places that carry it | nothing measured |

## The finding that was the ticket

The first boot of the UK image hung: 3 million MFP register writes, `tcdcr 00`, `tcdr 00`,
`pc $E038D6`, no desktop at 1 400 frames. The address is `settim1` (`bios/chardev.S:879`,
`th-otto/tos1x` `7c6680d`):

```
settim1:
        move.b    d2,0(a0,d3.w)      ; write the timer's data register
        cmp.b     0(a0,d3.w),d2      ; read it back
        bne.s     settim1            ; spin while they differ
```

The model answered the **stale counter**, because the datasheet's "a data write is *armed*, not
applied" rule had been applied to a **stopped** timer: with no prescaler there is no roll-over to
re-load the register at, so the write reaches the counter at once. Four conditions, one per timer
(`TACR == 0`, `TBCR == 0`, `TCDCR & 0x70 == 0`, `TCDCR & 0x07 == 0` — Hatari's own `mfp.c`) and the
boot proceeds.

**This is the bug a second OS exists to find.** No EmuTOS row could have caught it: EmuTOS never
writes-then-reads a stopped timer's data register, while TOS 1.62's BIOS does it on its first timer
setup and spins for ever when the answer is wrong.

## The witnesses

| witness | before | after |
|---|---|---|
| TOS 1.62 UK boot | no desktop by frame 1 400, `pc $E038D6` | desktop **759**, paint 835, G5 green, G6 green |
| TOS 1.62 FR boot (262 145-byte dump, trimmed) | not runnable (no reader for the accept-list) | desktop **759**, paint 837, G5 green, G6 green |
| G1, G2 on that boot | — | identical pair, identical desktop frame, `--inject` identical |
| EmuTOS colour boot, `--frames 1400` | `a92b5f47… / 53ce4ce5…`, desktop 789, 37 648.3 pops | **unmoved** |
| the refuse rows | the accept-list had no reader at all | unknown hash / NTSC / bad tail / short file each refused with its own sentence; the FR dump accepted with the trim printed |
| `check-scu-trace`, `check-mfp-trace` | PASS on the parent `e6333c9` | the two scripted traces and the boot's wake chain moved; re-blessed (`ecb5d2e`) |
| `scripts/validate.sh` | PASS, no TOS row | PASS with the TOS row green, run with `TOS162_DIR` set |

The sharpest proof is the first two rows: one address, resolved through the ROM's own source, turned
a boot that never happened into a desktop in both languages — and the EmuTOS row beside it is what
makes it a fix and not a regression.

The **second** sharpest is the re-bless's own number: `boot-mfp-wakes` reads **125,755 → 125,755**.
A corrected device answer wakes the part exactly as often as before and answers differently — which
is why EmuTOS owes no fold bless while two traces moved, and why the parent's green run of both
checks is the sentence that the movement is this landing's alone.

**The mono tube is reported, not gated.** TOS 1.62 reaches a desktop there too — frame 762, paint 833,
`_thedesk 00012468`, 45 of 138 sampled frames inside the desktop's text, `stuck_frames 0` — and G5
and G6 are red on it exactly as they are on EmuTOS's own mono boot on every tree: both rows grade a
boot against the **colour** catalogue, and the SM124's raster is not the colour tube's (`_frclock`
advanced 197 over 138 frames; `design/validation.md`'s L1 row carries the 1.4269 harness frames a
VBL the SM124 runs at). The script quotes the mono reading in its comment and gates nothing on it.

## Beside the ticket

- **`_gl_apid` is 0 on TOS by construction**, and G6's application clause was written for EmuTOS.
  Measured `_gl_apid 00000000` beside `_thedesk 00012468`, `_gl_newdesk 000182f4`: TOS's desktop is
  the AES's own application inside the ROM, not a client the AES started. The TOS row's witness is
  the desktop's own object tree, and the harness prints which clause it used. *In this branch.*
- **A record type reds the Release row twice.** `TosImage` as a `record` put `", Digest = "` in the
  DLL (PrintMembers' generated literals) and `get_Digest` in its metadata; ADR 0008 §6's row greps
  for the word and counted 2. A class plus a property named for what it holds (`Sha256`) takes it to
  0. *Fixed in `3fa7e9d`.*
- **A typed TOS boot (G9) is not in it.** `research/keyboard-layouts.json` carries EmuTOS's images;
  a TOS row must read TOS 1.62's own character→position tables, and `boot --type --tos` refuses by
  name rather than measure a borrowed table. *Carried by `#295`'s own scope note; the table is the
  next instrument ticket if typing is wanted on TOS.*
- **The trim rule had never been executed either.** The gate runs the real 262 145-byte French file,
  so rule 3 is graded by the artefact rather than described. *In this branch.*

## Traps that were real

1. **The datasheet's arming rule has a stopped-timer exception, and TOS's own BIOS is the proof.**
   A write-read-compare loop in shipped firmware is evidence about the silicon, not a curiosity.
2. **`--frames 1` exits 2, not 0.** `boot` returns 2 for "no desktop reached", which is what an
   identity check *is*; reading the exit code alone makes a verified image look refused and a refused
   one look booted.
3. **Editing a bash script while it runs corrupts that run.** Bash reads a script incrementally: two
   `ok` rows printed twice and the file died at a `fi` that was no longer where the parser expected
   it. Both runs that hit it were void, and the stamp quoted below is from a run during which
   nothing was edited.
4. **A `record` leaks its property names into the Release build** (see beside the ticket).
5. **G8 read 7.78 ms in the gate and 6.71–6.76 ms alone.** The gate run shared the box with three of
   this session's own Debug boots; on a quiet host the interleaved series is child 6.76 / 6.71 / 6.71
   against parent 6.75 / 6.83 / 6.67, `pops_per_frame` 37 648.3 on every run of both trees. The
   gate's number was the host's.

## The bar as it stands

`scripts/tos162-check.sh /opt/data/cache/tos162-owner` — **PASS**, stamp
`runs/20261213T100208Z/tos162`:

| row | desktop | paint | pops/frame | digest |
|---|---|---|---|---|
| uk | 759 | 835 | 45 609.1 | `4a4da417…` |
| fr | 759 | 837 | 45 607.3 | `560e8ba5…` |
| uk-again (G1) | 759 | 835 | 45 609.1 | `4a4da417…` |
| uk-inject (G2) | 759 | 835 | 45 609.1 | `4a4da417…` |
| emutos (colour) | 789 | 1 030 | 37 648.3 | `a92b5f47…` |

The four TOS constants are the rows' **first** blessing, at `--frames 1400` on this tree; they are the
script's, so a re-bless edits four lines and nothing else. The two systems' desktops are at different
frames (789 against 759) and that is the point of keeping two pairs.

`scripts/validate.sh` — **PASS**, stamp `runs/20261213T105022Z`, 1 625 `ok` rows and 0 `FAIL`, run with
`TOS162_DIR=/opt/data/cache/tos162-owner` so the TOS row is **green rather than skipped**; its G8 row
read **6.50 ms** of the 7.00 budget (6.04 on the desktop, 37 648.3 pops a frame, 2.49 a bus cycle).

G8 measured separately, three interleaved pairs on a quiet host: **child 6.76 / 6.71 / 6.71 ms**,
parent 6.75 / 6.83 / 6.67 ms, `pops_per_frame` 37 648.3 on all six runs. `scripts/check-layers.sh` —
PASS (16 rows). Debug and Release both build; the Release assemblies carry no `Digest` symbol.

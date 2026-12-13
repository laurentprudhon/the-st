# #294 — TOS 1.62 boots under the gate: the record

**Session** 2026-12-13, `/opt/data/the-st-wt/292-tos162` (branch `292-tos162-boot`), base
`e6333c9`, merged with `23ed1ac` (`origin/main` after #287/#290/#291/#266–#269 landed mid-session),
reference host the laptop (12th Gen Intel i7-12700H × 20). **Verdict: met.** TOS 1.62 — the
operating system the STE actually shipped with — boots to its own GEM desktop under the campaign's
instrument, in both languages, deterministically; the refusals ADR 0010 §4.2 wrote on 2026-11-07 are
now executed by code; and two machine defects it found on the way — one of them a regression a sibling
landed in this same window — are fixed and graded.

The ticket is `#294`; the page's OS selector is `#295`, filed the same session.

## What landed, by slice

| commit | what it is | what moved |
|---|---|---|
| `31e2930` | **the machine**: an MFP data-register write loads a stopped timer's counter at once (`Chips/TimersAndEvents.cs`) | TOS 1.62 goes from "never leaves `$E038D6`" to a desktop at frame 759. EmuTOS's fold unmoved |
| `7612211` | **the harness**: `TosImage` (the accept-list's first reader), `boot --tos`, `roms/tos-1.62-anchors.json` | no reading changes; four refusal sentences that had never been executed |
| `71f1e73` | **the gate**: `scripts/tos162-check.sh`, the `TOS162_DIR` row in `validate.sh`, `design/validation.md` §3.1, the ADR amendment, `roms/README.md` | the TOS rows' first blessed constants |
| `3fa7e9d` | **the harness again**: `TosImage` is a class and its hash is `Sha256` | the Release row went from 2 `Digest` strings to 0 |
| `ecb5d2e` | **bless(#294)** on the base: `scu-scripted.trace.gz`, `mfp-scripted.trace.gz`, `boot-mfp-wakes.txt` | the corrected timer answer in the two traces that record device answers; wakes identical |
| `79a43b6`, `5dfa06e` | **docs**: the anchors count is seven in three places; the after-record | nothing measured |
| `44f9fea` | **the merge** of `origin/main` — where a sibling's landing moved the fold *and* stopped TOS booting | every reading this ticket had blessed on its base |
| `de3a100` | **the machine again**: `$FF8900`'s word is SCNTL, and the hole rule no longer swallows a register's own span; `check-ste-identity`'s `$FF8900` hole becomes a positive row | TOS 1.62 boots again; EmuTOS's fold stays `bless(#291)`'s |
| `03fe1a7` | **re-cut(#294)**: the TOS pair on the merged tip, and `boot-mfp-wakes.txt` | the readings, not the machine |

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

## The second finding, and the merge that cost the session

`origin/main` landed #287/#290/#291/#266–#269 while this branch was in flight. The merge was textual
and the tree was not: **TOS 1.62 stopped booting.**

```
R ff8900 size 1 pc e002f6      the first fault, in bios/startup.S:536's `clr.w $FF8900`
…                              exception storm
HALT at frame 277, nvbls 1056, 2 314 exceptions
```

#291 had made every read in `$FF8900–$FF89FF` that reached its new hole rule a bus error — and
`clr.w $FF8900` is a **read-modify-write** on the 68000, so the STE's own BIOS reads SCNTL before it
clears it. `AccessSoundChannel` switches on the ten *byte* addresses (`$FF8901`, `$FF8903`, …), so a
**word** access at an even base matched no case and fell into the hole.

The fix is two conditions and one row:

- `$FF8900` is a case of its own beside `$FF8901` — the same SCNTL byte register, reached as the word
  the 68000 reads (`de3a100`);
- the hole rule exempts an access whose own bytes lie inside a register's span, so a word read there
  answers while a single byte of a gap still faults — and `$FF8941`, #291's Falcon probe, still faults;
- `check-ste-identity` graded `$FF8900` as a hole ("its low half is SCNTL, its high half is nothing").
  A shipped STE OS that bus-errors before its desktop is not a thing that exists, so that assertion
  became a positive row and the hole list starts at `$FF8902` (17 holes, 17 faults). The row's intent
  is unchanged; what moved is its claim about one address.

## The witnesses

| witness | before | after |
|---|---|---|
| TOS 1.62 UK boot | no desktop by frame 1 400, `pc $E038D6` | desktop **759**, paint 835, G5 green, G6 green |
| TOS 1.62 FR boot (262 145-byte dump, trimmed) | not runnable (no reader for the accept-list) | desktop **759**, paint 837, G5 green, G6 green |
| TOS boot on the merged tip, before `de3a100` | `HALT` at frame 277, 2 314 exceptions | desktop **759** again |
| G1, G2 on that boot | — | identical pair, identical desktop frame, `--inject` identical |
| EmuTOS colour boot, `--frames 1400` | `2eb7e7e2… / 5c84df90…` (the tip's own) | **unmoved** by this ticket's fixes |
| the refuse rows | the accept-list had no reader at all | unknown hash / NTSC / bad tail / short file each refused with its own sentence; the FR dump accepted with the trim printed |
| `check-ste-identity` | PASS on the tip | PASS, one more row, holes starting at `$FF8902` |
| `check-scu-trace`, `check-mfp-trace` | PASS on the parent `e6333c9` | `boot-mfp-wakes` re-blessed twice (wakes **125 755 → 125 755**, then **125 783 → 125 783**); the two scripted traces re-blessed once, then unmoved |

The sharpest proof is the first two rows: one address, resolved through the ROM's own source, turned
a boot that never happened into a desktop in both languages. The **second** sharpest is the
`HALT`-then-desktop pair: a gate nobody had ever run on this machine's own OS found a regression in
what we had just landed, in the first boot after the merge.

**The mono tube is reported, not gated.** TOS 1.62 reaches a desktop there too — frame 762, paint 833,
`_thedesk 00012468`, 45 of 138 sampled frames inside the desktop's text, `stuck_frames 0` — and G5
and G6 are red on it exactly as they are on EmuTOS's own mono boot on every tree: both rows grade a
boot against the **colour** catalogue (`_frclock` advanced 197 over 138 frames;
`design/validation.md`'s L1 row carries the 1.4269 harness frames a VBL the SM124 runs at). The script
quotes the mono reading in its comment and gates nothing on it.

## Beside the ticket

- **`_gl_apid` is 0 on TOS by construction.** Measured `_gl_apid 00000000` beside `_thedesk 00012468`,
  `_gl_newdesk 000182f4`: TOS's desktop is the AES's own application inside the ROM, not a client the
  AES started. G6's application clause on TOS is the desktop's own object tree, and the harness prints
  which clause it used. *In this branch.*
- **A record type reds the Release row twice.** `TosImage` as a `record` put `", Digest = "` in the DLL
  (PrintMembers' generated literals) and `get_Digest` in its metadata; ADR 0008 §6's row greps for the
  word and counted 2. A class plus a property named for what it holds takes it to 0. *`3fa7e9d`.*
- **The STE identity landing's `$FF8900` claim was wrong** — see above. *Fixed in `de3a100`, commented
  on #291.*
- **A typed TOS boot (G9) is not in it.** `research/keyboard-layouts.json` carries EmuTOS's images; a
  TOS row must read TOS 1.62's own character→position tables, and `boot --type --tos` refuses by name
  rather than measure a borrowed table. *Carried by `#295`'s scope note.*
- **The trim rule had never been executed either.** The gate runs the real 262 145-byte French file,
  so rule 3 is graded by the artefact. *In this branch.*

## Traps that were real

1. **The datasheet's arming rule has a stopped-timer exception, and TOS's own BIOS is the proof.**
2. **`--frames 1` exits 2, not 0.** `boot` returns 2 for "no desktop reached", which is what an
   identity check *is*; grading the exit code alone makes a verified image look refused.
3. **Editing a bash script while it runs corrupts that run.** Bash reads a script incrementally: two
   `ok` rows printed twice and the file died at a `fi` that no longer was where the parser expected it.
   Both runs that hit it were void.
4. **A `record` leaks its property names into the Release build.**
5. **`clr.w` is a read.** A model that faults every read of a window breaks an OS that clears a word in
   that window — and no amount of "unused addresses fault" reasoning survives the shipped OS.
6. **A merge can be textual and still move the machine.** The inbound fold (`2eb7e7e2…`) and a dead TOS
   boot came in one `git merge` that reported no conflict outside one golden.
7. **G8 read 7.78 ms in the first gate run and 6.71–6.76 ms alone**, with `pops_per_frame` 37 648.3 on
   every run of both trees: that gate run shared the box with three of this session's own Debug boots.

## The bar as it stands

`scripts/tos162-check.sh /opt/data/cache/tos162-owner`, on the merged tree:

| row | desktop | paint | pops/frame | digest |
|---|---|---|---|---|
| uk | 759 | 835 | 45 609.1 | `51808e68…` |
| fr | 759 | 837 | 45 607.3 | `2c16822c…` |
| emutos (colour) | 789 | 1 030 | 37 641.0 | `2eb7e7e2…` (the tip's own) |

G1 and G2 on the UK boot: identical pairs and desktop frames. `scripts/validate.sh` with `TOS162_DIR`
set: **PASS**, stamp `runs/20261213T114212Z`, 1 657 `ok` rows and 0 `FAIL`, TOS row green; its G8 row
read **6.43 ms** of the 7.00 budget (5.94 on the desktop, 37 641.0 pops a frame, 2.49 a bus cycle). `scripts/check-layers.sh` PASS. `check-ste-identity`, `check-scu-trace` and
`check-mfp-trace` PASS. Debug and Release both build; the Release assemblies carry no `Digest` symbol.

The four TOS constants are the rows' blessing on the merged tip — the base's ones (`4a4da417…` /
`560e8ba5…`) retired with the merge, which is what a sibling's machine landing does to every record a
boot makes. They are the script's, so a re-bless edits four lines and nothing else.

# #119 after Part 6B: TOS is written, and the counts came from the image

Written 2026-12-01 UTC, after the documentation session that landed Part 6B. The tree the gate was green at is
`f37a712`; this file lands in the commit after it. Every number below was read from the tree at that sha.

## 0. Where the tree is — landed on `main`

```bash
cd /opt/data/the-st                        # shared checkout; fast-forwarded, clean
git log --oneline -5                       # f37a712, 97b6b93, 62b4601, af82a22, 067e539
cd /opt/data/the-st-wt/part6b              # this session's worktree, branch `part6b`
git rev-parse HEAD origin/main             # f37a712 / f37a712
```

| commit | what |
|---|---|
| `1a1a781` | EmuTOS 1.4's source unpacked at `roms/emutos-1.4/src/`, `roms/emutos` out of the checker's `EXTERNAL`, 6.1 §6 re-pointed |
| `24e24d6` | 6.4, 6.5, 6.6 and their two figures (the band bar and the `Fread` chain) |
| `067e539` | 6.7, 6.8, 6.9, 6.10, three figures, the register row **M9**, 4.7's copy and 6.3 §1's pointer |
| `0a07a45` | the EmuTOS base and the **1040 STE rule** in the repo's skills, and `references/tos1x-tree.md` added there |
| `f37a712` | the second reads: the counts re-read from the image, twenty-odd repairs, seven audits in `book/.audit/part-6/` |

**Gate, green on the tree as landed:** `48/48 files pass (236 external citations listed, not resolved)`, six fixtures
failing as they should, appendices A/B/D current. **Part 6 is complete**: 6.1–6.3 from #118, 6.4–6.10 from #119 — 44
chapters and four appendices in all.

## 1. What exists now, and what each thing owns

| file | lines | owns |
|---|---|---|
| `book/part-6/6.4-bios.md` | 151 | the twelve trap-13 slots; the 32-long device block and the MIDI/keyboard swap; the three indirect doors and the boot that closes them; `Getmpb`/`Setexc`/`Tickcal`/`Drvmap`/`Kbshift` |
| `6.5-xbios.md` | 234 | **65 slots, 41 live**, holes at 1, 40 and 42–63; the base registers being the registers; the palette's two latencies; the link and the MFP's channels; the PSG's ports; the disk calls; `Blitmode` at 64; the figure |
| `6.6-gemdos.md` | 215 | `_enter`'s save into the basepage; the 88-entry table, its signed bound and the `$20` interception; the console redirect; handle/OFD and the DTA; the pool; `Pexec`; the descent to `Rwabs`; the figure |
| `6.7-vdi.md` | 152 | the two opcode ranges (39 + 32) and the status words cleared outside them; the two open calls and the 45 + 12 answer; the A-line's sixteen; the two primitive lists and the machine-wide blit word |
| `6.8-aes-and-the-desktop.md` | 157 | the door's six longwords; 70 opcodes in eleven groups; the global array; the resources as one ROM blob; the desktop called by the shell; `evnt_multi`'s flags and returns |
| `6.9-interrupts-and-timers.md` | 182 | three clocks; the eight-entry blank queue; **four expiries a frame, one serviced**; the MFP's `4 × channel + $100`; a keypress's path; K1/K3/K4; the figure |
| `6.10-where-tos-meets-the-hardware.md` | 125 | **244 services in nineteen rows**, every slot once, and the reverse table from the machine's chapters |

**The part's arithmetic, which everything else now agrees with:** 12 BIOS + **41** XBIOS + **50** GEMDOS + 71 VDI + 70
AES = **244**. Read from `roms/tos162uk.img` at the tables' addresses (`$E009D8` for the XBIOS count word, `$E2A5DA` for
GEMDOS's `funcs`, six bytes an entry). The map has `_dmaread` and `_xmxalloc`; the *table* points at neither in this
build.

## 2. The rulings that now decide arguments

1. **EmuTOS's base is `roms/emutos-1.4/src/…:line`**, and it resolves: `roms/emutos` was removed from the checker's
   `EXTERNAL` tuple when the archive was unpacked. TOS 1.62 stays bare (`bios/startup.S:1471`) and the sources line
   names `7c6680d`. The two trees share directory names, so a bare EmuTOS path is a defect.
2. **Every EmuTOS cell prints the arm a 1040 STE takes.** 1.4 ships one Atari image that detects the model at boot
   (`bios/machine.c`, `has_blitter`), with the STE's arms behind `CONF_WITH_STE_SHIFTER` and `CONF_WITH_BLITTER`; a TT
   or Falcon path printed as this machine's is Part 6's fatal error in a new form. Both skills carry the rule.
3. **The image is the witness for a slot count.** Not the source's `dc.l` lines (an `#if`/`#else` pair is one slot) and
   not the map's symbols (a routine can exist unreferenced). This one rule would have saved the session's largest error.
4. **The reset fetch is register row M9**, a `read`, in `design/emulator-limitations.md` §5, with 4.7 §5 carrying it and
   6.3 §1 and 6.10 §5 pointing at it. The open count stayed 32; the `read` count moved 6 → 7.
5. **The keypress split is (a)**: 6.9 owns matrix → ACIA → MFP → `_ikbdsys` → `ikbdiorec` → `Bconin`; 6.8 owns
   `ikbdiorec` → `evnt_multi` → the object tree.

## 3. What is left, in order

1. **`#106`'s host-input ADR** — the last thing between this phase and its sweep. 1.5 §4 and 4.x describe the model's
   input; the ADR is what a chapter may then cite.
2. **`#117` — the phase's verification sweep.** Its comment now carries this ticket's resolution and the "do not redo"
   paragraph: the slot counts (65/41, 88/50, 39+32, 70, 244), the trap interface, the boot order, and the chip
   descriptions are all settled elsewhere. The sweep's own deliverables are the redirect sweep, the register's
   completeness and the `unknown`s resolved to rows.
3. **One reading behind M9** — does the STE present the ROM at `$0` and `$4` for the reset fetch? Hatari's reset path
   against the hardware notes, or U400's sheet. A `read`, not a ticket.
4. **The two skills still diverge** (profile 626 lines, repo copy 487 before this session's additions). They were edited
   on both sides with the same two rules; the union merge is still owed, and `diff -r` plus the token-count test in
   `the-st-research-studies` is the procedure.

## 4. The traps this session added to the method

- **A source line is not a slot.** `bios/startup.S`'s XBIOS table has 66 `dc.l` lines and 65 entries: one pair sits in
  `#if TP_64`/`#else`. Read the image's count word, or the table's own computed first word, and never count lines.
- **A symbol in the map is not a live entry.** `_dmaread` and `_xmxalloc` exist and their tables do not point at them.
  The image's word at the slot decides.
- **A fence's text is printed literally.** Backticks and asterisks in a `blocks` fence's `detail` ship as characters;
  write the stage names plain. (6.6's chain had three of them.)
- **`draw-timing.py`'s `clocks` are four phases.** `step_ns` is a phase, so a 20 ms frame at 1.25 ms a clock is 16
  clocks × 312 500 ns; setting `step_ns` to the clock width draws a figure four times too long.
- **`draw-blocks.py`'s `bands` reader used to hard-code its title.** It now takes a `figure` fence (`title`, `ruler`), so
  a band chart of something other than the address space says so; the address-space default is unchanged.
- **A `row` column holding register ids trips the register-copy check.** 6.9's three open rows are a selection, not the
  copy: the column is `id`, and 4.7 remains the one place the copy lives.
- **`pw[0]` in prose fails `citations`** — any bracketed digit is read as an id. Write "the first word of the parameter
  block".
- **A backticked path to a chapter that does not exist yet fails `paths`.** During construction, refer forward by number
  ("6.9 §5"), not by path.

## 5. Commands

```bash
cd /opt/data/the-st-wt/part6b
python3 scripts/generate-book-manifest.py && python3 book/tools/render-appendices.py
scripts/verify-book.sh                     # 48/48 + six fixtures
python3 book/tools/draw-blocks.py book/part-6/6.5-xbios.md     # the band bar
python3 book/tools/draw-blocks.py book/part-6/6.6-gemdos.md    # the chain
python3 book/tools/draw-timing.py book/part-6/6.9-interrupts-and-timers.md
```

A fresh worktree still has no `research/vendor/m68000/`: copy it from the shared tree and `sha256sum -c SHA256SUMS`
before reading a red 5.3 as a defect.

## 6. First three moves for the next session

1. Read this file, #106's body and the plan comments on #118 and #119 — the `As written` block on #119 lists the six
   claims the evidence moved, and the next chapter quotes them.
2. Read `book/part-1/1.5` §4, `book/part-4/4.4` §5 and the ADR index; the host-input ADR is a decision record, so it is
   written before anything that describes input.
3. Post the ADR as one comment on #106 with its options and their consequences, and wait.

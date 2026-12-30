# #693 — after: Spectrum 512 under EmuTOS 1.4 — the `Kbdvbase`→`vkbderr` chain, measured; the app then waits on a Timer D interrupt the model does not raise

> **Record, 2026-12-29** (host wslc). Ticket `laurentprudhon/the-st#693` (M1 sitting #412, the owner's
> second title). Probes: `TheST.Host` Release from worktree `693-spectrum-kbdvbase` on `origin/main`
> `82a5b19c` (EmuTOS 1.4 UK `etos256uk.img`; TOS 1.62 UK `/opt/data/cache/tos162-owner/tos162uk.rom`;
> monitor mono; the disk `1a6a7c18938e6678.st` on store copies) — port 8187 for the unpatched image, port
> 8188 for the patched copy `store-p1` (`caefdd35388a7993`, sha256 `caefdd35388a7993fab932fe759a639fef7721eeb434996f29b255244fb926aa`).
> Scratch: `/opt/data/cache/scratch-693/` (`spec/disasm.txt`, `spec/SPECTRUM.PRG`, `patch-p1.py`,
> `spec-p1.st`, `probe.py` and the ad-hoc probe scripts, logs, screenshots) and
> `design/os-incompatibilities.md` (the C1 dossier, §3.3 rewritten here).
>
> **Verdict: C1 answered and closed — an EmuTOS 1.4 compatibility limit, not a machine defect.** The
> app's `Kbdvbase`→`vkbderr` word arithmetic lands odd in EmuTOS's `just_rts` where TOS 1.62 gives the
> `bcs.w` target `$E03E24`; the app then scans the ROM for TOS's floppy-VBL routine (`$E01528`) and never
> finds it in EmuTOS. The P1 media patch (skip the chain, point `$BEFA` at EmuTOS's `_flopvbl`, call
> EmuTOS's `_kbd_int`) clears the panic and the scan, but the app stops in its own startup wait for an
> MFP Timer D callback — and the-st's Timer D is arithmetic only by the owner's Q1 ruling
> (`design/timers-and-events.md` §2/§5; new row **M10** in `design/emulator-limitations.md`). So no media
> patch is stored; the zero-patch route is TOS 1.62 (P3). Merged as `51ac9101` (PR #727; first parent `1c89dd58`, second `62381b15`; merged-tree source hash
> `840c101e605ea64000969185f287a8f67f895831df68fface9f39c59be3897c4`). Docs-only landing (`design/os-incompatibilities.md`,
> `design/emulator-limitations.md`, the register copy in `book/`, this record and the closing brief); no code
> change.

## 1. the report (from the ticket, 2026-12-28)

Under EmuTOS 1.4 UK, double-clicking `SPECTRUM.PRG` from the A: window panics:
`Panic: Address Error / misc=33f1 opcode=33e8 / addr=00e03de3 sr=0310 pc=00015eaa`, `basepage=00015af0
text=00015bf0` (`Crash at text+000002ba`). Under TOS 1.62 UK mono there is no panic. Ticket's chain:
XBIOS 34 `Kbdvbase` → `a0=$00002588` (`_kbdvecs`), `movea.l 4(a0),a0` → `vkbderr`; then `move.w 28(a0),d0`,
`lea 28(a0,d0.w),a0`, `move.l a0,$BEF6`, `move.w 2(a0),$C028`. The comment on #693 (owner, 2026-12-28)
moved the panic pc to the saved address-error PC: the opcode `$33E8` sits at `text+$2B8`
(`move.w 2(a0),$0001E3FC`), `text+$2BA` is the PC the exception saved.

## 2. what the two OSes answer at the same step

| | TOS 1.62 UK | EmuTOS 1.4 UK |
|---|---|---|
| `vkbderr` | `$E03D08` | `$E00DA6` (`4E 75`, `_just_rts`) |
| word at `vkbderr+$1C` | `$0100` | `$301F` (`move.w (a7)+,d0` inside `_ascii_out`) |
| `$E03D08+$1C+$0100` | `$E03E24` — **even**, the `bcs.w` target from `$E03D22`, TOS's scancode handler (shift byte at `$0EBD`, key tables `$0EBE`/`$0EC2`/`$0EC6`) | `$E00DA6+$1C+$301F` = `$E03DE1` — **odd** → `move.w 2(a0),…` raises the Address Error at `text+$2BA` |

Measured on the TOS 1.62 probe (app text base `$12576`): `$BEF6` cell (`$1D450`) = `$E03E24`; `$C028`
cell (`$1D582`) = `$0EBD`; `$BEFA` (`$1D454`) = `$E01528`; `$BEF4` = `$00`. Under EmuTOS + P1 the panic no
longer fires and the app's own cells are written as the patch directs (`$BEFA` = `$E06758`,
`$BEF6` unused).

## 3. the continuation under TOS 1.62 (dossier §3.3)

The app's `text+$2B2` store writes the computed pointer into its own cell `$BEF6`; the `move.w 2(a0),$C028`
stores `$0EBD` — the displacement word of the handler's first instruction `move.b $0EBD(a5),d1` — into
`$C028`, a cell the PRG never reads (one store, no load in the 8 032-instruction `analysis-cli disasm`).
`$BEF6` is read at `text+$AE16` (`movea.l $BEF6,a2`) and called as `jsr (a2)` at `text+$AE20` from the
app's own keyboard-byte loop `text+$AE08`–`$AECC`: it polls the IKBD ACIA itself after writing `$16` to
`$FFFC00` and replays each byte through `$E03E24` with `d0` = byte and `d1` = its shift byte `$BEF4`.

The scan at `text+$2DC`–`$305`: starts at `$70` (`$BEFA` = the VBL vector), loops `cmpi.w #$6100,(a0)+`,
takes the word after as a displacement (`lea 0(a0,d0.w),a1`), and tests `$8606` in the 7 words at the
target. TOS 1.62's `$70` = `$E00802`; its first `$6100` is `bsr.w $E01528` at `$E008D4`; `$E01528`
(a routine reading `a5`-relative variables — TOS's floppy-VBL work) holds `$8606` at target+4 → the scan
stores `$E01528` at `$BEFA` (matches the measurement above). The app's timer handler `$B8D4` (installed
by `Xbtimer(3, 0, $46, $B8D4)` — Timer D, data `$46`) does `jsr $BEFA` at `$B91C`; its own VBL handler
`$B8CA` (installed at `$70`) arms Timer D with `ori.b #$04,$FFFA1D`. In EmuTOS 1.4 the same scan walks
`_int_vbl` ($E0075E) and the ROM: 21 `$6100` words and no `$8606` within seven words of any target →
the scan never terminates.

## 4. P1, measured in scratch

The 737 280-byte `.st` (handle `1a6a7c18938e6678`); `SPECTRUM.PRG` is one contiguous run at image
`$73400`, text at `$7341C`; three byte runs (`patch-p1.py` → `spec-p1.st`):

| image offset | text offset | bytes | what it is |
|---|---|---|---|
| `$736C0`–`$736DB` | `$2A4`–`$2BF` | `60 1A` + 13 × `4E 71` | `bra.s $2C0` over the whole chain and the faulting `move.w 2(a0),$C028` |
| `$736F8`–`$73721` | `$2DC`–`$305` | `60 04 4E 71 4E 71 20 3C 00 E0 67 58 60 16` + 11 × `4E 71` + `23 C0 00 00 AE DE` | replaces the ROM scan: `move.l #$00E06758,d0` (EmuTOS 1.4's `_flopvbl`, `.sym`) stored at `$BEFA` through the original relocated operand at `$302` |
| `$7E238`–`$7E241` | `$AE1C`–`$AE25` | `3F 00 4E B9 00 E0 88 CA 54 8F` | the per-key call becomes `move.w d0,-(sp); jsr $00E088CA; addq.l #2,sp` — EmuTOS 1.4's `_kbd_int(scancode)` (its word argument, its own shift variable `_shifty` at `$1000`) |

**Witness on P1.** EmuTOS 1.4 UK, `store-p1`, image handle `caefdd35388a7993`, booted to the desktop and
`SPECTRUM.PRG` double-clicked from the A: window: **no panic**; the app clears the screen and sits in its
own startup wait at `text+$5C5E` (`tst.l $BF54; bne.s *`, after `move.l #$1C02,$BF54` at `text+$5C54`),
waiting for the callback its MFP Timer D handler would run. The-st's MFP Timer D is **arithmetic only**
(`UpdateTimerD` arms no deadline, sets no pending bit; `design/timers-and-events.md` §2/§5, the owner's
Q1 ruling), so that interrupt never arrives. Under TOS 1.62 UK the unpatched image shows its
`SPECTRUM.PRG` window over the dither and waits in TOS's keyboard path (`$E01126`); its Timer D handler
was not reached there either (no `pc` hit inside `$B8D4`), so the same machine limit hides under the
other OS. P1 therefore answers the two OS differences but cannot reach the editor on this machine; a
patch that replaced the app's interrupt scheme is out of scope for a compat record.

## 5. disposition and the documents

- `design/os-incompatibilities.md`: register row C1 updated (patch cell: P1 measured in scratch,
  stops at the Timer D wait / M10; P3 zero-patch); §3.3 rewritten with the measured cells, the scan's
  target, the P1 table and the witness; §8 item 2 marked done.
- `design/emulator-limitations.md`: new row **M10** — "Does a guest's Timer D interrupt arrive?", state
  `ours` (ruled non-goal, owner's Q1), the `$BF54`/`$B8D4` witness and the route (USART UDR producer;
  Timer D back on the wake list, `design/timers-and-events.md` §8).
- `book/part-4/4.7-what-we-do-not-know.md` (the register's copy) and `book/appendix/B-the-unknowns.md`
  (re-rendered by `book/tools/render-appendices.py`): M10 added to §5's task table (the checker's
  `TASK_STATES` include `ours`), and **M8 moved the same way** — the register had already settled it
  `ours` on 2026-12-28 (#687) while 4.7 still printed it open; the intro/§2/§5 counts move with them
  (58 questions, 34 open, 16 tasks: 7 readings, 7 tests, 2 arithmetic). `scripts/verify-book.sh` green
  (the copy is checked both ways).
- No patch record in a store or in `the-st-software`; no machine or OS code change. #693 closes with the
  dossier as the measurement; the store page note (that such titles want TOS 1.62) is residue outside this
  tree.

## 6. the tree — docs-only

`git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` before and after this commit is the same
hash, `840c101e605ea64000969185f287a8f67f895831df68fface9f39c59be3897c4` (on `1c89dd58`, the tip this branch
was cut from; the landed tip checked too); cheap rows re-taken on the tip: `cpu-tests --corpus mame`
317 500 / 317 500 passed, `decode-golden` 65 536 / 65 536 words match, `check-bus` PASS,
`scripts/comment-states.py --check src/TheST.Machine/Cpu/*.cs` 0 findings in 15 files; `scripts/verify-book.sh`
green after the register copy and appendix B moved with M10 and M8. The landing is `design/` (2 files),
`book/` (2 files) and `docs/handoffs/` (2 files) — no compiled source. No build, no witness row (C1 cannot be gated
without the user-supplied disk image; the media stays out of the tree per ADR 0010 §4).

## 7. traps that were real

1. **Timer D never fires on this machine** (arithmetic only, owner's Q1): a guest that arms Timer D from
   its VBL handler and waits for the interrupt waits forever, under either OS. Check
   `design/timers-and-events.md` §2/§5 before blaming a media patch.
2. **The `$6100`/`$8606` scan is TOS-ROM-shaped**: it reads `$70` then walks for `bsr.w` (`$6100`) whose
   displacement target holds `$8606` in the first 7 words; EmuTOS's ROM has 21 such `$6100` words and none
   matches, so a chain-less patch must also replace `$BEFA` (the scan) or hang.
3. **Read the app's cells at the live text base** — under TOS 1.62 the app's copy at the TPA is the one
   whose vectors (`$70` = `$1CE24`-area, handlers at `$1CE2E`) you find; a stale copy lower in RAM has
   unrelocated operands and a different base. The probe's `text` = handler − `$A8B8`.
4. **G8 in `validate.sh` is absolute** and goes red when a sibling full gate runs (11.60 vs 11.50 ms here);
   re-take the Release `boot --frames 1400` on a quiet host and quote both stamps.

## 8. reading list

- `design/os-incompatibilities.md` §2 (register C1) and §3 (the C1 dossier, §3.3 measured).
- `design/emulator-limitations.md` row M10; `design/timers-and-events.md` §2/§5/§8 (Timer D ruling).
- `/opt/data/cache/scratch-693/spec/disasm.txt` (8 032 rows), `spec/SPECTRUM.PRG`, `patch-p1.py`,
  `spec-p1.st`, `store-p1/`, `host-8187b.log`, `host-8188.log`, `t1-after.png` (TOS 1.62 window).
- `roms/emutos-1.4/etos256uk.sym`; `/opt/data/cache/tos162-owner/tos162uk.rom`; `roms/tos-1.62-anchors.json`.

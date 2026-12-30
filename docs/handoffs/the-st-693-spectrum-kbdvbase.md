# #693 — closing state: Spectrum 512 under EmuTOS 1.4 — the `Kbdvbase`→`vkbderr` chain measured; the app waits on a Timer D interrupt the model does not raise

> **Executed and closed 2026-12-29 through PR #727, merged as `51ac9101`** (first parent `1c89dd58`, second
> `62381b15`; merged-tree source hash `840c101e605ea64000969185f287a8f67f895831df68fface9f39c59be3897c4`).
> Branch `693-spectrum-kbdvbase`, host
> wslc; no code commit — the measurement lives in `design/os-incompatibilities.md` §3.3 and
> `design/emulator-limitations.md` M10. The record is
> `the-st-693-after-spectrum-kbdvbase.md`; this file was the brief (written in the same session at the
> close) and is now the closing state. **#693 is closed: EmuTOS 1.4 compatibility limit (C1), not a
> machine defect; no code change; no media patch stored.**

**In one paragraph.** Under EmuTOS 1.4 UK the app's `Kbdvbase`→`vkbderr` word arithmetic (`move.w
28(a0),d0; lea 28(a0,d0.w),a0`) lands on an odd address (`$E03DE1`) because EmuTOS answers `vkbderr` with a
two-byte `rts` (`$E00DA6`, its `+$1C` word `$301F`), where TOS 1.62's `$E03D08` (`+$1C` = `$0100`) gives the
`bcs.w` target `$E03E24`, TOS's scancode handler. Under TOS 1.62 the app then stores that pointer in its own
cell (`$BEF6` = `$E03E24`), stores the displacement word `$0EBD` in a cell it never reads (`$C028`), scans
the ROM from `$70` for a `$6100` whose target holds `$8606` (finds `$E01528`, TOS's floppy-VBL routine, and
stores it in `$BEFA`), and arms MFP Timer D from its VBL handler (`ori.b #$04,$FFFA1D`, handler `$B8D4`
calling `jsr $BEFA`). EmuTOS's ROM has 21 `$6100` words and none holds `$8606` in the window, so the scan
never ends. A scratch media patch P1 (skip the chain, `$BEFA` = EmuTOS's `_flopvbl`, per-key call =
EmuTOS's `_kbd_int`) clears the panic and the scan, and the app stops at `text+$5C5E` waiting for the
callback its Timer D handler would run — and the-st's Timer D is arithmetic only by the owner's Q1 ruling
(`design/timers-and-events.md` §2/§5). New row **M10** records the limit; the zero-patch route is TOS 1.62.

## 1. what the tree hands you

- **The dossier**: `design/os-incompatibilities.md` §3.3 (measured cells, the scan's target, the P1 byte
  table with image/text offsets, the witness on P1, what is left); register row C1 updated; §8 item 2 done.
- **The register row**: `design/emulator-limitations.md` **M10** — "Does a guest's Timer D interrupt
  arrive?", state `ours` (a ruled non-goal, owner's Q1), witness Spectrum 512's `$BF54` wait and `$B8D4`
  handler, route `design/timers-and-events.md` §8.
- **The scratch patch**: `/opt/data/cache/scratch-693/spec-p1.st`, sha256
  `caefdd35388a7993fab932fe759a639fef7721eeb434996f29b255244fb926aa` (handle `caefdd35388a7993`),
  built by `patch-p1.py` from the store image `1a6a7c18938e6678`; not written to the store. Measured under
  EmuTOS 1.4 UK on port 8188 (store copy `store-p1`); TOS 1.62 UK on port 8187 (`store-probe`).
- **The record**: `the-st-693-after-spectrum-kbdvbase.md` — the two OSes' answers table, the continuation,
  P1, the disposition, traps, reading list; `spec/disasm.txt` (8 032 rows), `spec/SPECTRUM.PRG`, logs and
  `t1-after.png` in `/opt/data/cache/scratch-693/`.
- **The tree**: docs-only (2 design files + 2 handoff files); sources byte-identical; cheap rows taken on the
  landing tip (see the record §6 for the hash and the rows).

## 2. residue that is not #693's

- The store page note that a title like Spectrum 512 wants TOS 1.62 (`the-st-software`) is outside this
  tree; the dossier's register row and the ticket comment carry the disposition.
- A patch that rewrote the app's Timer D interrupt scheme into VBL work was **not** attempted; it is not a
  compat record, and the machine limit (M10) is the owner's to revisit.
- The-st's MFP Timer D ruling itself (`design/timers-and-events.md` §2/§5/§8) is unchanged.

## 3. the next ticket

**#707** (`the-st-707-page-key-positions.md`, open) was in flight in a sibling worktree
(`707-page-key-positions`) while this closed — do not duplicate it. The next free brief on `main` is
**#690** (`the-st-690-emutos-names-residue.md`, worktree `690-emutos-names-residue` already exists);
**#695** (the incompatibility register) is the parent the C1 row and M10 feed.

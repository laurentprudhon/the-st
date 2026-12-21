# A second OS is the machine's own oracle (TOS 1.62 beside EmuTOS)

EmuTOS is GPL and in the tree, so it is the gate for every boot row — and it is **one guest**. TOS 1.62 is
the OS the STE shipped with, it exercises paths EmuTOS never takes, and it found two chip defects in the
first boot ever run against it. Keep both, and keep them in one stamp.

## The two rules it enforced — chip rules, not test rules

- **An MFP data-register write to a STOPPED timer loads the counter at once.** The datasheet's "a data
  write is *armed*, not applied" holds only while the timer runs: with the prescaler stopped there is no
  roll-over to re-load the register at, so the write must reach the counter immediately. Four conditions,
  one per timer: `TACR == 0` (A), `TBCR == 0` (B), `TCDCR & 0x70 == 0` (C), `TCDCR & 0x07 == 0` (D).
  **Witness:** TOS 1.62's `settim1` (`bios/chardev.S:879`, `th-otto/tos1x`) writes, reads back and
  `bne`s to itself; a stale answer leaves the machine spinning at `$E038D6` for ever — 3 M MFP writes,
  `tcdcr 00`, `tcdr 00`, no desktop in 1 400 frames. A row could not have caught it: EmuTOS never
  write-read-compares a stopped timer's data register.
- **`clr.w` is a read-modify-write on the 68000, so "this window is all holes" breaks an OS that clears
  a word inside it.** TOS's BIOS does `clr.w $FF8900` on its way into GEM (`bios/startup.S:536`, the
  microwire setup under its `TOSVERSION >= 0x106` guard); a decode that sends every byte of
  `$FF8900-$FF89FF` reaching the hole rule to a bus error killed the boot (`HALT` at frame 277, 2 314
  exceptions). The rule: **a register answers its own span** — byte *and* word — while a byte of a gap
  still faults, and a probe outside the spans (the Falcon's `$FF8941`) still faults.
- **Corollary: an assertion that a documented address faults is a claim about hardware.** When shipped
  firmware contradicts it, the *row* is what moved — `$FF8900`'s word became a positive row
  ("the span `clr.w $FF8900` reads before it clears") and the holes list started at `$FF8902`.

## The gate as it is in the tree

- `boot --tos <image>` — the accept-list's only reader is `TosImage` in the harness: size 262 144 (or
  262 145 with one trailing `0xFF`, stripped per ADR 0010 §4.2 rule 3), header `602e0162`, country byte at
  `$1d` (0 is NTSC and refused — this machine is PAL), then SHA-256 against `roms/tos-hashes.json`. Each
  refusal is its own sentence, and each is graded by a fixture.
- `roms/tos-1.62-anchors.json` — seven addresses per image, keyed by SHA-256, with the linker map
  (`glue/tos162<lang>.map`) and the pinned commit they were read from. **An address may enter the tree as
  a citation; a map, a `.sym` or a ROM byte may not** (ADR 0010 §4.3).
- `scripts/tos162-check.sh <dir>` — identity, both languages, G1/G2, the four refusals, and an EmuTOS
  re-run in the same stamp (the TOS rows are not paid for with the rows before them). `validate.sh` runs
  it when `TOS162_DIR` is set and prints a documented skip when it is not.
- The images are the owner's: a cache outside the worktree, never `roms/`.

## Readings that make a selector honest

- Desktop **759** on TOS (both languages) against **789** on EmuTOS at `--frames 1400`; TOS's three `A:`
  floppy probes cost ~1.21× EmuTOS's guest work at the desktop (45 609 against 37 641 pops a frame).
- G6's application clause changes owner: `_gl_apid` is **0 on TOS by construction** (its desktop is the
  AES's own in-ROM application), so the witness is `_thedesk` and the harness prints which clause it used.
- Mono: TOS reaches a desktop at 762, reported and **not gated** — G5/G6 grade the colour catalogue on
  both systems, so a mono boot is red on EmuTOS too.
- A typing row for TOS needs TOS 1.62's own character→position table; `boot --type --tos` refuses by name
  until one exists rather than measuring EmuTOS's borrowed table.

## Traps

- `boot --frames 1` exits **2** ("no desktop reached"), which is exactly what an identity check is;
  grading the exit code alone makes a verified image look refused.
- **A merge that is textual can still move the machine.** A sibling's chip landing arrived as a clean
  `git merge` and stopped TOS booting; re-run both TOS boots against `origin/main`, never against the base,
  and re-cut the four blessed constants when they moved (they did: the base's pair retired with the merge).
- A `record` type leaks its property name into the Release build (`PrintMembers` literals plus
  `get_Digest`) and reds the "no digest in Release" row twice; a class with a hash-named property is 0.

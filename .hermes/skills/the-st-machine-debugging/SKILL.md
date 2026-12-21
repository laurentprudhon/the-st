---
name: the-st-machine-debugging
description: "Use when debugging the-st machine behaviour against a demo."
version: 1.0.0
author: Hermes Agent
license: MIT
metadata:
  hermes:
    tags: [the-st, debugging, machine-behaviour, replay, hatari, oracle, probe]
    related_skills: [the-st-handoffs, the-st-68000-core, the-st-boot-instruments, the-st-analysis-toolchain]
---

# Debugging the-st machine behaviour against a demo

The loop the braindamage sessions converged on (#434 → #440 → #452 → #467, recorded in
`design/machine-debugging.md` and ticket #472): from "the demo does something wrong" on the owner's
live page to a deterministic replay, a Hatari-oracle compare, a mechanism named in the machine, and
a two-sided witness. The instruments live in the tree — use them, do not rebuild them in scratch.

**One rule: an instrument observes; it never moves the machine.** The probe's instruction observer
and (Debug-only) cycle observer read state between instructions; they add no record, no wire write,
no wake, no fold. An analysis/instrumentation ticket leaves `src/TheST.Machine` untouched
(`git diff --stat <base> HEAD -- src/TheST.Machine` empty), and the boot's digest, both tubes' folds,
the two wake chains and G8 stay exactly where they are.

## When to Use

- A demo or game does something wrong on the machine (crash, freeze, flicker, wrong timing) and you
  need to reproduce it, compare it with Hatari at a guest anchor, and find the mechanism.
- Extending or running `analysis-cli probe`, `analysis-cli trace-diff`, `ReplayProbe`, or
  `scripts/hatari-oracle.py`.
- Writing a replay/bench witness for a machine-behaviour defect.

## The loop

1. **Freeze the live failure before restarting** — take the `dotnet-dump` of the Release host while
   it is still broken; read the named fields (`references/process.md` §1.1 says which).
2. **Turn the report into a deterministic replay** — boot the demo-relative replay with the right
   media at the right frame (`--floppy A --insert-at 2300:B`), or a tiny literal fixture when the
   defect is a state interaction. Never trust the owner's absolute frame/instruction numbers.
3. **Compare against Hatari at a natural guest anchor** — the timer-B heavy-path entry `$21634`
   (`--call-lo/--call-hi` on the probe; a `:N :trace :once :file` breakpoint ladder in Hatari).
4. **Bisect the first divergence in bytes, then in instructions** — 1 MiB RAM dumps at each ladder
   hit, diffed by address class (`trace-diff --ram-a --ram-b`); then the PC streams across the
   bracket (`trace-diff --st-trace --hatari-log`). Separate an independent pre-existing difference
   from the first symptom-class difference.
5. **Localize the mechanism in the machine, not the symptom** — read the design doc's own sentence
   and the chip's await/subscription/record rules; three of the four braindamage defects were a
   rule's own doc comment being broken by one caller.
6. **Prove it with a small bench before touching the demo** — unit row red before the fix, green
   after; the 9 000–12 000-frame replay is the final witness, not the debugging loop.
7. **Verify both sides, then bless and record** — unit/row witnesses red→green, replay witnesses on
   the demo (crash gone, lag-4 digest repeat gone, RAM agreement with Hatari at the ladder hits),
   then folds/wake chains/G8 and the landing rules (`the-st-handoffs`).

## The bar

- an instrument ticket: `src/TheST.Machine` diff empty; `scripts/check-layers.sh` PASS; Debug,
  Release and the harness build 0 warnings / 0 errors; the boot's constants unchanged (quote
  `EXPECT_DIGEST`/`EXPECT_STREAM`, the mono pair and the two wake-chain goldens); G8 on a quiet
  host; `scripts/validate.sh` PASS with its stamp, `ok`/`FAIL` and G8.
- a machine fix: unit witnesses red→green *and* replay witnesses on the real demo (crash gone,
  flicker gone, RAM agreement with Hatari), with the folds/wake chains quoted or blessed by the
  owner's word in the same turn as the PR (`the-st-handoffs`).

## Traps index (all real; the mechanism of each is in the reference)

| trap | what bites | where |
|---|---|---|
| single-sided decodes | `/opt/data/cache/stuck2-440/braindamage_*.st` are half-disks; boot the store `.msa`s or the 839 680-byte `_ds.st` | `braindamage-map.md` |
| `--insert-at` | `--floppy` alone cannot swap; frame 2300 is canonical; no `:PATH` remounts `--floppy`; the demo spins at `$07FD54` if B is not in at the poll | `process.md` |
| Hatari is realtime only | `--fast-forward` loops the AMEN starfield; control-socket commands need `hatari-debug`/`hatari-option` prefixes; `:1` is invalid; hex needs `0x`/`$`; screenshots `.bmp` only | `process.md` |
| probe clock | instruction-entry `Emulator.Observer(Clock, opcode, _at)` in model ticks (4 per CPU clock); the single-step corpus proves the core's timing, so extra trace gaps are machine-path signals | `process.md` |
| a collision is not a formula bug | a zero-wait phase-0 answer collides with the video's group deliveries on `MD`; change readers together (`M68000.Bus.cs` and `BusDriver.cs`); `check-io-widths` `$FF9203` is the quick tell | `braindamage-map.md` |
| hangs need wall-clock guards | a synchronous coroutine spin never returns and prints no FAIL (#434) | `process.md` |
| absolute owner counts | anchor demo-relative; `--call-from` renumbers hits | `process.md` |
| Debug vs Release | Debug probe ~6× slower; `CycleObserver` is Debug-only; the Release cycle-watch refusal is named | `tools.md` |
| EmuTOS boot timing | desktop frame can jump ~150 frames when guest speed changes; re-measure, do not treat as laws | `braindamage-map.md` |
| G8 and sibling load | measure on a quiet host; quote the quiet series; budget 11.00 ms | `process.md` |
| `runs/` bulk | prune `run.digest`/`run.stream`/`run.batches`/`run.tail` before grading | `process.md` |
| `--out`/`--failures` | always a file path; `boot --frames 300` fails its settle cut — use 1400 | `process.md` |
| line geometry ±4 | `LineGeometryAt` can differ by ±4 for the same clock; trace frame boundaries are not raster line 0 | `braindamage-map.md` |
| `M68000.PC` prefetch | a `bra.s *` parked at `$31A` reports `$31E` | `braindamage-map.md` |
| inertia | a probe must not alter boot digest, folds, wake chains or G8; `check-probe`'s neutrality section is the local witness | `tools.md` |
| literal fixture | a fake ROM plus direct guest hardware access boots without EmuTOS; a `h = 1` FDC read before the drive's 480 ms spin returns RNF; poll BUSY rise then fall; assert the guest's bytes in RAM, not only file existence | `tools.md` |
| working directory | `boot`, `probe` and `run` default the TOS image to the cwd-relative `roms/emutos-1.4/etos256uk.img`; from any other cwd they abort (DirectoryNotFoundException) — run from the worktree root or pass `--rom`/`--tos` | `tools.md` |

## References

- `references/process.md` — the seven steps expanded, with the commands (`dotnet-dump`, replay,
  probe, Hatari protocol, trace-diff, gates, bless).
- `references/braindamage-map.md` — the demo map (disks, timeline, timer B, vectors, heavy path,
  display list, work buffers, crash chain, flicker witness) and the four machine laws (#434, #440,
  #452, #467) with the pointers into `design/`.
- `references/tools.md` — the instruments in the tree and in scratch, `ReplayProbe` and
  `analysis-cli probe`/`trace-diff` file and JSON formats, `scripts/hatari-oracle.py` flags, and the
  witness counts.
- `references/evidence-map.md` — what lives where under `/opt/data/cache/stuck2-*` and
  `/opt/data/cache/scratch-*`.

# The ST

A faithful emulator of one computer: an Atari 1040STE with TOS 1.62, PAL video and French Péritel
output. Not a family of machines, not a configuration screen — the one machine, modelled as a
time-driven, event-ordered system of virtual chips on a single timeline.

*Not affiliated with, endorsed by, or sponsored by Atari. "Atari" and "ST" are trademarks of their
respective owners; this is an independent, non-commercial emulator project.*

**Status**: design phase, with the walking skeleton under construction. The architecture is decided
and recorded in `docs/adr/`. **Stage 1 is built** (ticket #33): the machine loop with its five verbs,
the integer-tick clock arithmetic and the stores — `src/TheST.Machine/` and the harness
`tools/validation-harness/`, whose `scripts/validate.sh` turns green. No chip boots yet; the boot
(the System Control Unit, the 68000 core, Video, Timers and events) is stage 2.

```sh
dotnet build TheST.sln          # src/TheST.Machine + tools/validation-harness, no NuGet package
scripts/validate.sh             # the gate: G4, G1 and G2, the stores, the digest's Debug-only rule
```

- Implementation: **C# on .NET 11**, native multiplatform — see
  [ADR 0002](docs/adr/0002-c-sharp-on-dotnet-native.md).
- Timing: one 32 MHz oscillator, every clock derived by a power of two, one time domain — see
  [ADR 0001](docs/adr/0001-one-oscillator-one-time-domain.md).
- Terms: `GLOSSARY.md` defines the machine, virtual chip, signal crossing, machine time and the rest;
  use those words, not their synonyms.
- Design map: [the wayfinder map](https://github.com/laurentprudhon/the-st/issues/1) on the issue
  tracker, where every open design decision is a ticket.

## Design principle

Simplicity and understandability beat feature count. One teachable rule beats a table of special
cases, and a decision that removes variability — one machine, one TOS, one clock — beats one that adds
a switch.

## Repository layout

| Path | Content |
|---|---|
| `docs/adr/` | Accepted architecture decisions, numbered, with the alternatives that lost |
| `GLOSSARY.md` | The project's domain language |
| `atari-st-hardware/` | Hardware wiki: architecture, memory map, bus protocol, pinouts, STe enhancements — the epoch-1 component pages are in `research/archive/hardware/` |
| `research/archive/software/` | TOS, GEMDOS/XBIOS/BIOS APIs, file formats, ROM system, notable games and demos |
| `research/archive/` | The epoch-1 emulation survey and its transcript |
| `research/` | Evidence gathered for specific decisions, each cited and dated |
| `design/` | Board inventory and working design artefacts; `validation.md` is what a run must pass to prove the timing model |
| `src/TheST.Machine/` | The machine itself: the loop, the five verbs, the virtual chips and the stores — no Avalonia, no host clock |
| `tools/validation-harness/` | The instrument of `design/validation.md` §2: `check-clocks`, `check-stores`, `run` |
| `scripts/` | `validate.sh` (the gate) and the EmuTOS rebuild recipe |
| `tools/` | Measurement prototypes that back a decision (each with its own README) |
| `steemsse-V4.2.0_R10/` | Source snapshot of Steem SSE v4.2.0 R10 (GPL-3.0), reference implementation |
| `hatari/` | Captured source of the Hatari emulator, used as a reference implementation |
| `neost/` | Captured source of NeoST, used as a reference implementation |

## Captured upstream sources

These trees are **verbatim snapshots** committed as plain files (no upstream `.git`, no submodules),
so they can be read, searched and diffed directly inside this repository. Do not edit them; re-import
from upstream instead. Their own licences apply within each directory.

| Directory | Upstream | Revision | Date |
|---|---|---|---|
| `steemsse-V4.2.0_R10/` | Steem SSE 4.2.0 R10 release | release snapshot | — |
| `hatari/` | https://github.com/hatari/hatari | `23bc3060ebf0da348cc842e358c102ba88002b56` | 2026-10-25 |
| `neost/` | https://github.com/habib256/neost | `da4eb23daf6169f1faf1d3f3229e53e98f0d1777` | 2026-10-28 |

The root `.gitignore` targets this project's own build output; explicit negations at its end keep
upstream source directories whose names collide with build patterns (e.g. `src/debug`, `src/cpu/jit/arm`)
from being excluded.

## TOS

**Since 2026-11-07 the project ships an operating system** (ADR 0010). The default boot image is
EmuTOS 1.4 — 18 PAL language images, GPLv2, one selected from the host UI language with English (UK)
as the fallback — bundled with its source archive so the OS can be stepped through.

An Atari TOS 1.62 image is never committed, bundled, cached or released. You may put your own dump in
the emulator directory; it is checked against a pinned SHA-256 accept-list and refused if it is
unknown or is the NTSC image.

> The original Atari STE operating system (TOS) is still copyrighted, so this emulator ships with a
> compatible open source operating system (EmuTOS). You can alternatively put your own TOS 1.62 image
> in the emulator directory.

> ### Correction 2026-11-07
>
> This section previously read *"The TOS image is never committed. It is obtained at first run,
> single version (1.62), alongside the reverse-engineered disassembly used for debug symbols."* That
> described a project shipping no operating system and fetching one at run time. Both are superseded:
> EmuTOS ships, TOS 1.62 is user-supplied, and the debug symbols come from the EmuTOS rebuild rather
> than from a disassembly, which the project neither ships nor fetches.

## Licence

**The ST is licensed under the Apache License, Version 2.0** — the full text is in `LICENSE`. Third-party
material is declared in `NOTICE`: EmuTOS 1.4 ships under GPLv2 (its own file is beside the images), the
680x0 test corpus is used for local verification only, and the vendored emulator sources under `hatari/`,
`neost/` and `steemsse-V4.2.0_R10/` keep their own licences and are read-only references — nothing from
them is compiled into or linked with this project.

> **Correction 2026-12-01.** This section did not exist, and `LICENSE` carried the GNU GPL v3 text from the
> initial commit. The project's licence is Apache-2.0 (owner's instruction, 2026-12-01); the GPL-3 text is
> in the history at `be3dcf7` and nowhere else. The vendored GPL-3 trees are unaffected — they were never
> part of the work.

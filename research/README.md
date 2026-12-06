# Research — the evidence, the studies, and the archive

This directory is where the project keeps what it knows before the book states it: one study per question, each with
its evidence labelled and its conflicts adjudicated, plus the upstream material the studies were read against. The
book is `book/`; a study is a source the book cites, and the table below says which chapters cite which study. The
documents written before the book — the epoch-1 reading — are here too, in `archive/`, each opening with the chapter
that superseded it.

## 1. What each directory holds

| path | holds |
|---|---|
| `research/*.md` | the 34 studies: the evidence for the machine's parts, the model's constraints, and the media and software the project needed to understand |
| `research/68000-silicon/`, `research/blitter-silicon/`, `research/gstmcu-silicon/`, `research/gstshifter-silicon/` | the die pictures, schematics and nomenclature behind the four silicon studies — supporting material, cited by those studies |
| `research/magazines/` | the magazine census by country, and what the OCR pass made readable |
| `research/vendor/` | pinned upstream sources (the 68000 microcode listing and its generator); git-ignored, fetched by `scripts/fetch-m68000-microcode.sh` |
| `research/ledger.json` | the campaign's citation ledger — 122 ids, one per URL, stable for the whole campaign; the snapshot `book/appendix/D-sources.md` renders (the working copy is shared across the project's devices) |
| `research/archive/` | the epoch-1 documents that the book supersedes, moved here on 2026-11-30, each with a header naming its successor |

## 2. The archive, and where the epoch-1 documents went

The documents below were written before the book, as a description of the machine for someone building an emulator.
They are kept because they are the evidence — a chapter that re-sourced a claim out of one of them says so — and
because the archaeology of a correction belongs somewhere other than the chapter that states the corrected fact. Each
file opens with a `Superseded` header naming the chapter that replaced it.

`atari-st-hardware/docs/downloads/` did **not** move: the service manuals, the schematics and the vendor datasheets
are primary documents, not prose the book supersedes, and `research/archive/hardware/README.md` points at them.

| from | to |
|---|---|
| `atari-st-emulation/01-emulation-technical-solutions.md` | `research/archive/emulation-technical-solutions.md` |
| `atari-st-emulation/02-atari-ste-hardware-overview-for-emulation.md` | `research/archive/ste-hardware-overview.md` |
| `atari-st-emulation/sources/ste-study-transcript.md` | `research/archive/ste-study-transcript.md` |
| `atari-st-hardware/components/**/*.md` (17 files) | `research/archive/hardware/*.md` — flattened, names unchanged |
| `atari-st-software/**/*.md` (13 files) | `research/archive/software/*.md` — flattened, names unchanged |

> **The `from` column is the move's record, not a path to open.** It is the one place in the repository where a path that no longer exists is printed on purpose; every pointer elsewhere was repointed in the same commit. The README of `research/archive/hardware/` points at the documents that stayed behind.

## 3. The studies, and the chapters they feed

The third column is computed from the book's own `*Sources:*` lines, so it cannot drift from the chapters: a dash
means no chapter cites the study yet — it is a decision record (an option surveyed, a language evaluated), or it feeds
Part 6, which is not written. A study that is no longer kept here says so in its own first line.

| study | its subject | chapters that cite it |
|---|---|---|
| `research/async-performance-optimization.md` | Cycle-accurate STE async performance study on .NET 11: profiling, `SimTask`, Engine fast paths, `M68000` depth reduction, tradeoffs and diffs | — |
| `research/async-runtime-options.md` | Async runtimes for a browser-hosted, multithreaded Atari STE emulator | — |
| `research/blitter-implementation.md` | The Blitter (C101643) at the silicon level | 2.1, 2.3, 3.3, 4.4, 4.5, 4.7 |
| `research/bus-arbitration.md` | How the STE allocates access to the RAM bus | 2.1, 2.3, 3.3, 4.1 |
| `research/core-comparison.md` | 68000 core comparison: Hatari, Moira (NeoST), Steem SSE | — |
| `research/cpu-prefetch-and-interrupt-sampling.md` | The 68000 prefetch phase, its reset sequence, and when an interrupt is sampled | 2.9, 5.4 |
| `research/deterministic-threaded-simulation.md` | Deterministic multithreaded simulation | — |
| `research/dma-controller-implementation.md` | The DMA controller (C398739-001) at the silicon level | 2.1, 2.3, 2.7, 2.9, 3.3, 3.4, 4.1, 4.5, 4.7 |
| `research/floppy-drive-mechanics.md` | The drive and the diskette | 2.7, 4.7 |
| `research/floppy-media-and-images.md` | The drive, the medium and the images | 1.1, 1.3, 1.4, 1.5, 4.7 |
| `research/gst-shifter-implementation.md` | The GST Shifter (C300588-001) at the silicon level | 2.1, 2.3, 2.4, 2.5, 2.6, 3.2, 4.5, 4.7 |
| `research/gstmcu-reconstructions.md` | Open-source RTL reconstructions of the Atari ST/STE chipset | — |
| `research/gstmcu-silicon-implementation.md` | The GSTMCU (C300589-001) at the silicon level | 2.1, 2.3, 2.4, 2.5, 2.6, 3.1, 3.2, 3.3, 3.4, 3.5, 4.5, 4.7 |
| `research/ikbd-implementation.md` | The IKBD (HD6301V1): the link, the commands and the two packet families | 1.2, 1.5, 2.1, 2.2, 2.8, 4.4, 4.6, 4.7 |
| `research/keyboard-layouts.md` | The keyboard layouts the images carry: per image, its tables, Alt layer, dead lists and charset | 1.5 |
| `research/m68000-silicon-implementation.md` | The Motorola 68000 at the silicon level | 4.7, 5.1, 5.2, 5.3 |
| `research/mame-microcode-core.md` | The microcoded 68000, and what it would take to run its microcode here | — |
| `research/memory-bus-slots.md` | STE memory controller — DRAM bus slot allocation per scanline | 3.2, 3.3, 3.4, 3.5, 4.7 |
| `research/ocr-batching-and-sizing.md` | Batching and sizing the OCR pipeline — measured constants, and what a 5090 can hold | moved to `the-st-software` |
| `research/ocr-smoke-test.md` | OCR smoke test — llama.cpp on the 8 GB box, three models, one real page | moved to `the-st-software` |
| `research/pin-event-rate.md` | Pin event rate: how many cross-chip signals per frame? | 3.5 |
| `research/recovered-asic-designs.md` | Recovered Atari ASIC designs: what they are, what they prove | — |
| `research/schematic-evidence.md` | What the schematics and the service manual settle | — |
| `research/st-download-sources.md` | The download side of the ST scene — 20 titles, every language, every host | moved to `the-st-software` |
| `research/st-host-registry.md` | The Atari ST file-host registry | moved to `the-st-software` |
| `research/st-magazines.md` | The ST-era magazines, their review pages and their scan sources | moved to `the-st-software` |
| `research/st-software-sources.md` | Atari ST / STE Software Source Inventory | moved to `the-st-software` |
| `research/standard-parts-implementation.md` | The four standard parts at the board level | 2.1, 2.2, 2.3, 2.4, 2.6, 2.7, 2.8, 2.9, 3.1, 3.4, 4.4, 4.6, 4.7 |
| `research/ste-analog-pads.md` | Do STE-era games use the enhanced controller ports and analog pads? | 2.8, 4.6 |
| `research/ste-super-hires.md` | Is there a "Super Hi-Res" mode on the Atari STE? — and what `MWE`/`MWD`/`MWK` really carry | 2.2, 2.6 |
| `research/suspension-cost.md` | What a suspension costs, natively — measured | — |
| `research/tos-rom-sourcing.md` | TOS 1.62 ROM provisioning for a public open-source Atari STE emulator | — |
| `research/wasm-boot.md` | The boot-to-desktop in a WebAssembly build: the same folds, the two lowerings' frame times, and the payload a first visit costs | — |
| `research/wasm-language-options.md` | Implementation language options for a multithreaded Atari STE emulator that must run in a browser | — |

---

*Written 2026-11-30 (#116), when the epoch-1 documents moved into `archive/`. The studies' own labels — `documented`, `derived`, `inferred`, `unknown`, with their tiers — are theirs; this page only indexes them.*

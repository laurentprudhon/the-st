# Evidence map — what lives where outside the tree

Scratch copies may be pruned; the `stuck2-*` directories are the stable ones.

## `/opt/data/cache/stuck2-440/` (the #440 halt)

- `live.dmp` — the heap dump taken at the #440 halt before the host was restarted.
- `stacks.txt`, `cpu-engine.txt` — the `dumpobj` field tables (MachineHost / M68000 / Engine /
  SystemControlUnit / TimersAndEvents).
- `braindamage_*.st` — **single-sided half-disks: do not boot these**; use the store `.msa`s or
  the `_ds.st` decodes under `stuck2-452/`.
- `issue-3d.md` — the session's report notes.

## `/opt/data/cache/stuck2-452/` (the #452 sitting 2 — the model for the ladder compare)

- `braindamage_{a,b}_ds.st` — the correct double-sided decodes (839 680 B each: 82 tracks × 2
  sides × 10 sectors).
- `sit2/ram-9455.bin`, `sit2/ram-9456.bin` — the crash frames' RAM.
- `sit2/bisect/ram-hit-{3,5,9,17,33,65}.bin` and `hatari-h{3,5,9,17,33,65}.bin` — the ladder's
  paired 1 MiB dumps; `hatari-hit1.bin` the hit-1 oracle dump; `hatari-h9-stop.bin`,
  `st-hit80.bin`, `hatari-hit80.bin` — the later stops.
- `sit2/st-trace-9380-9386.txt` — the-st's instruction trace across the hit 5 → hit 9 bracket
  (`frame clock pc opcode`).
- `sit2/hatari-trace-hit5-hit9.log` — Hatari's `trace cpu_disasm` log for the same bracket (the
  ~1 070 symbol-loading lines are filtered by `trace-diff`).
- `sit2/heavy-path-line-geometry.txt` — the heavy path's line/cycle geometry.
- `sit2/dl-calls-from-4000.txt`, `sit2/st-trace-calls.txt` — the call-ring logs (`calls.txt`
  format).
- `trace/trace-9452-9456.txt` — the sitting-1 crash trace; `trace/call-lo-300-hi-31c.txt` the
  `$300`–`$31C` catch-all calls; `trace/frames-csv-9456.csv` the per-field digest CSV (its lag-4
  repeats are the flicker witness).
- `pics/g8615..g8622.png`, `pics/pic*.png`, `pics/rv*.png` — the screenshots (the filled cube →
  outlines-only → repeat sequence).
- `hatari_oracle_timeline.txt` — the scratch oracle's timeline record.
- `probe/` — the scratch probe sources: `Program.cs`, `stprobe.csproj`, `lin-Program.cs`,
  `hatari_oracle.py`, `orch*.py`, `noop`.

## `/opt/data/cache/scratch-452/`

Probe copy, boot states, validate logs, later-part pictures (`later/picture-{9059,9808,10557}.png`)
and `hatari-run/` state.

## `/opt/data/cache/scratch-467/`

The #467 sibling's scratch: probe copy, `analyze.py`, `all-clocks.tsv`, commit/PR drafts — not
needed by #472's loop.

## Report and reference names

- `docs/handoffs/the-st-452-3d-flicker.md` (closing brief; the full sitting-2 method at commit
  `01f457ac` §3–§7), `docs/handoffs/the-st-452-after-the-clock.md` (sitting 2's landing, the
  4-clock rule, the witnesses), `docs/handoffs/the-st-467-md-wire.md` (the sibling's brief),
  `docs/handoffs/the-st-440-after-halt-spurious.md`, `docs/handoffs/the-st-434-scu-sound-wait.md`.
- `design/machine-debugging.md` — the same process, tools and formats in the repository's design
  tree.

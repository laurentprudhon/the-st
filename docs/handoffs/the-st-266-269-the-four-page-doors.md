# `#266` `#267` `#268` `#269` — the four page doors: closing state

**Executed 2026-12-12 by the session that landed `0bceeb0` (`#267`), `572b340` (`#268`) and `5bbedc5`
(`#266`) on `266-269-doors`, merged with the inbound tip `2490612`.** The numbers below were re-taken on
that branch; the gate stamp is `runs/20261212T182858Z` and the after-record is
`docs/handoffs/the-st-266-269-after-the-four-page-doors.md`.

**This is not a program any more.** All four tickets are done — three on the branch, `#269` closed on a fix
that was already on `main`. What remains is one word from the owner and two instrument tickets, both named
at the end.

## what the tree hands you, per ticket

| ticket | the state now |
|---|---|
| `#269` | **closed.** `5f79f0c` carries the three guards (`Program.cs:720`, `:337`, `:260–293`) and its storm proof. No harness row can carry it (no `serve` verb, no client machinery in `CheckHostLoop`); that row is `#287`. |
| `#267` | **landed.** `DiskImageLoader.MaxBytesFor(head)` sniffs the first chunk's magic and answers that container's own bound — st 1 548 288, stx 3 147 664, msa 1 603 594, dim 1 603 616, stt 3 776 790 — with the outermost ceiling for a head too short to name one. `SpoolStore.Accept` refuses at the format's number and the sentence names the format. `store` answers `maxBytes` + `byFormat{}`; `design/host-layer.md` says so twice. `check-spool` 33 `ok` (29 before): the 1 848 556-byte `.stx` spools and mounts at 84 × 2 × 18, the 1 600 000-byte raw `.st` is refused by the geometry table's sentence. |
| `#268` | **landed.** Three lamps beside the command bar (`.lamps` in `ui/index.html`), lit from `status.power` and `drive-views.drives[].motorOn` (`ui/main.js`), colours in `style.css`'s one `:root` table. `check-spool`'s lamp row proves the input at the `motor-on`/`motor-off` edges. **The STE's drive-lamp colour is still the owner's cell** — one line in `style.css`. |
| `#266` | **landed, waiting on one word.** `Floppy.CommandStatus` sets `WPRT` when the drive holds no diskette or a protected one; `IDiskDrive.Present` names it; `check-drive` 90 `ok` (89 before), the ladder measured red first (`empty $04` = `disk $04`); `design/disk-drive-model.md` §5.3 rewritten to the guest's chain. **The folds and `check-scu-trace`'s boot chain move** — pops, batches and disk commands identical — and the three constants are the owner's to re-cut. |

## the residue, and whose it is

- **The bless** (`#266`): `EXPECT_DIGEST` `a92b5f47…` → `1b8b3dc6…`, `EXPECT_STREAM` `53ce4ce5…` →
  `c2da858b…`, and `check-scu-trace`'s boot chain `ea296daa…` → `a7288361…` (4 043 855 wakes on both
  sides, diverging between boot frames 25 and 50). `check-mfp-trace` did **not** move. The owner's word,
  then one `bless(#266)` commit in `scripts/cpu-shape-check.sh` and one `--re-bless` run; the branch
  touches none of them.
- **`#287`** — the shell's door: N clients open and close mid-publish, frames keep advancing. Needs a
  `serve` case plus a WebSocket client in the harness.
- **The boot's mid-run insert** — `--insert-at FRAME:PATH` plus a `mediach`/`finfo[]` probe, so that "a
  mount, then a BIOS path that answers changed" is gradeable end to end. Written; it is the instrument
  `#266`'s acceptance sentence wants.

## the bar, as it stands

`TMPDIR=/opt/data/cache/scratch-266-269 bash scripts/validate.sh` on `4798b4a`, stamp
`runs/20261212T182858Z`: **1 582 `ok`, 3 FAIL** — `check-scu-trace`'s boot chain (the ask, above), and G8
at 8.95 ms with `pops_per_frame` 37 648.3 identical to the parent's own boot (a host reading on a busy
box). **`validate.sh` does not run the folds**: measure them with `scripts/cpu-shape-check.sh`'s own
command, `boot --frames 1400` (Debug, repo root), on the parent and the branch.

## what is next

The sibling's brief: `docs/handoffs/the-st-252-253-261-264-the-tone-the-store-the-pads-the-keys.md`
(merged `2490612`), with `the-st-278-254-the-halted-mono-guest.md` beside it.

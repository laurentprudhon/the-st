# #334, #335, #415, #546 — the loose ends after the sittings — closed

> **Closing state written 2026-12-26 on the batch branch `334-546-loose-ends` `5bdd144f` (PR #608,
> host `7aecd6e9d21c`)**: all four tickets are done. The record is
> `docs/handoffs/the-st-334-546-after-loose-ends.md`. The next ticket is **#603**, briefed in
> `docs/handoffs/the-st-603-monitor-geometry.md`. Merged as `e5dce9c0` (PR #608) on `823979c1`; the merged tree's fold pair and `check-volume` 64 ok were re-proved on it.

| ticket | outcome on `5bdd144f` |
|---|---|
| **#335** | **closed** (no commit): `e6869d4` + `check-trace` 1 ok stand; the re-taken 14 000-frame boot (Release) never reaches the desktop — `pc=e13ca2`, `peek 00007c = 00E00C1A`, EmuTOS console idle — the Dec-14 hang reading moved with 101 machine commits since `e6869d4`; the image fails in Hatari/Steem too (owner, 2026-12-14) |
| **#546** | **landed** `b6d8965d`: `ArmPacer` / `arm_ladder` pace the arming one rung per debugger confirmation in both drivers, bounded wait, `ERROR:` aborts, `arm-failed` + exit 4; self-check 22 → 32 ok, `check-probe` 49 ok; live 85-rung ladder 85 shots, `timedOut` false, `swapped` true (197.7 s) |
| **#334** | **landed** `6aa08d5a` by the owner's revised ruling: TOS 1.62 images upload into the store through the same upload as disks, are sniffed by signature (`60 2E 01 62`, 262 144 / 262 145 B), spooled as `tos`, listed in the `images` selector and never in `store`; `disk-insert` refuses them; `--tos-dir` stays beside the store; `check-spool` 64 ok, `check-boot-image` 27 / 29 ok, `check-serve` 20 ok |
| **#415** | **closed as answered**: the owner's "keep the tube ratio" = emulate the original monitors; the check found the tree does **not** match them (PAR 0.825 / 0.413 / 0.903 against the manuals' 0.844 / 0.422 / 1.010; picture 62.5% × 63.9% colour, 71.4% × 79.8% mono of real size) → follow-up **#603** |

## What the tree hands you

- **The Hatari drivers**: `scripts/hatari-oracle.py` carries `ArmPacer` and `arm_ladder` (one send per
  `CPU condition breakpoint <n>` confirmation, 5 s rung bound, `arm-failed` + exit 4); `hatari-shots.py`
  arms through it. `check-probe` runs the self-check (22 → 32 ok).
- **TOS 1.62 in the store**: `TosImage.Sniff/SniffHead/MaxBytes`; `SpoolStore.Classify` + `TosFormat`
  (`tos`, `<hash>.tos`), `SpoolEntry.IsTos`, TOS bound in the upload door; `BootImageCatalogue.Refresh()`
  re-reads the store at every `images` ask; `StoreJson` omits `tos` rows; `disk-insert` refuses a TOS
  image by name; `Program.cs` passes the spool into `Describe`. Docs: `design/host-layer.md` §2.1, §8, §9.
- **`design/machine-debugging.md` §4.3 / §4.3b**: the paced arming sentence and exit 4.
- **The gate** (`scripts/validate.sh`, stamp `runs/20261227T090358Z` on the clean tree `5bdd144f`):
  **3147 ok, 1 FAIL** — the one red row is `G8` (12.56 ms of 20.03, budget 11.50), the box's reading
  under sibling sessions (load 1.3–5.6; 10.97 ms at load ~1.2 on the same machine code, 11.89 ms on
  the parent `7f937f10` at load 2.1, 12.25–12.76 ms isolated on this tree); `volume` is green
  (`check-volume` 64 ok, the `#599` fix `b365462c` via #588).

## Residue (not this batch's)

- **#603** — the monitor geometry correction (the Display rectangle is the monitor's display size); its
  brief is the next session's program. Q1 in that brief is the window around the picture (the owner's).
- The brief's A3 as originally drafted (`<store>/shell.json`) was superseded by the owner's Q1
  correction and not built; A4's ruling sentence was dropped when Q2 was clarified.

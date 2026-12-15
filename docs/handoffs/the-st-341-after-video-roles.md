# #341 — the STE video base and counter register roles — after

**Session** 2026-12-15, branch `341-video-roles` from `origin/main` at `aa11fe0`
(`Merge pull request #345 from laurentprudhon/xenon2-boot-tpend`). Host the laptop (12th Gen
Intel i7-12700H × 20). Ticket: `#341` — SCU video base/counter address roles.

**In this record:** the STE map corrected in `SystemControlUnit.Counters.cs`/`.Surface.cs`, the
witness set repaired from `$FF8205` base-low writes to `$FF820D`, the FDC/SCU bus witnesses for the
counter triple, the red-first failures and the green checks, the gate stamp with the one inherited
G8 row, and the folds left unchanged.

## 1. What was wrong and what moved

The model had the STE roles swapped: `$FF8205` was `RVIDBHL` (base low) and `$FF820D` was `RLOCL`
(line offset). The STE map (EmuTOS `bios/screen.h:23-25`, `bios/screen.c:914-931`; Hatari
`src/video.c:5081-5108, 5158-5205`, `ioMemTabSTE.c:92-100`; Steem
`steem/headers/device_map.h:66-69`, `iolist.cpp:224-228`; and the repo's own
`design/subsystems-spec.md:45`, `research/gst-shifter-implementation.md:257-259`) is:

| address | role on STE |
|---|---|
| `$FF8201` | video base high (A23–A16) |
| `$FF8203` | video base middle (A15–A8) |
| `$FF8205` | video counter high (writable on STE) |
| `$FF8207` | video counter middle (writable on STE) |
| `$FF8209` | video counter low (writable on STE; A0 ignored by the word fetch) |
| `$FF820D` | video base low (A7–A0, bit 0 ignored); writing `$FF8201`/`$FF8203` resets it to zero |
| `$FF820F` | line width |

Changes:

- `SystemControlUnit.Counters.cs`: `VideoBase` low byte reads `_regs[0x20D] & 0xFE` instead of
  `_regs[0x205] & 0xFE`.
- `SystemControlUnit.Surface.cs`: `HasReadNet` comments name the real roles (`$FF8205` counter high,
  `$FF8207/09` counter middle/low, `$FF820D` base low); `HasWriteNet` admits `$FF8205/07/09` (only the
  sound counter triple `$FF8909/0B/0D` stays read-only); `HeldAt` answers the video counter at all
  three counter addresses; `WriteRegister` writes a counter byte in place (clearing A0, as Hatari's
  `Video_ScreenCounter_WriteByte` does) and resets `$FF820D` to zero on a `$FF8201`/`$FF8203` write
  (Hatari's `Video_ScreenBase_WriteByte`).
- Witnesses that wrote base low to `$FF8205` now write `$FF820D`: `CheckPicture.cs` (including the
  non-zero `$0F8020` base), `CheckPalette.cs`, `CheckVideo.cs`, `CheckView.cs`, `CounterChecks.cs`,
  `ChipTrace.cs` (comment only; its scripted values still answer). `RegisterChecks.cs` names the real
  roles, checks the triple's reads/writes and the base-low reset, and drives the triple over the bus.
  `CounterChecks.cs` reads the high byte too and adds the counter-write row.
- `design/system-control-unit.md` §15 records the correction in place.
- **#340 did not fix it:** PR #346's own record (`the-st-340-after-the-oracle-sweep.md` §2.3) lists
  the `$FF8205/07/09` roles as a named residual disagreement, not changed. The branch was later
  rebased by merge onto `08b3784` (which contains merged PR #346 and the `#340` follow-up
  `d4f0272`); the only conflict was `tools/validation-harness/ChipTrace.cs` — upstream's byte-step
  writes for `$FF820A` were kept and this ticket's `$FF820D` comment was kept on its own line.
  `check-io-widths`, the `#340` goldens and the `#340`-blessed folds all pass after the merge.

## 2. Red-first and witnesses

Reverting only `VideoBase`'s low byte to `_regs[0x205]` in the worktree (then restoring it) gives:

- `check-counters` — `counters FAIL — 3 assertion(s)`: the first display line expected `$067840` and
  read `$067800`; two lines later expected `$067980` and read `$067940`; the blank line above the
  display expected `$067840` and read `$067800`. The existing `BaseLow = 0x40` three-latch witness is
  the ticket's non-zero base-low witness.
- `check-scu-registers` — `scu-registers FAIL — 2 assertion(s)`: `VideoBase = $123400` after writing
  `$FF8201/03/0D = 12/34/56`; the bus triple read `$FF8205/07/09 = 12/34/00` for base `$123456`.

After the fix:

- `check-scu-registers` — 21 ok, PASS; `check-counters` — 11 ok, PASS; `check-picture` — 21 ok,
  PASS; `check-palette` — 13 ok, PASS; `check-video` — 32 ok, PASS; `check-scu-trace` — 9 ok, PASS;
  `check-mfp-trace` — 9 ok, PASS; `check-view`, `check-bus`, `check-ste-identity`, `check-blitter`,
  `check-gpip-port`, `check-boot-image` PASS. Those checks changed no scripted golden.

## 3. Gate and folds

- `scripts/validate.sh` on the pre-merge code `ece4d35` (stamp `runs/20261215T215639Z`):
  **1759 ok / 1 FAIL**, the single FAIL being G8 — `7.11 ms a frame of 20.03 (budget 7.00, 6.81 on
  the desktop), n 1254, 38154.8 pops a frame (2.48 a bus cycle)`. A quiet re-run on the branch
  (`boot --frames 1400`, Release) read `7.13 ms`, desktop 6.96, same `pops_per_frame = 38154.8`; the
  unchanged parent `aa11fe0` measured on the same host read `7.04 ms` (desktop 6.34, pops 38154.8),
  also red against the absolute budget.
- Final merged tree `a3465e0` (`origin/main` `08b3784`, including #340/#346): `scripts/validate.sh`
  stamp `runs/20261215T222233Z` = **1786 ok / 1 FAIL, G8 only** — `9.93 ms a frame of 20.03 (budget
  7.00, 7.18 on the desktop), n 1254, 38154.8 pops a frame` (loadavg ~1.9 during the run; the
  sibling session `/opt/data/the-st-wt/349-io-poll-suite` was running `check-disk-mediach` at the
  same time). `pops_per_frame` is unchanged to the digit; `#340`'s own gate on the same host read
  6.50 ms. All non-G8 rows are green.
- Folds in Debug `boot --frames 1400` on the merged tree `a3465e0` (the #340/#346 blessed pair):
  - colour: digest `6ab59f69dbd15f374b832318cc058d0c6a5dcd9531727fd20fab25ef96630269`, stream
    `ba2b2d98a9336a5ed6e321f36587fdc322e03c2782c7f4d49792a8cb3cb49560`, desktop 864 — **identical
    to the `scripts/cpu-shape-check.sh` constants**.
  - mono: digest `a7714bb58d7f75cbb833b5766f22de67ff553379b3fb1c9244cd39b272e6e047`, stream
    `1fd9b6fd7c967d6387e24e70e42909da634907ce7b96fa7d8998e409e8b8b0c5`, desktop 929 — **identical**.
  - The pre-merge `aa11fe0` pair (`e61178aa…`/`9801f85c…`, mono `4e1e8334…`/`088a7622…`) was
    the pre-#340 pair; #340's own bless moved it. No additional fold blessing is owed by #341;
    `scripts/cpu-shape-check.sh` was not edited.
- On the merged tree (`a3465e0`, including #340/#346): `check-scu-registers`, `check-counters`,
  `check-picture`, `check-palette`, `check-video`, `check-scu-trace`, `check-mfp-trace`,
  `check-io-widths`, `check-gpip-port`, `check-sound`, `check-blitter` and `check-bus` pass; the
  scripted `ChipTrace` `$FF820D` 01/02/00 writes and read answer the same byte (base-low latch), so
  `check-scu-trace`/`check-mfp-trace` pass against the new `main` goldens. `check-io-widths` PASS
  (24 assertions, 9 named divergences).

## 4. Ticket checklist

- [x] `VideoBase` uses `$FF820D` for A7–A0; `$FF8205/07/09` all answer the running counter and STE
  writes update the counter; writing `$FF8201/03` resets `$FF820D`.
- [x] Every witness listed above writes base low to `$FF820D`; `RegisterChecks` describes the real
  roles; `design/system-control-unit.md` and `Check*.cs` comments corrected.
- [x] A non-zero base-low witness fails on the old code and passes on the fix.
- [x] `scripts/validate.sh`: 1786 ok on merged `a3465e0` / one inherited G8 host row (branch and
  parent over the absolute budget with identical pops; the sibling `349-io-poll-suite` was active);
  boot/picture folds re-checked and equal to the #340-blessed constants.

## 5. Commit

- `ece4d35` — `fix(scu): STE video base is $FF8201/03/0D, counter is $FF8205/07/09 (#341)`.
- `a3465e0` — merge of `origin/main` (`08b3784`) into the branch; resolved the `ChipTrace.cs` conflict
  by keeping upstream's byte-step `$FF820A` writes and this ticket's `$FF820D` comment.
- The record and its sync copy follow on the branch; PR **#352** is open against `main`.

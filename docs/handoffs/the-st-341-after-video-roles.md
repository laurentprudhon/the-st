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
  the `$FF8205/07/09` roles as a named residual disagreement, not changed.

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

- `scripts/validate.sh` on `ece4d35` (stamp `runs/20261215T215639Z`): **1759 ok / 1 FAIL**, the single
  FAIL being G8 — `7.11 ms a frame of 20.03 (budget 7.00, 6.81 on the desktop), n 1254, 38154.8 pops
  a frame (2.48 a bus cycle)`. A quiet re-run on the branch (`boot --frames 1400`, Release) read
  `7.13 ms`, desktop 6.96, same `pops_per_frame = 38154.8`. The unchanged parent `aa11fe0` measured on
  the same host on the same afternoon read `7.04 ms` (desktop 6.34, pops 38154.8), also red against
  the absolute budget — the inherited host row, not a machine-count change; the pop count is unchanged
  to the digit. All non-G8 rows in the stamp are green.
- Folds in Debug `boot --frames 1400` (branch `ece4d35`):
  - colour: digest `e61178aa51aa31341edceb8ab2d97d7533b57fef527e3effecedac2d9307f4d2`, stream
    `9801f85ce097109a69581cd34b83f238817befe81f06a3e2602125454a81cfca`, desktop 864 — **identical
    to the `scripts/cpu-shape-check.sh` constants**.
  - mono: digest `4e1e83346cc8be58c16df6fb691269a7d260b5736c36571f25cc717859aca840`, stream
    `088a76226b09eb8d517fe8cb250c1c4409eab75905a54a08e9b92477e42acf1a`, desktop 929 — **identical**.
  - No fold blessing is owed; `scripts/cpu-shape-check.sh` was not edited.
- `check-scu-trace` and `check-mfp-trace` pass against the committed goldens; the scripted `ChipTrace`
  sequence's `$FF820D` 01/02/00 writes and read answer the same byte (base-low latch), so its golden
  is unchanged.

## 4. Ticket checklist

- [x] `VideoBase` uses `$FF820D` for A7–A0; `$FF8205/07/09` all answer the running counter and STE
  writes update the counter; writing `$FF8201/03` resets `$FF820D`.
- [x] Every witness listed above writes base low to `$FF820D`; `RegisterChecks` describes the real
  roles; `design/system-control-unit.md` and `Check*.cs` comments corrected.
- [x] A non-zero base-low witness fails on the old code and passes on the fix.
- [x] `scripts/validate.sh`: 1759 ok / one inherited G8 host row (branch and parent both over the
  absolute budget with identical pops); boot/picture folds re-checked and unchanged.

## 5. Commit

- `ece4d35` — `fix(scu): STE video base is $FF8201/03/0D, counter is $FF8205/07/09 (#341)`.
- The record and its sync copy follow on the branch; PR opened against `main`.

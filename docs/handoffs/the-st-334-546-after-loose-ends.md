# #334, #335, #415, #546 — after-record: the loose ends after the sittings

> **Record written 2026-12-26 on the batch branch `334-546-loose-ends` `5bdd144f`** (PR #608, host
> `7aecd6e9d21c`), for the brief `docs/handoffs/the-st-334-546-loose-ends.md` (merged `2158e5d8`,
> PR #600). The graded tree is `5bdd144f`: `b6d8965d` (#546), `6aa08d5a` (#334), the docs commits
> `cf1cba1d` and `6cba34d1`, merged with `origin/main` `7ed16f55` (carrying `#556`, `#602`, `#557`,
> `#588`'s `#599` fix, `#606`, `#604`, `#558`, `#614`, `#559`, `#618`). Graded by `scripts/validate.sh`
> (`runs/20261227T090358Z`: **3147 ok, 1 FAIL** — `G8` at 12.56 ms of 20.03 against the 11.50 budget,
> the box's reading at load 2–3; the `volume` row is green, `check-volume` 64 ok). This record and the
> closing brief were the docs commit above the graded tree; the merge is `e5dce9c0` (PR #608, on
> `823979c1`), where the fold pair and `check-volume` 64 ok were re-proved (colour `82335cea… /
> 8c4f675e… / 1121`, mono `12c25539… / 7ab87ff8… / 1191`). `src/TheST.Machine` moves 13 lines on `5bdd144f` (`#588`: `CpuView.cs` 10,
> `M68000.Debug.cs` 3 — the debugger's next-instruction view, not the boot): the folds were re-proved
> on `5bdd144f` (below).

## What landed, per ticket

| ticket | outcome | commit |
|---|---|---|
| **#546** | fixed: both Hatari drivers arm the ladder one rung per debugger confirmation (`ArmPacer` / `arm_ladder` in `hatari-oracle.py`, used by `hatari-shots.py`; `arm-failed` + exit 4 on a refusal or a 5 s unconfirmed rung); `design/machine-debugging.md` §4.3/§4.3b | `b6d8965d` |
| **#334** | fixed by the owner's revised ruling (below): TOS 1.62 images upload into the same store as the disks, are sniffed by signature (`60 2E 01 62`, 262 144 / 262 145 B), spooled as `tos`, listed in the `images` selector — never in the `store` listing; `disk-insert` refuses them; `--tos-dir` stays beside the store | `6aa08d5a` |
| **#335** | closed, no commit | — |
| **#415** | closed as answered, follow-up filed (#603) | — |

## The two rulings, and where they moved the brief

- **Q1 (#334)** was answered by the owner in *two* steps: first option (1) of the ticket's three
  (a default directory), then corrected in the same session to **the store route** — *"use the same
  disk images store as for the games: tos images should be uploaded by the user if they have them via
  the exact same interface as games, except they should be detected as tos images through their
  signatures and displayed in the tos dropdown and not as a disk to insert in the floppy disk
  drive"*. The brief's A3 (a remembered `<store>/shell.json`) was **not** built.
- **Q2 (#415)** was answered first as "keep the tube's geometry", then clarified: *"when i said i want
  to keep the tube ratio, i meant emulating as closely as possible the original atari color and mono
  monitors: we must scale the host rendering to match as closely as possible the original screen
  rendering. maybe it is already the case, but i want to check based on our research in the repo and
  info you could find or measure on the internet"*. The check found it is **not** the case: see
  "What moved beside the tickets" and #603. The premature "ruling stands" commit was dropped.

## Witnesses

| witness | before | after |
|---|---|---|
| `python3 scripts/hatari-oracle.py --self-check` | 22 ok | **32 ok** (+10: 80-rung command order, `:1` only on hit 1, the #544 85-rung parse, one send per confirmation, `> b pc` echo is not a confirmation, walking confirmations, stale pre-arming ERROR ignored, bounded wait naming the rung, ERROR abort naming the rung) |
| `check-probe` (runs the self-check) | 49 ok | 50 ok (unchanged rows plus the inbound's one) |
| live #544 ladder (`hatari-shots.py --break-pc 0c3062 --hits "$(seq -s, 3285 10 3545),$(seq -s, 2235 10 2805)"`) | 40 of 80 shots, timed out | **85 shots, `timedOut` false, `swapped` true, 197.7 s**; `hatari.log`: 85 `CPU condition breakpoint` lines, 85 `> b pc` echoes, one `ERROR:` (the joystick at line 1) |
| `check-spool` | 58 ok | **64 ok** (+6: `tos` spool from signature; `store` omits it; `disk-insert` refuses it; 262 145-B dump with the 0xFF / without; TOS-headed bound sentence; `byFormat` `tos` 262 145) |
| `check-boot-image` (no flag / `--tos-dir /opt/data/cache/tos162-owner`) | 21 ok (2 skipped) / 23 ok | **27 ok / 29 ok** (+6: empty store names the store; upload → `tos` entry; `images` projection lists TOS UK in the accept-list's language; stored bytes in the entry; `boot-image` + `power on` → ROM bytes equal; refused image listed with its sentence, no spool path) |
| `check-serve` (real shell) | 12 ok | **20 ok** (+8: a second shell on a fixture store + accept-list; a page uploads the synthetic TOS in 48 KiB chunks; the same shell's `images` lists it available; `store` has 0 rows; `disk-insert` refuses it; `boot-image tos162-uk` takes it and `machine-identity` reads TOS 1.62) |
| `check-volume` (the merged tree) | crash at `CheckVolume.cs:489` (#599) | **64 ok, PASS** (the `#588` fix `b365462c`) |
| `check-trace` / `check-geometry` / `check-seam` / `check-host-loop` | 1 / 48 / 23 / 27 ok | 1 / 48 / 23 / 27 ok (unchanged); `check-spool` 66 ok (its 6 new rows plus the inbound's) |
| #335 boot verdict, re-taken (Release, `boot --frames 14000 --floppy …/79c2d1d15e908ed2.stx --ring --peek 7c:8`) | ticket (2026-12-14): hang `pc=00007c` `60fe`, vectors at 0x7c | **never desktop**, `pc=e13ca2`, `cpu_state=running`, `instructions=7 415 507`, `disk_commands=30`, `_nvbls=8`, `_gl_apid=00000000`, `peek 00007c = 00E00C1A 00E006A0` (EmuTOS's own vector); ring idles in `_stop_until_interrupt`/`_bconstat2`/`_bconin2` with FDC reads every ~625 frames. 101 commits touched `src/TheST.Machine` since `e6869d4`, so the protected loader's path moved; the verdict is unchanged (image fails in Hatari/Steem too) |

`check-layers.sh` PASS; `src/TheST.Machine` moves 13 lines on `5bdd144f` (#588's debugger view);
the folds are unmoved.

## Folds (Debug `boot --frames 1400`, graded tree `5bdd144f`)

- colour: `82335cea… / 8c4f675e…`, desktop 1121, pops 68 251.5, batches 58 633 305, instructions 17 103 054, bus cycles 40 487 532
- mono: `12c25539… / 7ab87ff8…`, desktop 1191, pops 73 460.0, batches 65 016 066, instructions 17 802 497, bus cycles 42 175 417

Both pairs equal `EXPECT_DIGEST`/`EXPECT_STREAM`/`EXPECT_DESKTOP` and `EXPECT_MONO_*` in
`scripts/cpu-shape-check.sh` — no bless owed.

## The gate

`scripts/validate.sh` on the clean tree at `5bdd144f`, stamp `runs/20261227T090358Z`:
**3147 ok, 1 FAIL** — the one red row is `G8` (12.56 ms of 20.03, budget 11.50, 11.13 on the desktop),
the box's reading while sibling sessions held it: load 1.3–5.6 through the run; the same row read
10.97 ms in stamp `runs/20261227T000139Z` on the same machine code at load ~1.2; this tree read
12.68 / 12.76 ms (load 3.3–3.7), 12.25 ms (load ~2.1) and 12.40 ms (load 2.1) isolated; and the parent
`origin/main` `7f937f10` read 11.89 ms at the same load — the series is the box's, not the branch's.
Every other row is green, `volume` included: `check-volume` **64 ok, PASS** (the `#599` fix
`b365462c`, merged on `main` via `#588`).

Before the `#599` fix reached the branch, the stamp `runs/20261227T000139Z` (tree `88f43001`) read
3145 ok, 1 FAIL — `volume` (`check-volume` crashed at `CheckVolume.cs:489`, `Unhandled
System.ArgumentOutOfRangeException`, exit 134), reproduced on `origin/main` at `cf2bf547` and
`7f937f10` (comment on #599). The intermediate stamp `runs/20261227T075519Z` (tree `1366d166`, after
merging `#588`) read 3145 ok, 1 FAIL — `G8` at 12.75 ms, `volume` green.

Inbound while the PR was open: `#556`, `#602`, `#607`, `#588` (its `#599` fix), `#606`, then `#604`,
`#558`, `#614`, `#559`, `#618` landed on `main` (to `7ed16f55`); the branch merged them as
`1366d166` and `5bdd144f`, disjoint from this batch's files and with no `src/TheST.Machine` line of
their own (except `#588`'s debugger view), and the fold pairs and every count above were re-taken on
`5bdd144f`.

## What moved beside the tickets

- **#603 filed**: the monitor geometry does not match the original monitors. The spec's *display
  size / display area* is the active picture (SC1224: 640×200 = 216×160 mm on a 240×180 glass;
  SM124: 640×400 = 210×130 mm → PAR 0.844 / 0.422 / 1.010 — hatariB derives the same from the same
  manuals), while `MonitorGeometry` spreads those mm over the whole raster (blanking included):
  PAR today 0.825 / 0.413 / 0.903, the picture drawn at 62.5% × 63.9% (colour) and 71.4% × 79.8%
  (mono) of its real size. The correction rule and the open window choice are in the ticket; the
  successor brief is `docs/handoffs/the-st-603-monitor-geometry.md`.
- **#599** (a sibling's filing): the inherited `check-volume` crash — confirmed here on `cf2bf547`
  and `7f937f10`, fixed on `main` in `b365462c` via `#588` (`7e24e52e`); green here as `check-volume`
  64 ok.
- **#415 closed as answered** (his words + the measurement comment), pointing at #603.
- **The brief's A3 (shell.json) was superseded by the owner's store ruling** and not built; the
  A4 ruling sentence was dropped when Q2 was clarified.

## Traps that were real

1. The Debug harness cannot finish a 14 000-frame boot: `DigestArtifacts.Sha256` reads the whole
   `run.digest` (>2 GB) with `File.ReadAllBytes` and throws `IOException: The file is too long`.
   Use the **Release** harness for a long diagnostic boot (`digest=absent`), or a frame count whose
   digest stays under 2 GB.
2. A second shell spawned by a check must wait for Kestrel to listen: the token line is printed
   before `app.StartAsync()`, so a refused `ConnectAsync` is not retried by `Page.Greet`. A TCP probe
   loop on the port before greeting fixes it (`ServeTosImage` in `CheckServe.cs`).
3. `World.UploadWhole` in `check-spool` reused id 900 for every upload; a world that uploads twice
   got `id 900 has already completed`. It now increments (`_uploadId`).
4. The page's upload loop uses **one** upload id for all chunks; a new id per chunk is refused
   `offset … arrived first`.

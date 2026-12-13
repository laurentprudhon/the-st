# `#278` `#254` `#279` — executed and closed. What the tree hands the next sitting

**Executed 2026-12-12 on `278-mono-halt` off `main` at `c301ccd`** (this host, Release build; every
number below was re-taken there, not inherited). Three commits: `8eed48d` (`#254`, `status.cpu`),
`4fe2c17` (`#278`, the halt and row L1), `2e88af7` (`#279`, the geometry's period), plus this rewrite and
the after-record `docs/handoffs/the-st-278-254-after-the-halted-mono-guest.md`, which is the authority on
the measurements and on the two series behind G8.

The file this used to be was a program for three asks — A1 the mono halt, A2 the page's field, A3 the
frame cell. All three landed in one sitting, and the pair came out **byte-identical**: the halt was a
`STOP` path in the core, it happened after the blessed bar, and no bless was owed.

## §1 — what the tree hands you

| the mechanism | where it is now |
|---|---|
| **the halt** | `M68000.Run` no longer runs the instruction boundary's `CheckInterruptAsync` after a `STOP`: a stopped part answers only in `WaitForStop`, which samples `INL` four clocks later, frames `_au` (the `STOP`'s successor) and clears `_stopped` first (`4fe2c17`, `src/TheST.Machine/Cpu/M68000.cs`). The mono guest retires 8 378 283 instructions to frame 1 600 and ends in the AES's wait loop (`e13ca2`). |
| **the liveness row** | **L1** (`design/validation.md`): `boot` classifies every frame after the desktop (`cpu_state`, `stuck_frames`), prints the row and gates its exit code; `scripts/validate.sh` runs the SM124 at `--frames 1600 --keep-frames` in **Release** (11 s) and asserts no stuck frame, ≥ 8 000 000 instructions, and `_frclock : vbl` in 0.99–1.01. Red at 157 stuck frames on the unfixed core. |
| **the part's own answer** | `M68000.Emulator.Stopped` (the `STOP` latch — **not** `Halted`, which is the pin) and `ActivitySince(instructionsBefore)`; the rule is `CpuActivityRule.Of(retiredSomething, stopped, halted)` — **counter first, latches second**, which is the order that makes `stuck` reachable at all. |
| **the page** | `status.cpu` = `running`/`stopped`/`stuck` (`Projections.StatusJson`, `MachineHost.Activity`, one frame's window a tick); `ui/main.js` prints it in the track cell instead of letting `pictureFrame` imply liveness. |
| **the frame cell** | `ScreenGeometry.FramePeriodMs(raster)` (20.032 colour, 14.028 mono) rides `screen-geometry` (`2e88af7`), so the page's `?? 20.032` fallback is never taken and the SM124's cell reads 14.0 ms. |
| **the rows** | `check-seam`: the field on the wire over its recorded session, plus the rule's six cases (including `0 instructions, STOP held: stuck`). `check-geometry`: both periods, the 70.03 % a mono frame reads against the colour period, and that the period follows the window's own raster. |
| **the bench** | `tools/cpu-dissection/CpuDissection.csproj` links `src/TheST.Machine/CpuActivity.cs` — a root vocabulary file the CPU's sources now name, so the bench's generated variants compile (`8eed48d`). |

The bar as it stands, stamped: corpus **317 500 / 317 500** and both folds **`a92b5f47…` /
`53ce4ce5…`** (desktop 789) and **`c53961fa…` / `2f53134c…`** (desktop 780) in
`runs/20261212T185540Z` — unmoved, so `#238`'s bless stands; interface `cpu-surface` frozen,
`0 findings in 14 file(s)`, `gen.py` + Release build ok. The one red is G8's *absolute* half
(`runs/20261212T182908Z` 8.22 ms, shape check parent 7.66 vs child 7.51), on a host another session was
using — the parent alone reads 8.32 ms at the same workload, and the record keeps both series.

## §2 — the residue, and whose it is

- **The mono fold's bar** is still `--frames 1400` with the settle cut, so it ends near frame 930: after
  this ticket it is correct, and it still cannot see a halt at ~1 450. L1 covers that class headlessly.
  Re-blessing the fold at 1 600 frames is the owner's and nothing here asks for it.
- **`G6` on the SM124** is red by construction: `_frclock` advanced by `N` ± 1 over `N` *harness* frames
  is the 50 Hz raster's arithmetic, while the SM124 fits 1.4269 VBLs a frame. L1 carries the tube-free
  ratio; re-cutting G6 for a second tube is nobody's ticket yet, and the mono fold never runs it.
- **The page's drive audio** still gates on a published frame (`syncDrives`' 1 s watchdog) rather than
  `status.cpu`. Nobody has asked for it; `#254`'s field is on the wire for the day somebody does.
- **`#283`** (a demo or a game drawing through `NFSR` with `SKEW ≠ 0`) is unchanged and stays a
  *condition*: it needs an artifact before it is a sitting.

**Next sitting:** the page/disk queue — and a sibling session has already filed both briefs for it while
this one ran (`docs/handoffs/the-st-266-269-the-four-page-doors.md` and
`docs/handoffs/the-st-261-264-the-tone-the-store-the-pads-the-keys.md`, landed in `#286`/`#288`), so take
those, not a new one. `#283` when its artifact turns up.

# the-st — #140 after the landing: the device answer is in, and two decisions are the owner's

**Repo**: `/opt/data/the-st` (clone of `github.com/laurentprudhon/the-st`) — `date -u` at verification
**2026-12-01 22:55 UTC**. **The work is on the branch `140-device`, pushed, tip `ff6a5a3`**, nine commits,
working tree clean. **It is based on `9383989`, and `main` has moved twice under it** (another session's `#94`
pass, `#142`'s decode, ADR 0017): main's tip is `5a3ae96` and its pair is **`d8fd571c…` / `3dbfa0ed…`**, not
the `9237fee6…` this branch was cut from. **The rebase is not done and its conflict is real**
(`scripts/cpu-shape-check.sh`): the pair must be re-measured *on the rebased tip* before anything merges, the
way `#94`'s was (`410be53`). Every number in this file and on #140 is that pre-rebase tree's.
**Ticket**: [#140](https://github.com/laurentprudhon/the-st/issues/140), `wayfinder:task`, **open — the landing
is done and posted; two things are the owner's and neither was answered when this file was written** (a
`clarify` timed out). It blocks `#137`'s second half, and that blocker is **gone**.
**Session type**: a build (autonomous), one ticket, three slices as its body asked — but **A1 was built,
measured and reverted**, and the record says so.

---

## 1. What landed (eight commits on `140-device`)

| commit | what |
|---|---|
| `fb076ca` | **the ACSI face** — `$FF8606` bit 3 (`HDCS`) selects the port at `J301` instead of the WD1772 |
| `0236c1b` | **`GPIP5` and the read-multiplexer** — `_r[0x01]` the latch, `_inputs` the buffers, `LineLevels()` the mux, `FDINT` armed and driving the pin |
| `0a607cd` | the four witness goldens, re-blessed with their summaries |
| `6469c71`, `8220505`, `ea777ad`, `27ac467` | the record: the six files that quote the pair, the gate's boot row 800 → 1 400, G5's rate window, `cpu-shape-check`'s parent-harness fallback |
| `ffcb34c` | the ACSI face's status row, staged so it can fail |

The gate: `bash scripts/validate.sh` on `27ac467` — **689 rows, one red**: G8 10.98 ms at n 799 (host load
1.22), log `runs/20261201T223413Z`. Everything else green, the boot included (desktop at 1 123, G5 six rates,
G6 150/150, G3 silent).

## 2. The two decisions that are NOT this session's

1. **The pair.** `boot --frames 1400` (the canonical command is longer because an honest boot is), digest
   `f59fc824…`, stream `7fa731ad…`, desktop text first executed at **frame 1 123** (was 602), 8 751 322
   instructions (4 151 993), 30 274 560 digest words (15 299 269), 40 487.4 pops a frame (34 335.2). Posted on
   #140, in full, **before the push**, as the ticket requires. The six files carry it as *measured, awaiting*.
2. **G8's red row.** Re-run on a quiet host (load 0.14–0.99, three interleaved pairs): parent
   9.96 / 9.38 / 9.22 ms, child 11.08 / 10.06 / 10.19 — **median delta +0.97 ms** against the +0.3 bar and a
   median child of **10.19** against 10.0. (The first series, 10.48/9.73/9.91 vs 10.94/10.53/10.55, median
   +0.64, was taken under load and is the flattered one; the gate's own row read 10.98 at load 1.22.) The
   cause is the guest's work, measured: **pops track bus cycles at a fixed 2.46–2.49 in both trees**, so the
   +6 152 pops a frame are the guest's +2 625 bus cycles a frame — ~1 300 poll iterations of
   `while (hz_200 < next)` reading `GPIP`. The bar was set on a boot that ended on the desktop; whether it is
   re-cut, kept and the overrun ticketed, or something else is the owner's call. **Do not soften it silently.**

## 3. The trap this ticket is made of (read before touching any of it)

- **The FDC's empty-drive hang is right, and the ticket's A1 was wrong.** TEAC §12.2(1), Hatari's
  `"will wait forever"` note and the 2026-11-28 ruling all say a search on a drive with no media never
  completes, and TOS's `timeout_gpip` ends the poll. Making the part *refuse* (Record Not Found at four
  nominal revolutions, 800 ms) was built and measured: TOS retries a refused read six times where it abandons
  a timed-out one, and the desktop moved **1 123 → 1 395** with 4.8 s stalls at `e0a2c0`. Do not re-land it.
- **The masked defect was `HDCS`.** `$FF8606` bit 3 was ignored, so the ACSI probe's CDB bytes executed as
  floppy commands (`X window w $0080 mode=$0088` → Read Sector) and the controller was left BUSY. That is what
  `disk_fdc_ignored` was counting (89 → 0). The trace that shows it: log `Execute`/`Accept` with the mode word.
- **The boot's polls move the witness.** An honest poll reads `GPIP` while it waits, so the MFP wakes twice as
  often (41 217 → 82 962 over 100 frames) and the SCU's `reason` column follows. Four goldens re-blessed; the
  re-bless is idempotent (`mfp-scripted` 0 moved on the second pass).
- **G5's rate window is fragile at the desktop's own frame.** On the frame the desktop's text is first
  executed the AES is still painting and the last probe is still running: 3 990 groups and 399 DE records a
  frame there, 4 000/400 a hundred frames later. The window now starts 100 frames in.
- **`cpu-shape-check` cannot build the parent with the child's harness when a row names a new member** (ours
  names `Disk.AcsiAccesses`). It now falls back to the parent's own harness; G8 then compares the same machine.
- **This tree's harness quotes a different canonical command.** `FOLD_FRAMES=1400`, `validate.sh`'s boot row
  `--frames 1400`, `EXPECT_DESKTOP=1123`. A script or doc still saying 800 is stale.
- **Where the boot's time goes, once it is honest** (`probes.log` sampled every 25 frames, bucketed by
  symbol): `_timeout_gpip` 0 s → **11.5 s**, `clock.o`'s IKBD wait 6 s → 6 s, `_stop_until_interrupt` 4.0 →
  3.5 s, `_acsi_request_sense`/`_send_command` 0 → 1.0 s. The 11.5 s is ~7 reads of an empty drive at 1.5 s
  (motor on). **A blank diskette in A: moves the desktop 1 123 → 787** (–6.7 s) and leaves the FDC `idle`;
  one *drive* would only save B's BPB read (~1.5 s), and the model cannot express "no drive B" at all
  (`Track0 => _track == 0`).
- **G5 read 3 990 groups / 399 DE in the diskette run, with real DMA bursts running** (4 000/400 in the
  burst-free canonical run). One display line's worth per frame, lost while the SCU performs bursts — a
  machine question for the SCU campaign, filed rather than explained. It is why the diskette measurement's
  `g5` is red while its numbers are sound.
- **The corpus is not in this worktree** (`tests/680x0/mame` is git-ignored): `cpu-shape-check`'s corpus row
  reads "not run" — quote the closed 317 500 / 317 500 from `main` rather than re-running it here.

## 4. What #137 gets

The port's second half is landed (`0236c1b`) and its blocker is gone: `#137` can close on the design text
(`design/timers-and-events.md` §7 is rewritten as landed, `design/chips-silicon.md` §4.3 carries the
correction) unless the owner wants its own commit.

## 5. The finish, exactly

1. The owner's word on the pair → write it into `tests/680x0/FINDINGS.md`'s #140 paragraph (it already says
   *"measured and posted on #140, and the blessing is the owner's"*), `design/chips-silicon.md` §4.3,
   `design/cpu-silicon.md` §6/§7, `docs/adr/0015-the-core-is-the-silicon.md`, `design/system-control-unit.md`
   §17 — all of them already carry the numbers, only the word is missing.
2. The owner's word on G8 → either the row's definition in `validate.sh` and `scripts/cpu-shape-check.sh`, or a
   ticket for the overrun with both series quoted.
3. **Rebase `140-device` onto `main` first** (the only conflict is `scripts/cpu-shape-check.sh`'s
   `EXPECT_*`; take main's, then replace with the re-measured ones), rebuild, and re-measure the canonical
   `boot --frames 1400` **and the four witness goldens** — `main`'s `#142`/ADR 0017/`#94` placements are in the
   CPU's path, so the bytes will move again, and the movement #140 asks the owner to bless is the *device
   answer's*, not these exact bytes. Then merge, close #140, and one line in #131's *Decisions so far*.
4. `#137`'s closure, and `#130`'s row 5 loses `GPIP5` from its open half.

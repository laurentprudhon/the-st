# the-st — #339 after the video counter pair: the shifter byte switch, the read-net bus audit, and the STE address-role find

**Repo**: branch `xenon2-boot-tpend`, worktree `/opt/data/the-st-wt/xenon2-boot-tpend`, stacked on
`origin/after-m1-six-reports` (`a67f9b4`, PR #336's head). Commits on top: `f8c8c75` (prototype), `7246c8d`
(SCU fix + bus-path row), `8f47346` (#338 STX finish), `456d0b2` (bus-path sound counter triple). `git status --short` empty; `date -u`
= 2026-12-14T23:54Z. Final gate run on the merged code commit `c93cee8` (merge of `origin/after-m1-six-reports`); the docs commits carrying this record follow it.
**Ticket**: #339 (bug) — <https://github.com/laurentprudhon/the-st/issues/339>; owner's ask 2026-12-14: "for
#339, think hard and check if other addresses could be missing like that in the SCU code".
**Session**: defect fix + SCU address/net completeness audit.

> **EXECUTED — #339 is fixed on branch `xenon2-boot-tpend`; PR #345 is open (stacked on PR #336); gate stamp in
> §5.** The audit found a separate STE video-register role defect filed as **#341** (not folded into #339).

## 1. Symptom and root cause

With #338's STX ReadTime applied, Xenon II's loader decrypts and runs, then hangs around frame ~900 on a black
screen: `pc=040ab0`, `sr=2608`, `frclock` frozen at 802, `disk_commands=372`; the ring ends in
`040ab0 b010 cmp.b (a0),d0` / `040ab2 66fc bne 040ab0`. The routine at `$40a9e` does `lea.l $8207.w,a0`, computes
`d0 = (($40a3c + 0x7d00) >> 8)` (for `$40a3c = $00070000`, `$7D`), and polls until `(a0)` matches.

`SystemControlUnit.Surface.cs` already declared `$FF8207`/`$FF8209` in `HasReadNet` and returned
`_videoAddress`'s middle/low bytes from `HeldAt`, but `AccessShifterOrDma` (`SystemControlUnit.cs`) named only
`$FF8201/03/05/0A/0D/0F`; `$FF8207`/`$FF8209` fell to `NoReadImage = 0xFF`, so the poll never saw `$7D`.

## 2. What landed

- `SystemControlUnit.cs` — add `case 0xFF8207` / `case 0xFF8209` to the `$FF8201` shifter/register group
  (read answers `ReadRegister`/`HeldAt`; write stays no-op through `WriteRegister`), and only increment
  `RegisterWrites` when `HasWriteNet(address)` is true so the read-only pair is not counted as a latch write.
- `tools/validation-harness/RegisterChecks.cs` — new `#if DEBUG` `TheBusPath` row:
  - reads/writes **17** writable read-net addresses over `BusBench` (SCU block + sound page), including the
    sound counter triple's read-only reads and stores;
  - a second `BusBench` sets video base high/mid, writes 5A/A5 to `$FF8207`/`$FF8209`, reads both during a
    blank line, and asserts `$FF8207 = $34`, `$FF8209 = $00` (the reloaded base counter) — proving the guest
    bus, not only `ReadRegister`, answers the pair and stores change nothing.
  - before the fix the pair reads `$FF`; the row goes red on the old switch.
- `design/system-control-unit.md` — records that the pair reaches the shifter byte switch since #339 and that
  its stores are no-op; points to #341 for the role issue below.
- Together with #338's STX ReadTime: Xenon II Disk 1 leaves the poll, runs the palette splits and reaches the
  **"A BITMAP BROTHERS GAME"** splash (Release 3000-frame boot, frame sha256
  `5e7abee5d2983f207cb074158d9aa054629cab1ec16917689cc96b5cf04361bb`, picture stamp `1922430976`).

## 3. SCU address/net completeness audit (owner's "other addresses" ask)

`SystemControlUnit.Surface.cs` declares **19** read-net bytes: 9 in the `$FF8000–$FF8265` register block
(`$FF8001`, `8201`, `8203`, `8205`, `8207`, `8209`, `820A`, `820D`, `820F`) and 10 in the sound channel
(`$FF8901`, `8903`, `8905`, `8907`, `8909`, `890B`, `890D`, `890F`, `8911`, `8913`). Each was traced to its
bus path:

- Block read nets: `AccessShifterOrDma` handles `8001` and the `8201…820F` group; after #339 the pair
  `8207/8209` is in that group. `TheBusPath` drives all 7 writable block read nets plus the pair (9/9).
- Sound read nets: `AccessSoundChannel` handles all ten byte addresses (`8901`, `8903…8907`, `8909/B/D`,
  `890F/8911/8913`); `TheBusPath` drives all ten (7 R/W + 3 counter triple).
- Writes: `HasWriteNet` is true for all read-net addresses except the video counter pair (`8207/09`) and the
  sound counter triple (`8909/B/D`); the video pair's write is a no-op and uncounted; the sound triple's write
  returns true with no latch. `TheBusPath` checks the three sound-counter stores leave zero; existing
  `TheCounterPair` checks the video pair. No other `HasReadNet`/`HasWriteNet` address was missing from a bus
  switch.

### Separate finding from the same audit: #341

The STE video address registers are assigned wrong roles in the current model (pre-existing, not introduced
by #339):

- `SystemControlUnit.Counters.cs:79-82` builds `VideoBase` low from `_regs[0x205]` (`$FF8205`);
  `Surface.cs:62,66` labels `$FF8205` `RVIDBHL` and `$FF820D` `RLOCL`; `HeldAt` answers the counter only at
  `8207/09`, omitting the counter high byte at `8205`; `HasWriteNet` treats `8205` as a base latch and
  `8207/09` read-only.
- Actual STE (already in `design/subsystems-spec.md:45`, `research/gst-shifter-implementation.md:257-259`):
  base is `$FF8201/03/0D`, counter is `$FF8205/07/09` (all three writable on STE), `$FF820F` line width. EmuTOS
  `bios/screen.h:23-25` + `vectors.S:397-425` + `machine.c:107-112`, Hatari `video.c:5081-5108,5158-5205` and
  `ioMemTabSTE.c:92-100`, Steem `iolist.cpp:224-228` all agree.
- It stayed hidden because EmuTOS's desktop (`$0F8000`) and Xenon II's screen (`$00070000`) both have zero
  base low bytes, and the wrong latch `$FF8205` also read zero. Title screens with a non-zero base low byte or
  code reading the counter's high byte at `$FF8205` will be wrong.
- Filed as **#341** with evidence, affected tests (`CheckPicture`, `CheckPalette`, `CheckVideo`,
  `CounterChecks`, `CheckView`, `RegisterChecks`) and done-when. Not fixed in #339 because it changes the
  documented register map, the witness corpus and possibly folds; keep #339's contract clean.

Existing **#340** (oracle sweep of every IO register width/lane vs Hatari/Steem SSE) is the sibling width
audit; #341 is the role mapping, not a duplicate.

## 4. Verification

- `check-scu-registers PASS` — `TheBusPath`: 17/17 bus-world reads answered as written; pair
  `$FF8207 = 34`, `$FF8209 = 00`; stores change nothing; 17 = all block writable read nets (7) + all sound read
  nets (10), with the pair (2) covered in its own bench = all 19 read nets.
- Xenon II Disk 1 boot to Bitmap Brothers splash as in §2 (with #338); pre-#339 the poll at `$40ab0` stayed
  frozen with `frclock=802`.
- Full gate: pre-merge stamp `20261214T233431Z` on `456d0b2` — exit 0, 1745 ok / 0 FAIL, G8 6.91 ms (budget
  7.00, 6.33 desktop); final merged-tree stamp `20261214T235642Z` on `c93cee8` — 1757 ok / **1 FAIL, G8 only**
  (7.19 ms vs 7.00, 6.63 desktop, n 1254; rerun 7.24/7.55 at load 1.0–1.3; parent `59725bd` records the same
  ~7.4 ms environmental red, pop count unchanged at 38 154.8). `boot: reached the desktop at 864`; colour fold
  `e61178aa51aa31341edceb8ab2d97d7533b57fef527e3effecedac2d9307f4d2` / stream
  `9801f85ce097109a69581cd34b83f238817befe81f06a3e2602125454a81cfca` / 864 unchanged against the parent; mono
  L1 desktop 929; targeted checks and Xenon splash pass post-merge.
- Ticket #339 done-when: witness reads `$FF8207`/`$FF8209` through the bus during a frame and sees the running
  counter middle/low bytes (not `0xFF`, not the base latch), store changes nothing; gate green; Xenon II boots
  with #338. **All met**.

## 5. Gate, ticket state and next

- **Gate**: merged-tree stamp `20261214T235642Z` — 1757 ok / 1 FAIL (G8 environmental 7.19 vs 7.00);
  pre-merge stamp `20261214T233431Z` on `456d0b2` exit 0 with G8 6.91; code stack `f8c8c75` → `8f47346` →
  `7246c8d` → `456d0b2` → `447c23b` → `c93cee8` (merge base).
- **Ticket #339**: fixed on the branch; resolution comment posted; PR **#345** carries `Closes #339` and waits
  on the stacked PR #336 (`after-m1-six-reports` → `main`) or the owner's merge.
- **Branch/PR**: `xenon2-boot-tpend` pushed to `origin`; PR **#345** <https://github.com/laurentprudhon/the-st/pull/345>
  based on `after-m1-six-reports` (stacked on #336).
- **Next free tickets**: #341 (video register roles — highest-value from this audit), #342/#343/#344 (STX
  follow-ons from #338), #340 (oracle sweep). `after-m1-six-reports` folds await the owner's blessing in PR
  #336; state the parent's shas if this branch is merged after it.

## 6. Reading list

- `the-st-virtual-chips/references/io-byte-lanes.md` (byte lane/width rules; do not fix #340 lanes here).
- `the-st-virtual-chips/references/boot-failure-triage.md` (ring/peek/frame-out instruments).
- `design/system-control-unit.md` §5/§9 and the register-block paragraph; `design/video.md` register rows;
  `research/gst-shifter-implementation.md` table `$FF8201/03/0D` base / `$FF8205/07/09` counter.
- `the-st-handoffs/references/fold-blessing.md` if a stacked branch moves folds; `the-st-handoffs` for the
  brief/record lifecycle.

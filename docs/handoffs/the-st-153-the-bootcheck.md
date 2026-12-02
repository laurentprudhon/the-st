> **EXECUTED — #153 is CLOSED**
>
> Landed on `main` by `78dc5d1` (the LOST bound) and `b6da06c` (the fidelity row). **The answer**: the
> boot *did* reach `blkdev_boot` (`bootflags` was $00 — candidate 1 false) and `bootcheck` *did* call
> `flop_boot_read`; that call returned **−2 (`EDRVNR`)** because the FDC's status after a transfer that
> served all 512 bytes answered **$84** (motor on | **LOST DATA**), and `decode_error()` reads LOST as
> `EDRVNR`. LOST was the model's own rule counting a read's two CRC bytes as bytes "nobody took", so
> every completed read answered it. The Type II/III position is now bounded by the data field, and a
> `$1234` + `bra.s *` boot sector **hangs the boot** where it used to reach the desktop at 787.
> `check-fdc` 60 → **61**, `check-disk` 51 → **52** (both rows red on `e42e822`). Gate:
> `scripts/validate.sh` PASS at `runs/20261202T234037Z` except G8 11.85 ms of 11.00 (a sibling session's
> Debug `--inject` boot on the host; three interleaved Release pairs read median parent 11.59 / this tree
> 11.64). The no-media boot is untouched: desktop 1123, pair `c637ed7a…` / `bfff33b1…` — #147's.
> **The disk map's build is complete**: a TOS disk boots, a formatted volume mounts (256 bursts / 17
> commands, desktop 701) and a real disk's `AUTO` folder runs.
> Frontier after this: `#12` (the host layer's design) and `#106` (the book's Part 1), both already free
> — no successor brief is written because neither is this map's machine work.

# the-st — next: `#153`, why the boot never reaches `bootcheck`

**Repo**: `/opt/data/the-st` (`origin/main` = the tip this file lands on; `git status --short` empty at
verification, `date -u` = 2026-12-02). Work in a worktree — another session loads this host.
**Next ticket**: **`#153`** — *The boot never reaches bootcheck: a TOS disk's boot sector is read and never
executed* (wayfinder:task, `Part of #120`; verified on the tracker 2026-12-02: **0 open blockers**, no
assignee, 0 comments). It is the disk map's last build stage: its destination's first clause — "boot a TOS
disk image on the machine" — is the one thing #127 could not meet.

## 1. The map's frontier now

- **#153** — free (`#120` sub-issue, `blocked_by` 0). This brief.
- **#12** — free; the host layer's design (a grilling ticket, another subject: display, input, audio).
- **#106** — free; the book's Part 1 (a docs campaign, not this map's machine work).
- Everything else under #120 is closed: #121–#129, #123–#126, #128/#129.

## 2. Suggested skills

`the-st-virtual-chips` (the chip discipline, `references/wd1772-notes.md` for the FDC) and
`the-st-68000-core` (the worktree, the gate, the boot pair's rules — §6 especially: what a digest does and
does not say). The ROM's own source is the primary: `roms/emutos-1.4/src/bios/{bios,blkdev,floppy,initinfo}.c`
and the symbols in `roms/emutos-1.4/etos256uk.sym`.

## 3. Paste-ready kickoff prompt

```bash
cd /opt/data/the-st && git fetch origin && git worktree add /opt/data/the-st-wt/153-bootcheck -b 153-bootcheck origin/main
cd /opt/data/the-st-wt/153-bootcheck
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
tok=$(git remote get-url origin | sed -E 's#https://x-access-token:([^@]+)@.*#\1#'); echo -n "$tok" > /opt/data/cache/scratch/ghtok
GH_TOKEN=$(cat /opt/data/cache/scratch/ghtok) /opt/data/bin/gh issue edit 153 --repo laurentprudhon/the-st --add-assignee @me
# read first: #153's body, docs/handoffs/the-st-127-the-disk-validation.md, the four ROM files above
# baseline: bash scripts/validate.sh (see §4 for the numbers), then
python3 scripts/make-tos-disk.py /tmp/tos-hang.st   # then patch its boot sector to BRA.S * (the ticket's fixture)
tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 1400 --floppy /tmp/tos-hang.st --out /tmp/hang
```

Deliver: the measured answer (which flag or error stops `blkdev_boot`), the one experiment that proves it,
and either a boot that runs the sector or a record naming the missing input. Record order: resolution
comment (result, the run states, the source line) → close → map line → stamp this file → write the
successor's brief only if one exists to write.

## 4. Environment (verified)

- `date -u` 2026-12-02; gate stamp `runs/<stamp>` of the #127 tree (`35d16e0`), quoted below.
- SDKs under `/opt/data/.dotnet` (11.0.100), no ICU (`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`), 20 cores.
- `gh` at `/opt/data/bin/gh`; the token is in the clone's origin URL (the memory note).
- The #127 checks' counts: `check-disk` **51**, `check-fdc` 60, `check-drive` 89, `check-write` 70,
  `check-cadence` 32, `check-view` 66, `check-loader` 91, `check-window` 13.
- Boot without media, Debug 1400 on the current tip: `frames_to_desktop=1123`, digest `c637ed7a…`, stream
  `bfff33b1…`, `instructions=8 751 319`, `_drvbits $03`. That is **#147's pair, awaiting the owner's
  blessing** — its handoff says so and `scripts/cpu-shape-check.sh`'s `EXPECT_*` deliberately still carry
  the parent's `4b4900b8…` / `721b7cae…` (the fold row is red on purpose). Do not "fix" it; it is not yours.
  The #127 base read `4b4900b8…` / `721b7cae…` at the same desktop frame.
- Another session may be running its own gate on this host: a red G8 is the host's load — measure the parent
  series at the same load and quote both, never soften the budget.

## 5. Facts #127 established (do not re-derive)

- **The disk path works**: a TOS-formatted 720 KB image is read through the DMA. `boot --frames 1400
  --floppy <image>`: desktop **787**, `drvbits=03`, `disk_bursts=512`, `disk_commands=30`,
  `disk_interrupts=28`, `disk_dropouts=0`, `disk_fdc_multireads=0`.
- **The 512 bursts are sixteen reads of track 0, sector 1, side 0** (32 bursts each) — the BIOS's drive
  probe. No FAT, no root, no `$9x` in any boot, with any image (a plain 720 KB volume, `jsw.dim`, one with
  a valid `$1234` checksum and `RTS`, one with a valid checksum and `BRA.S *`).
- **The boot sector's bytes never matter**: all four runs are byte-identical (`instructions=5,970,984`,
  `bus_cycles=14,388,657`, desktop 787). A run that executed `BRA.S *` could not reach the desktop.
- **The side select** is IOA0, **active low** (`ApplyBoard` was inverted and #127 fixed it; `check-disk`
  pins both states). Any new in-machine read should see side 0 for PSG port A bit 0 high.
- **The fixtures**: `scripts/make-tos-disk.py` (BPB, FAT, root, `--bootable` for a `$1234` checksum whose
  code is an `RTS`); `make-disk --sectors 11`; `DiskMedia.Formatted(sectors: n)` builds 9-sector tracks
  only (`StandardTrack`'s 614-byte pitch cannot fit 11 — the loader's per-spt row can; an 11-sector track
  read *through the FDC* is still unproven).
- **`$9x`/`$B0`** end on the DMA's terminal count and advance the sector register (a model choice;
  Hatari's loop reads to RNF). **The write direction** is built: `Disk.Supply` pulls each block through
  `SystemControlUnit.ReadDiskBurst` and feeds the data register at its instants; the 32-byte prefill is
  still the model's one FIFO (D10 open).

## 6. Stale premises this brief corrects

- The #127 handoff said "a mounted volume's FAT and root reads are multi-sector reads, so a formatted disk
  cannot boot without `$9x`". **False for EmuTOS 1.4** (§5): no FAT/root read happens at all, and no `$9x`
  ever. The boot disk's witness is the transfer, not the mount; do not rebuild the `$9x` loop to chase it.
- The same handoff's "the boot sector (TOS rejects it and goes on)" is wrong in the useful direction: TOS
  never *reads it for the checksum* — a valid `$1234` sector with an infinite loop still boots to the
  desktop. The question is the one #153 asks.
- `check-disk`'s old side-select row asserted the inverted polarity; #127 rewrote it. If a document still
  says "bit 0 low = side 0", it is stale — correct it with a dated line.

## 7. How to slice it

1. **The reading** (no code): `--trace` a boot at 1400 frames and find `blkdev_boot`/`bootcheck`'s PCs in
   `etos256uk.sym`; sample `bootflags`, `bootdev` and `kbshift` from RAM at the boot attempt. One run
   answers candidate 1 (the flags) versus candidate 2 (`flopio` failing).
2. **The falsifier**: the `BRA.S *` image must not reach the desktop once the path is reached. That is the
   gate for any change.
3. **The fix or the ruling**: if `BOOTFLAG_SKIP_AUTO_ACC` is set by a fabricated `KBSHIFT`, the fix is in
   the keyboard/input path (name its ticket; `#144`/`#149` are the input map's) and this ticket records the
   measurement and hands the fix over. If `flopio` fails, the drive's media-change state is the subject.

## 8. Pitfalls

- The boot pair belongs to the owner; a code change that moves it is posted as both shas with the counts.
- A Debug 1400-frame boot is ~13 minutes; a Release boot is ~15 seconds and writes no digest. Use Release
  for experiments, Debug for the record.
- `boot` must run from the repo root (the harness resolves `roms/` relative to the cwd).
- The ROM is EmuTOS 1.4's UK image (`etos256uk.img`); its `.sym` gives the nearest symbol below a PC.
- The `boot` exit code is 0 only when the desktop was reached AND G5/G6 are green; Release reports exit 1
  with the desktop reached — read `run.state`, not the shell's last code.

## 9. Done criteria

1. One measured sentence saying what stops the boot-sector execution, with the flag/return/line it comes from.
2. The `BRA.S *` fixture either hangs the boot (and the run is quoted) or the record names the input still
   missing.
3. `bash scripts/validate.sh` green on the pushed tree (or the one red row is quoted with its parent series
   and the host's load).
4. Record: resolution comment → close → one line in #120's *Decisions so far* → this file stamped → the
   next frontier named (the disk map's destination, or the owner's word on it).

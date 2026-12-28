# #702, #703 — the owner's two disk failures: a placed `.stx` field's size code, and EmuTOS's cached floppy track

> **Brief, 2026-12-28** (host wslc). Numbers taken on `the-st` `origin/main` at **`f38da28e`**
> (`Merge #706: fix(#687): 1st Word Plus under TOS 1.62 — the decode past the two fitted banks does not
> alias`); `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` = `dbbe3b03…`,
> `src/TheST.Machine` = `fd0764ab…`. Both tickets are open, unassigned, with no branch and no other brief.
> One file for both tickets, as the owner asked (2026-12-28). Branch: `702-703-disk-loads`.
>
> Re-taken on `f38da28e`: `#706` landed above `ee2d745a` and moved the TOS 1.62 Batman reading (§1 #703);
> the check counts and the Lemmings reading did not move. `3dd614e6` above it is `#708`'s brief (docs-only):
> sources byte-identical, `dbbe3b03…` on both. Owner's store images: Lemmings
> `store/4d0592758edff164.stx` (`Lemmings - Psygnosis.stx`, 1 844 934 bytes, sha256 `4d0592758edff164869e38c8c3ad3fce94cfab2eeaaf0661db8188562fa28a78`),
> Batman A `store/ed91a6e7080774d2.stx` (`Batman (2 disk) A.STX`, 511 046 bytes, sha256 `ed91a6e7080774d2715d92e3580fff8f37126ad0f0f1f12edd57a810c2b34c5`). The sitting's
> earlier Batman A upload `0084fed145804596.stx` is the same size and the same readings; the store now
> carries `ed91…`.

| ticket | the door | the state on `f38da28e` |
|---|---|---|
| **#702** | the `.stx` reader — a descriptor field placed from `bitPosition` gets the default ID size code `0x02` | **fix** — a one-line `sizeCode` at `StxReader.ReadImageTrack`'s placement calls, verified in a throwaway worktree: Lemmings reaches the Psygnosis logo at frame 1 000 and the title at frame 1 500 (`pc 003908`); today black at 1 500 (`pc 0711e0`, `0713aa` at 6 000) |
| **#703** | EmuTOS 1.4's `floprd` `cur_track` cache against a guest that drives the WD1772 directly | **incompatibility, dossier + register row** — add `C6` to `design/os-incompatibilities.md`; TOS 1.62 reaches the BATMAN credits/intro screen by frame ~1 200, EmuTOS 1.4 panics at frame 513 (`F409` at `021000`, vector 11); no machine change |

## Next ticket

**A1 = #702 first** — one line in the image reader, a `check-stx` row and the gate; the defect is proven and
the candidate patch is measured. **A2 = #703 second** — a design-doc dossier and register row (docs-only; no
gate) and a media-side patch question for the owner. The two touch no common file, so if the owner schedules
two sessions they can run in parallel; the order is by price, not by number. A2 is not blocked by A1.

## §0 — the one thing first

```sh
git -C /opt/data/the-st fetch -q origin
git -C /opt/data/the-st worktree add -b 702-703-disk-loads /opt/data/the-st-wt/702-703-disk-loads origin/main
cd /opt/data/the-st-wt/702-703-disk-loads
ln -sfn /opt/data/the-st/tests/680x0/mame tests/680x0/mame          # git-ignored
ln -sfn /opt/data/the-st/tests/680x0/full tests/680x0/full
scripts/fetch-m68000-microcode.sh                                   # fetched, not tracked
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
       DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
export TMPDIR=/opt/data/cache/scratch-702-703; mkdir -p "$TMPDIR"
dotnet build TheST.sln -c Debug -v q -nologo
dotnet build TheST.sln -c Release -v q -nologo
H=tools/validation-harness/bin/Debug/net11.0/validation-harness
$H check-stx    | tail -2     # 69 ok; stx PASS
$H check-loader | tail -2     # 120 ok; loader PASS
$H check-disk   | tail -2     # 64 ok; disk PASS
dotnet build tools/analysis-cli -c Release -v q -nologo
A=tools/analysis-cli/bin/Release/net11.0/analysis-cli
$A probe --rom roms/emutos-1.4/etos256uk.img \
         --floppy /opt/data/the-st/store/4d0592758edff164.stx \
         --frames 1500 --dir "$TMPDIR/lem-before" --picture-at 1500 --no-digest
#   {"pc":"0711e0","instructions":20492974,...}; picture-1500.ppm is all black
$A probe --rom roms/emutos-1.4/etos256uk.img \
         --floppy /opt/data/the-st/store/ed91a6e7080774d2.stx \
         --frames 1500 --dir "$TMPDIR/bat-emu" --no-digest
#   {"pc":"e13ca2","instructions":5899090,...}  — EmuTOS panicked
$A probe --rom /opt/data/cache/tos162-owner/tos162uk.rom \
         --floppy /opt/data/the-st/store/ed91a6e7080774d2.stx \
         --frames 1500 --dir "$TMPDIR/bat-tos" --picture-at 1200,1500 --no-digest
#   {"pc":"021186","instructions":20245667,...}; picture-1200.ppm is the BATMAN credits/intro screen
```

The block was run end to end on `f38da28e` in a throwaway worktree (`/opt/data/the-st-wt/briefs-702-703-check`),
which was removed afterwards; the counts and probe figures above are that run's. `roms/` is tracked — never
`cp -a /opt/data/the-st/roms/. roms/` over it. The owner's host page on port 8080 is his session: probe on a
separate port with a store copy, never kill his host.

## 1. What the tree hands you

### #702 — placed 1024-byte fields get ID size code 2

| bullet | the tree today (`f38da28e`) |
|---|---|
| the image's fields are hidden from the byte scan | `analysis-cli survey store/4d0592758edff164.stx` flags **"890 field(s) placed from the descriptors at bitPosition: the image's sync runs are not byte-aligned (the producer's `$14 + A1 A1`)"** (all 166 track blocks have flags `0x61`; 83 tracks × 2 sides, 6 255-byte track, sectors 101–105 at 1 024 B beside sector 1 at 512 B). `DiskLayout.Describe` (`src/TheST.Machine/Chips/DiskMedia.cs:158`) scans for three `Sync` bytes; the raw image carries `… C2 A1 A1 FE 14 00 65 03 …`, so `Describe` finds no field at all |
| the placement branch drops the size | `StxReader.ReadImageTrack` (`src/TheST.Emulator/Media/StxReader.cs:424`) falls to **"No byte-aligned field"** at `:489–515` and calls `DiskFormat.WriteField(data, …, payload, layout)` at `:505` (and `WriteFieldCircular` at `:509`) **without `sizeCode`**; default is `0x02` at `src/TheST.Machine/Chips/DiskFormat.cs:179` (declared at `:171`). `FieldBytes` (`:129`) counts the full payload, so the 1 024 bytes are written but the ID byte says 512 |
| the map that results | track 20 side 0: descriptor `id = [20, 0, 101, 3]`, payload 1 024 B; the loaded map has `IdField` bytes `14 00 65 02` at 68, `Data` at 111 len **513** (mark + 512), then a 546-byte `Unknown`. The raw image has `14 00 65 03` and the 1 024-byte payload from 111 |
| the FDC follows the ID | `Floppy.ReadSector` (`src/TheST.Machine/Chips/Floppy.cs:1215`) computes `dataBytes = 128 << (size & 3)` and `_transferBytes = dataBytes + 2` (`:1227`). With size 2 a sector transfers 514 bytes, not 1 026 |
| the loader's wait | frame 620: command `0x90` (Read Sector multiple) track 20 sector 101; DMA count `10` (`SystemControlUnit.DmaAddress` 0x7250C → 0x72F0C, **2 560 B** instead of 5 120), bursts 1 149 → 1 309; the end-of-buffer wait times out ~frame 670; the loader then loops `d0/13/17/90` seek/verify with the FDC Track register out of step with the head (e.g. frame 3 505 T=0, drive 39, D=37 → seek to 76, verify fails). 6 000 frames: `pc 0713aa`, 90 105 077 instructions, screen black |
| the verified fix | pass `descriptor.IdSize & 0x03` as `sizeCode` to **both** calls (`WriteField` and `WriteFieldCircular`). On `f38da28e` in a throwaway: `probe --frames 1500` → `pc 003908`, 20 107 060 instructions, Psygnosis logo at frame 1 000, **Lemmings title screen at frame 1 500** (pictures in `/opt/data/cache/scratch-702-703/lem-after/`; before: `/opt/data/cache/scratch-702-703/lem-before/`) |
| the row that catches it | `check-stx` today 69 ok (`scripts/validate.sh:252`); the #402 row already at `tools/validation-harness/CheckStx.cs:193–214` (`size-1024-external.stx`) covers an **external descriptor patching a byte-aligned image** and stays green with the bug. Add a row for the **placed** path: a track image with no decodable `A1 A1 A1` fields (the #494 fixture's all-`$4E` image is the precedent, `CheckStx.cs:691–780`), descriptor `IdSize = 3`, external 1 024-byte payload; assert the final map's ID size byte `3`, `Data.Length == 1025`, payload equal, CRC over 1 024 bytes, plus a circular-placed 1024 case if cheap. Helper `WriteField` at `CheckStx.cs:823` |
| design prose | `design/disk-loader.md` §5.4 (the placement paragraph, `:305–318`) and §13 (`:501–525`) say a hidden field is placed at `bitPosition`; neither says which size code the placed ID carries — add one sentence if the fix lands |

### #703 — EmuTOS 1.4's `cur_track` cache after a guest's raw FDC loader

| bullet | the tree today (`f38da28e`) |
|---|---|
| the two readings, same image | **EmuTOS 1.4 UK** (`probe --rom roms/emutos-1.4/etos256uk.img --floppy ed91… --frames 1500`): `pc e13ca2`, 5 899 090 instructions; screen black by ~frame 400; `_proc_lives` = 0x12345678, `_proc_stk` SR `2708` PC `00021000`; trace at frame 513: `0200A4 jmp $00021000`, `021000 F409` (LINE-F), RAM vector `$2C` = `0x00E00676` (`bsr.s 0x00E006E4` = any_vec) → `_dopanic`. **TOS 1.62 UK** (`--rom /opt/data/cache/tos162-owner/tos162uk.rom --floppy ed91… --frames 1500`): `pc 021186`, 20 245 667 instructions; picture at 1 200/1 500 is the BATMAN credits/intro screen. (On `ee2d745a` the TOS read was `pc 021184`, 20 463 876; #706's decode fix moved it — re-take after any tip move) |
| the boot sector is a raw-FDC loader | bootable sector (checksum `0x1234`) self-decrypts at `0x103E`; it calls XBIOS(5) Setscreen(0x78000, 0x78000, 0) then pokes `$FF8604 / $FF8606 / $FF8800 / $FFFA01` directly. Its raw loader leaves the head and FDC Track register on **track 1** (frame 496: command `80` with `T=1 S=2`, drive track 1) |
| the stage-2 loader and its call | at `0x20040` in RAM (identical under both OSes): `movem.l …; move.w #$2700,sr; lea $00010000,a7`, pushes `count=8, side=0, track=0, sect=2, dev=0, filler=0, buf=0x00021000, fn=8` and `trap #14` at `0x20076` — **XBIOS Floprd(buf=0x21000, filler=0, dev=0, sect=2, track=0, side=0, count=8)**. Then `0x2007C–0x200A4` XOR-decrypts 1 024 longs (4 KiB) at `0x21000` with keys `76FCD913` / `671039DF` and `jmp $00021000` |
| EmuTOS skips the seek | `bios/floppy.c` (inside `roms/emutos-1.4/emutos-src-1.4.tar.gz`, extract to scratch): `flopio` at `:1069`, XBIOS 8 `floprd` at `bios/xbios.c:192–215`, `set_track` at `:1508`, **`if (track == fi->cur_track) return 0;` at `:1512`**. `finfo[dev].cur_track` is EmuTOS's private BSS, zeroed at `:362`, updated only in `set_track`; the guest's direct FDC writes never change it. So no Seek is issued before the 8 reads; the FDC reads **track 1 sectors 2–9** instead of track 0 |
| the bytes and the crash | track 1's sectors 1–4 are E5 on this image (sector 5 starts `600000A6…`); the first 1 536 bytes at `0x21000` become E5 (FDC DMA, measured: FFFFFFFF → E5E5E5E5 at frame 503, PC `0xE0A2C0`). The decryptor turns `E5E5E5E5` into `F4090529…`, and `jmp 00021000` executes `F409` |
| TOS 1.62 seeks first | TOS 1.62's driver issues `03/13/17` (Restore/Seek/Verify) at frames 421–424 before `80` reads sectors 2–9 at 426–436; `0x21000` receives track 0's payload `5016E0E4…` at ~frame 430 and decrypts to valid code `41FA0028…` by frame 460 |
| the register to extend | `design/os-incompatibilities.md` §2's table ends at `C5` (`:36`); add a `C6` row and a `C6` dossier in the shape of C1 (§3, `:40–105`): the guest's own code, both OSes' answers at the same step, candidate patches. §8's item 4 (`:213`) already says "every further title from the sitting" |

## 2. The asks, in the order to take them

1. **A1 — #702: the `.stx` placed field keeps its descriptor's size code.** In
   `StxReader.ReadImageTrack`'s placement branch (`StxReader.cs:489–515`), pass the descriptor's size code
   (`descriptor.IdSize & 0x03`) to `DiskFormat.WriteField` **and** `DiskFormat.WriteFieldCircular`. Add the
   `check-stx` row above (placed, non-decodable image, `IdSize = 3`, 1024-byte external payload; ID size
   byte 3, `Data.Length == 1025`, payload equal, CRC over 1024; circular case if cheap), and add the one
   sentence to `design/disk-loader.md` §5.4/§13 if the placement paragraph needs it. *Witness:* the new
   `check-stx` row red on the base, green after; `check-stx` count moves 69 → its new count; `check-loader`
   120 and `check-disk` 64 stay PASS; `probe --frames 1500` goes from `pc 0711e0 / 20 492 974 / black` to
   `pc 003908 / 20 107 060 / title at frame 1500` (pictures above). *Cost:* `src/TheST.Emulator` only —
   `src/TheST.Machine` hash `fd0764ab…` must not move; `boot --frames 1400` folds are expected unmoved
   (quote `EXPECT_DIGEST`/`EXPECT_STREAM` from `scripts/cpu-shape-check.sh`, never memory); `scripts/validate.sh`
   is the gate and its `check-stx` assertion count changes with the row. If a fold moves, stop and report —
   do not bless.
2. **A2 — #703: the C6 dossier and the patch question.** Add the `C6` row to
   `design/os-incompatibilities.md` §2 and a `C6 — Batman (2 disk) A under EmuTOS 1.4` section after C1,
   with the guest's own code (`0x20040` stage, the `Floprd` arguments, the decryptor), the two OSes'
   answers table (the readings in §1 above, with their commands and sha), and the candidate patches:
   - **P3 (zero patch)** — run the image under TOS 1.62 (the page's boot-image selector already offers it);
     the dossier records the cross-OS status. This is the existing `#695` §3.3 (c) shape.
   - **P1 (media patch)** — make the guest's own boot-sector raw loader leave the head and FDC Track
     register at 0 before the stage-2 `Floprd` (e.g. issue a Restore `0x03` at the end of its raw work),
     so EmuTOS's zero cache agrees with the hardware. Find the exact byte site in the boot sector's
     decrypted code, prove the patched copy in scratch, and record the delta; if the owner wants it in the
     store, follow `#695` §6 (hash-keyed patch record, offline script shape — Q1–Q4 there are still the
     owner's rulings; do not touch the machine or an OS ROM).
   - **P2 (stage-2 patch)** — change the stage-2 loader to force EmuTOS's `set_track` to seek, only if P1
     is not reachable; record it only if measured.
   *Witness:* re-run the two probe commands under EmuTOS 1.4 and TOS 1.62 on this sha and quote both in the
   dossier; a doc diff whose only change is `design/os-incompatibilities.md` (plus, once a patch lands, its
   witness). *Cost:* docs-only for the dossier; no gate to re-take beyond the docs-only content-address
   proof (`git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` unchanged). A media patch is a new
   store file with its own hash and witness, never a source change in `TheST.Machine`/`TheST.Emulator`.
   **Put the P3/P1 question to the owner in the session's first message** (zero-patch cross-OS status now,
   or derive and verify a hash-keyed media patch first): recommendation = record C6 with P3, then measure P1
   in scratch and only land a patch if he wants EmuTOS to run it too.

## 3. The bar to reproduce

- **#702**: on the branch, `check-stx` prints its new count and `stx PASS`; `check-loader` **120 ok** and
  `check-disk` **64 ok** stay PASS; `scripts/validate.sh` in `TMPDIR=/opt/data/cache/scratch-702-703` PASS
  (quote G8 with `loadavg` if the box is busy); `src/TheST.Machine` tree hash `fd0764ab…` unchanged;
  `boot --frames 1400` pair equals the tip's `EXPECT_DIGEST`/`EXPECT_STREAM` (read them from
  `scripts/cpu-shape-check.sh`; no disk is mounted by that boot, so the pair must not move);
  `probe --frames 1500` readings as in A1. Record `docs/handoffs/the-st-702-after-disk-loads.md` with the
  before/after table and the new check-stx count.
- **#703**: the dossier's two readings reproduced on the merged sha (re-take the TOS 1.62 figure — it moved
  with #706); `design/os-incompatibilities.md` carries `C6` and its section; no source file changes, so
  `git ls-tree -r HEAD -- src tools tests '*.sln' | sha256sum` equals `dbbe3b03…` if A1 has not landed in the
  same branch (or the branch's own source tree if it has); docs-only proof in the commit/PR.
- If both are taken in one branch, one commit per ticket; the docs-only proof for A2 is against the tree
  after A1's commit, and the `dbbe3b03…` hash above is then the before-A1 reference, not an equality.

## 4. Traps

1. **The placement fallback is intended; do not loosen `Describe`.** The producer's sync is `$14 A1 A1`
   (only two `A1` at a byte boundary), so `Describe` cannot find the field and the descriptor is the
   authority for placement (`design/disk-loader.md` §5.4/§13). The bug is only the missing `sizeCode`.
2. **Two calls, not one.** `WriteField` (linear) and `WriteFieldCircular` (index-crossing, `#494`) both
   default to `0x02`; pass the code to both. `WriteField` writes `payload.Length` bytes regardless of the
   ID size, so assert on the final `TrackMap` (`IdField` size byte 3, `Data.Length == 1025`, CRC over 1024),
   not on the bytes `WriteField` returned.
3. **The existing 1024 row will not catch this.** `CheckStx`'s `#402` row (`:193–214`) patches a
   byte-aligned image field from an external descriptor; it passes with the placed path broken. The new
   row must use a track image with no decodable `A1 A1 A1` field (the `#494` all-`$4E` fixture is the
   precedent) and `IdSize = 3`; cover `WriteFieldCircular` too if cheap.
4. **Counts from the checks' own runs.** `check-stx` 69, `check-loader` 120, `check-disk` 64 on `f38da28e`
   (all use the three-space `   ok ` pattern); a new row moves `check-stx` and `scripts/validate.sh`'s own
   count; never carry a delta from arithmetic or from an older brief.
5. **No machine change for either ticket.** `#702` is `src/TheST.Emulator/Media/StxReader.cs` (plus the
   harness row and the design sentence); `src/TheST.Machine` hash `fd0764ab…` must stay exact on the branch
   (`git ls-tree -r HEAD -- src/TheST.Machine | sha256sum`). `#703` is a media/OS-incompatibility dossier —
   no chip branch, no `MachineHost` title check, no EmuTOS ROM edit (`design/os-incompatibilities.md` §1
   and §6's rules).
6. **`#703`'s trace is the witness, not the panic record's `_proc_enum`.** `_proc_stk` gives SR `2708`,
   PC `00021000`; the trace at frame 513 shows `0200A4 jmp $00021000` then `021000 F409`, and RAM vector
   `$2C` = `0x00E00676` (`bsr.s 0x00E006E4` = any_vec). The saved `_proc_enum` field reads
   `0x0B021000` in this image — do not chase it as the vector number.
7. **The store's Batman A handle moved during the sitting.** `0084fed145804596.stx` was replaced by
   `ed91a6e7080774d2.stx` (same 511 046 bytes, same readings). Use the current handle/hash and a scratch
   copy; do not edit the owner's store.
8. **EmuTOS source lives in a tar, not an extracted tree.** `tar -xzf roms/emutos-1.4/emutos-src-1.4.tar.gz
   -C <scratch>/… --strip-components=1` then `bios/floppy.c` (`flopio` 1069, `set_track` 1508, the early
   return 1512, `cur_track` init 362), `bios/xbios.c:192–215`, `bios/vectors.S` (`deflt_vec_table` 151,
   `any_vec` 225, `_proc_lives` write 274). The tar is tracked; the extracted tree is not.
9. **Frames are sha-specific.** `#706`'s decode fix moved the TOS 1.62 Batman reading (`021184 /
   20 463 876` on `ee2d745a` → `021186 / 20 245 667` on `f38da28e`); re-take both OS readings after any
   tip move before writing them in the record or dossier.
10. **Don't debug #703 as a machine fault.** EmuTOS's `finfo[].cur_track` is guest RAM and `set_track`'s
    early return is EmuTOS's own logic; the FDC's Track register and drive both read 1 because the guest's
    raw loader put them there. The same guest on real hardware with EmuTOS 1.4 has the same stale cache;
    the fix belongs on the media (or the cross-OS choice), not in the emulator.

## 5. Reading list

- **#702, #703** bodies; **#412** (the M1 sitting); **#695** and `design/os-incompatibilities.md` §1–§9
  (the rule, the register, the C1 worked dossier, §6 patch plan, §7 open questions, §8 next measurements);
  `#494` (`docs/handoffs/the-st-494-xenon2-disk2.md` and its placed/circular-row precedent).
- `src/TheST.Emulator/Media/StxReader.cs` (`ReadImageTrack` 424, placement branch 489–515, calls 505/509);
  `src/TheST.Machine/Chips/DiskMedia.cs` (`Describe` 158, data bytes 218);
  `src/TheST.Machine/Chips/DiskFormat.cs` (`FieldBytes` 129, `WriteField` 171/179, `WriteFieldCircular` 138);
  `src/TheST.Machine/Chips/Floppy.cs` (`ReadSector` data size 1215, `_transferBytes` 1227);
  `design/disk-loader.md` §5.4 (`:305–318`), §13 (`:501–525`).
- `tools/validation-harness/CheckStx.cs` (`#402` 1024 row 193–214, `#494` fixture 691–780, helper 823);
  `scripts/validate.sh` (stx 252, disk 293, loader 323); `scripts/cpu-shape-check.sh` (`EXPECT_*`).
- EmuTOS source from `roms/emutos-1.4/emutos-src-1.4.tar.gz`: `bios/floppy.c` 362, 1069, 1508–1524, 1532;
  `bios/xbios.c` 192–215; `bios/vectors.S` 151, 225, 246, 274; `roms/emutos-1.4/etos256uk.sym`
  (`_proc_lives` 0x380, `_proc_stk` 0x3cc, `_proc_enum` 0x3c4), `etos256uk.src`.
- Scratch instruments/readings kept by the sitting (not tracked): `/opt/data/cache/scratch/probe-fdc/Program.cs`
  (register-level probe: FDC `_register`, `Disk.SectorCount`, `SystemControlUnit.DmaAddress`),
  `/opt/data/cache/scratch-702-703/lem-before/`, `lem-after/`, `bat-emu/`, `bat-tos/`.

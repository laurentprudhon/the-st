# the-st — #757 and #758: two Dungeon Master defects (Pasti descriptors-only track 0; Atari Legend DMINTR ACIA poll under TOS)

> **One brief for two open tickets**, written 2027-01-02 from the `the-st-software` catalogue workstream
> (phase 2 batch-01 turn 4, rows `b01-0052`/`b01-0053`/`b01-0054`). Numbers on `main` at `206798fb`
> (already contains `52b7cb04` and the register row C7 `37858dec`). Evidence dossier:
> `the-st-software` `titles/dungeon-master/load-analysis.md` §10–§12 (main `9849559`), scripts
> `tools/emulation/{bootrun,ram_at_frame,ftl_depack,dm_crack_diff}.py`.
> No worktree exists yet — take one:
> `cd /opt/data/home/the-st && git worktree add -b 757-758-dm-pasti-al-dmintr /opt/data/home/the-st-wt/757-758-dm-pasti-al-dmintr origin/main`
> (the shared clone holds the tracked `roms/`; the two images are in `~/corpus-cache/blobs/`).
> The two tickets are independent of each other; if you prefer one sitting per ticket, split this file.

## 1. the two tickets in one paragraph each

**#757** — `Dungeon Master (v1.0)(Pasti Original).stx`
(`d9588480091d3aca753d86efedf0f2336871c817138a7eaf900d1afb4ed0f9ed`, 411,568 B) reaches the title gate
on EmuTOS 1.4 UK **and** TOS 1.62 UK, but the game's own copy protection rejects it on **both**
ROMs: after ENTER GAME (`click ST (252,54)@3000`) the "PUT DUNGEON MASTER DISK IN A:" dialog appears
(EmuTOS first frame in (3400,3500]), OK (`click ST (159,145)@3520`) gives "THAT'S NOT THE MASTER
DISK!" by 3700; TOS shows the same dialog at 12000 (byte-identical frame `a538c7a4…`). It is the only
one of the family's Pasti masters whose **track 0 is built from sector descriptors only** (`flags
0x21`, no track image; the other 7 Pasti masters are image tracks `flags 0x61` and pass the check on
both ROMs), and the only one at Pasti **revision `$CC`**; `image-report` prints `fuzzy: mask` with 83
bit7-unstable bytes in the scanned window and `rtime 16384` on track 0 sector 7.
**Not emutos_incompat**: TOS 1.62 fails identically.

**#758** — `Dungeon Master (v1.2).st` (Atari Legend, `4d240522…`, Desktop AUTO path) is dismissed by
Space under EmuTOS 1.4 UK, but never under TOS 1.62 UK: `AUTO/DMINTR.PRG` (UPX 1.24, 22,164 B) loops
forever regardless of Space/click/Return/joystick fire. DMINTR polls the **IKBD ACIA data register
`$FFFC02` directly** (no GEMDOS key ring): `cmpi.b #$39,$00FFFC02` at the end of its per-VBL main
loop; Space is scancode `$39`. Under EmuTOS the key is seen and the cracktro exits; under TOS it is
not.

## 2. §0 — the one thing first

Run this block as one command string (a fresh shell does not inherit the exports):

```sh
cd /opt/data/home/the-st && git fetch -q origin \
  && git worktree add -b 757-758-dm-pasti-al-dmintr /opt/data/home/the-st-wt/757-758-dm-pasti-al-dmintr origin/main \
  && cd /opt/data/home/the-st-wt/757-758-dm-pasti-al-dmintr \
  && export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 \
  && dotnet build TheST.sln -c Release -v q \
  && mkdir -p /opt/data/cache/scratch/757 \
  && cp ~/corpus-cache/blobs/d9588480091d3aca753d86efedf0f2336871c817138a7eaf900d1afb4ed0f9ed /opt/data/cache/scratch/757/dm10.stx \
  && cp ~/corpus-cache/blobs/4d2405223b09fed58e16df8f0ca2d869d156fe64790ba14378c2e2c560b56cb6 /opt/data/cache/scratch/757/al12.st \
  && H=tools/validation-harness/bin/Release/net11.0/validation-harness \
  && $H image-report /opt/data/cache/scratch/757/dm10.stx | head -20 \
  && $H boot --floppy /opt/data/cache/scratch/757/dm10.stx --frames 4000 --click 3000:252:54 --frame-out /opt/data/cache/scratch/757/d95_ok4k.ppm | tail -1 \
  && $H boot --floppy /opt/data/cache/scratch/757/al12.st  --frames 12000 --tos ~/roms/tos162uk.rom --scancode 0x39:10000:10004 --frame-out /opt/data/cache/scratch/757/al_tos12k.ppm | tail -1 \
  && sha256sum /opt/data/cache/scratch/757/d95_ok4k.ppm /opt/data/cache/scratch/757/al_tos12k.ppm
```

Expected on `206798fb`: `Build succeeded.`; the image-report block shows track 0 as descriptors-only
with a fuzzy mask (see §3.1); the d95 4000-frame PPM hashes to `a538c7a4a1af43ff…` — the "PUT
DUNGEON MASTER DISK IN A:" dialog, the same digest on both ROMs (it comes up at 3500, so 4000 has it
clean); the al12 TOS PPM hashes to `f22dbbc4694a094d…` (cracktro still looping; no-input at 12000 is
`64db8f860748b192…`).

## 3. what the tree hands you

### 3.1 #757 — the game's check, and the two things that are already known

Game code, v1.0 unpacked image (text base `0x109CE`, same routine in v1.3 `cc019436` at
`sub_2E3F8/2E450/2E470`):

- `sub_2E584`: waits the VBL counter, `XMalloc(0x240)` (via jump-table slot 1470(a5)); stores
  `buf` at `a6−0xE6` and `buf+0x200` at `a6−0xEA`; then `sub_2E5DC; sub_2E5FC; sub_2E5DC; sub_2E5FC`.
- `sub_2E5DC`: `XBIOS Floprd(buf, filler 0, dev 0, sec 0, trk 7, side 0, count 1)` — one sector from
  **track 0, sector 7** (XBIOS arg order: buf, filler, dev, sect, trk, side, count).
- `sub_2E5FC` (the scan; `a0 = buf+0x14`, `a1 = buf+0x200`, `d0 = 0x1E9`, `d5 = 16`): per byte
  `d3 = *a0++`; if bit7 set → `bset d1,d2; andi.b #$7F,d3`; `cmpi.b #$68,d3` — **not `0x68` → returns
  immediately with `d7 = 0`**. Every 16 bytes: `cmp.w (a1),d2; beq ok; addq.w #1,d7; ok: move.w d2,(a1)+`.
  So `d7` = number of 16-byte groups whose bit7 mask differs from the previous read.
- Back in `sub_2E584`: `d7 == 0` (after the two reads) → retry prompt (`sub_2E262` = the "PUT
  DUNGEON MASTER DISK IN A:" dialog, then "THAT'S NOT THE MASTER DISK!"); `d7 != 0` → genuine disk.

So the sector must (a) come back with 489 bytes whose low 7 bits are all `0x68` starting at
`buf+0x14`, and (b) show at least one 16-byte group whose bit7 mask differs between the two reads.

Already measured in the-st `52b7cb04` (don't re-derive, build on it):

- **The fuzzy mask is applied**: a 1 MiB RAM dump of a boot with `click@3000` at frame 3490 has the
  game's earlier copy of sector 7 at `0x35b3e` (four mirrors at `+0x100000` steps; header `07 50 41
  43 45 2f 46 42 09 53 65 72 69 …`, payload `0x68`/`0xE8` from byte 20) differing from the stored
  payload at **38 of the 83 bit7-unstable bytes** declared in the STX descriptor — and nowhere else.
  That copy is not the check buffer (`buf`); it's from the game's own earlier read.
- **The check's own buffer was never located** in dumps between frames 3555 and 3699: no 489-byte
  `0x68/0xE8` block other than the `0x35b3e` copy, and the mask table at `buf+0x200` is all zeros at
  3610–3699. Either `Floprd` returns something other than the sector into `buf` (e.g. zeros/0xFF or
  the buffer never receives the data) → `cmpi.b #$68` fails on the first byte → `d7 = 0`; or the
  pointer is wrong (see traps).
- **The other 7 DM Pasti masters pass** this exact code path on both ROMs (first gameplay `a9d58231…`):
  `d12f154a` (9650–9700/9750–9800 EmuTOS/TOS), `2f5cd9a5` (9650–9700/9700–9750), `f1c6949d`
  (9650–9700/9750–9800), `a48fbe47` (9600–9650/9700–9750), `1a6e0d7a` (9600–9650/9700–9750),
  `cc019436` (9650–9700/9750–9800), `95ad6dcf` (9700–9750/9750–9800). All their track 0 records are
  image tracks (`flags 0x61`); `d9588480` is `flags 0x21` (descriptors only) — its track 0 is built
  by the **synthetic** placement path in `src/TheST.Emulator/Media/StxReader.cs`
  (`ReadSectorTrack` / `DataBlockFor` / `BuildMask`, mask copy starts at `DataBlockFor(...).Start + 1`,
  sector 7 `ReadTime 16384` vs 0 for the others is the only sector-level difference).
- Image facts (`d9588480.stx`): Pasti header `revision = $CC` (204), 80×1×10, track 0 `mfmSize 6293`,
  `fuzzy 512`, sector 7 `fdcStatus 0x88` (bit7 fuzzy, bit3 CRC error), `ReadTime 16384`, payload
  `0x68` from byte 20, 83 bit7-unstable bytes in the 489-byte scanned window.

Look at, in `src/`:
- `Media/StxReader.cs` — `ReadSectorTrack` (where a descriptors-only track is laid out as a
  synthetic stream: gap/data-mark/sync placement, per-sector `ReadTime` stretch into the transfer),
  `BuildMask` and its `at + 1` choice, `TrackImageSize`, `StxTrackRecord.ImageSize == 0`.
- `Media/` + `Chips/` FDC track stream: `Floppy.cs` (ReadTicks, transfer of a sector: which bytes of
  the synthetic track are returned, how the 16384-µs stretched transfer interacts with bytes 0..19
  of the sector and the 512-byte payload), `DiskDrive.cs` (masked read), `Chips/Dma.cs` if the
  synthetic track is served through DMA.
- `Media/StxReader.cs` `BuildMask` copies from `block.Start + 1`: if the mask slice written by
  `ReadSectorTrack`'s caller is the **sector data block** (start at the 3-byte data mark + 512
  payload or at the descriptor's data offset), a mask offset of +1 is a plausible off-by-one that
  would put the game's `buf+0x200` read on the wrong word — but the code's first failure is
  `cmpi.b #$68` on the payload, so first prove what `Floprd(buf, …trk 0 sect 7)` writes into `buf`.

### 3.2 #758 — DMINTR decompiled from RAM, and what it expects

`AUTO/DMINTR.PRG`: 22,164 B PRG, text 22,132, bss 332,520, flags 0, UPX 1.24 (`"This file is packed
with the UPX executable packer"`, `"ATARI LEGEND"` strings). After it unpacks itself in RAM
(basepage `0x108CE`, `p_tbase 0x109CE`, `p_tlen 0x2266` = original text, `p_dbase 0x12C34`,
`p_dlen 0x27D50` = graphics/text data, `p_bbase 0x3A984`), the **game code is the 8,806-byte text at
`0x109CE..0x12C34`** (the UPX stub is overwritten in place). To reproduce the decompile:

```sh
python3 the-st-software-wt/dm-load-analysis/tools/emulation/ram_at_frame.py al12.st 2500 /tmp/dmin  --rom emutos --at 2500
python3 - <<'PY'
import struct
d=open('/tmp/dmin/ram.bin','rb').read(); sl=d[0x109CE:0x12C34]
open('/tmp/dmin/dmin.prg','wb').write(struct.pack('>HIIIIIIH',0x601A,len(sl),0,0,0,0,0,0)+sl)
PY
tools/analysis-cli/bin/Release/net11.0/analysis-cli decompile /tmp/dmin/dmin.prg --base 0 --out /tmp/dmin/dmin.json
```

(Addresses below are **runtime** addresses = `0x109CE` + the text-relative offset `0x…` the
decompiler with `--base 0` printed against the sliced file.)

- main loop at `0x10AA66` (=0x98): `bsr sub_15C` waits a per-VBL flag (set by the handler installed
  on VBL vector `$70`); tests a self-modified byte at `0x10CB2` (`$45` vs `$46`, set by
  `sub_300` from the entry register a0 / `*(a0+0x14) == 0x30000`); calls the drawing routines, then
  **`cmpi.b #$39,$00FFFC02` at `0x10AAA4`** (=0xD6) — the IKBD **ACIA data register**, no RDRF check;
  equal → teardown path at `0x10AAAC` → `Pterm0`; not equal → loop.
- startup fade `sub_18E`: polls the same register `0xBF` times for `0x39` (`0x10ABC8` =0x1FA).
- it installs vector `$70` (VBL) and MFP **Timer B** `$120` (→ `0x10CEA`), saves TOS vectors
  `$118/$120/$134/$114/$110`, and sends IKBD commands `$12` and `$08` to `$FFFC02` (twice: at
  `0x10AA90`-area and `sub_288`). After the cracktro exits, `AUTO/LOADER.PRG` runs: the white
  trainer prompt "HIT (T) FOR TRAINER (N) FOR NORMAL" (by 3000), `n`@2500 (=0x6E make; `n` and `N`
  both worked), gate at 6000, click (252,54)@6500, gameplay (13000,13050] EmuTOS.

Relevant tree pieces for #758: `Chips/Acia6850.cs` (`ReadReceive` returns `_rx` — the last byte
loaded — and clears `_full`; `WriteData` sends IKBD commands; `Mfp` GPIP4 IRQ), the keyboard/IKBD
input model (where `--scancode` / `keys` posts its bytes — `Analysis/Inputs/`, `InputController`,
the IKBD emulation), and the TOS 1.62 boot path (desktop runs before AUTO programs; TOS installs
its own IKBD interrupt handler, vector `$118` = MFP source 6? — check which handler reads `$FFFC02`
on TOS and what remains in the register).

What is measured already (don't re-derive):

- EmuTOS 1.4 UK: `--scancode 0x39:1000:1004` exits DMINTR (`a825166e…` trainer page at 3000 for
  Space@1000/1500; Space@500 gives the later text frame `e96b1898…` — the press must land while the
  loop is polling); `n`@2500 → gate; click@6500 → gameplay `a9d58231…` in (13000,13050].
- TOS 1.62 UK: Space@3000/5000/8000/10000 (4-frame make/break), `click 10000`, Return@10000,
  joystick port 1 fire@10000 all leave the cracktro looping; digests change only with the scroller
  text (no-input 12000 `64db8f86…`, 16000 `4db75ba0…`; Space@10000 12000 `f22dbbc4…`).
- Another desktop AUTO program on the same path **does** see TOS keys: `AUTO/42INTRO.PRG` on the
  42-Crew images is dismissed by Space@300 under TOS 1.62 (rows `b01-0027/0028`) — but it reads the
  GEMDOS key ring, not `$FFFC02`. So the question is narrower: under TOS 1.62 does a byte posted by
  `--scancode` reach the **ACIA receive register** (and stay readable after TOS's own handler has
  read it, since `ReadReceive` returns `_rx` even when empty)?

## 4. the tickets' asks (in order)

### #757

1. **Find what the game's `buf` holds.** Boot `dm10.stx` EmuTOS with a `click@3000` (ENTER GAME;
   the dialog click is not needed) and dump RAM around the check (frames ~3520–3680, `buf` =
   `XMalloc(0x240)` from GEMDOS `Malloc`, likely just above the program's BSS; `a6−0xE6` in the
   stack frame of `sub_2E584`, SSP in `a7`-based stack near the base page). A `--peek-at` /
   `ram_at_frame.py --at` dump per frame is enough; or add a temporary harness break if you prefer.
   Report the first 0x240 bytes of `buf` after the first and second `sub_2E5DC` (payload byte 0 at
   `buf+0x14`) and whether they are `0x68/0xE8`, zeros, or something else.
2. **Fix the-st** so that on `d9588480.stx` the two reads return the sector with the weak bits
   varying per the fuzzy mask (as the image tracks already do): expected either the synthetic
   track-stream placement (descriptor-only track, `ReadTime 16384`) or the fuzzy mask alignment
   (`BuildMask` at `DataBlockFor(...).Start + 1`). Keep the descriptor as the authority for where
   a sector is; do not special-case Dungeon Master or `$CC`.
3. **Grade it** in `check-stx` with a synthetic Pasti fixture: a descriptors-only track 0
   (`flags 0x21`, one sector with `fdcStatus 0x80` fuzzy + a 512-byte mask whose bit7 varies, and a
   non-zero `ReadTime` like 16384) and a boot/read assertion that the sector payload comes back
   with the low-7-bit `0x68` bytes intact. Re-run `check-stx` after the last edit and quote its own
   `ok` count.
4. **Re-take the reproducer**: `boot --floppy dm10.stx --frames 12000 --click 3000:252:54
   --keep-frames` under EmuTOS 1.4 UK **and** TOS 1.62 UK must pass the protection (no
   "PUT DUNGEON MASTER DISK IN A:" dialog) and reach the open-door loading screen then gameplay
   (`a9d58231…`); record the first gameplay frame / bracket per ROM in the ticket.
5. **Update #757** with before/after (image-report output, buffer bytes, `check-stx` count, frame
   hashes) and tell the catalogue turn (`the-st-software` batch-01) when landed — the rows
   `b01-0053`/`b01-0054` (`d9588480`, blocked `title_only`, blame `the-st_bug`) get re-tested there,
   not here.

### #758

1. **Compare the `$FFFC02` state on the two ROMs** with `--scancode 0x39:10000:10004`: before the
   press, after it per frame (peek `$FFFC02` and `$FFFC00`), and the ACIA state (`Received`,
   `ReceiveFull`, control/status) in a debug run. Determine whether (a) the injected byte never
   reaches the ACIA receive register under TOS 1.62, or (b) TOS's IKBD handler consumes it and the
   register no longer shows `$39` when DMINTR polls (check what `ReadReceive` leaves in `_rx` and
   whether anything else — an IKBD reply to `$12`/`$08`, mouse packets — overwrites it under TOS).
   Also confirm the `--scancode` injection path posts on the ACIA receive channel under TOS (the
   `keys` verb and the `Analysis/Inputs/` path are the code to read).
2. **Fix the-st** so that DMINTR's poll sees `$39` under TOS 1.62 desktop+AUTO (the hardware model
   or the input path, whichever the evidence above points to — not a special case for DMINTR).
3. **Grade it** with a check row (e.g. `check-input`/`check-acia`): under a TOS 1.62 desktop boot,
   `--scancode 0x39:f:f+4` on a fixture that polls `$FFFC02` (like DMINTR) must see `$39`; keep the
   EmuTOS twin row. Re-run the check and quote its `ok` count.
4. **Re-take the reproducer**: `boot --floppy al12.st --tos ~/roms/tos162uk.rom --frames 16000
   --scancode 0x39:1000:1004 --scancode 0x6E:2500:2504 --click 6500:252:54 --keep-frames` must leave
   the DMINTR cracktro on Space, reach the trainer prompt, accept `n`, the gate, and gameplay
   (`a9d58231…`); record the TOS first gameplay frame / bracket. EmuTOS regression: same schedule
   without `--tos` still gives gameplay in (13000,13050].
5. **Update #758** with before/after and tell the catalogue turn when landed — row `b01-0052`
   (`4d240522` TOS 1.62, blocked `cracktro_only`, blame `the-st_bug`) gets re-tested there.

## 5. the bar to reproduce

- On `206798fb` before the changes: `dotnet build TheST.sln -c Release -v q` succeeds;
  `check-stx` PASS (quote its `ok` count); both reproducers above show the failures. No image bytes
  committed.
- After the changes: `scripts/validate.sh` PASS (build both configurations first); new `check-stx`
  row(s) and the new input/ACIA check row(s) PASS; the d9588480 boot reaches gameplay on both ROMs;
  the al12 TOS 16000-frame boot reaches gameplay (PPM digest `a9d58231…`, hash `frame.ppm`, not
  `frame.png`); EmuTOS regression unchanged. `git diff --stat` must show only the touched source
  files + checks + docs/skill files.
- TOS 1.62 UK: `~/roms/tos162uk.rom` (sha256 in `the-st-software` `roms/tos-hashes.json`).

## 6. traps

- **One ticket = one problem**: #757 is the-st on both ROMs (a synthetic Pasti track read); #758 is
  the-st under TOS only (an input/ACIA path). Do not merge the diagnoses.
- **The dialog is not the check**: the "PUT DUNGEON MASTER DISK IN A:" prompt is shown when `d7 == 0`
  after two reads; a click on the dialog never helps — the fix is making the two reads differ.
  The `OK` click at (159,145)@3520 only switches to "THAT'S NOT THE MASTER DISK!".
- **Not emutos_incompat**: TOS 1.62 gives the byte-identical dialog (`a538c7a4…`), and all other 7
  Pasti masters pass on both ROMs — do not touch EmuTOS media patches.
- **RAM mirrors**: the-st mirrors 1 MiB four times into the 4 MiB window (`0x35b3e`,
  `0x135b3e`, …). The `0x35b3e` block seen at 3490 is the game's earlier copy — not `buf`. The
  check's `XMalloc(0x240)` buffer must be found via the allocator / stack frame, not by scanning for
  `0x68`.
- **`ReadTime 16384`**: the sector-7 stretch is what the synthetic track must honour; check that
  the stretched transfer does not shift the payload start relative to `buf+0x14`.
- **DMINTR's poll reads `$FFFC02` without RDRF** — reading clears RDRF but `ReadReceive` returns the
  last byte (`_rx`). Determine which of the two (byte never arrives / overwritten) happens under
  TOS before changing anything; `--scancode` posts `0x39` make at `f`, break `0xB9` at `f+4`.
- **DMINTR also writes IKBD commands `$12`/`$08`** — if the-st's IKBD answers them (or sends mouse
  bytes) into the ACIA, `_rx` would change; check the byte stream before blaming the keyboard
  handler.
- **Timing of the EmuTOS recipe**: Space@500 on al12 gives a different (later) text frame
  `e96b1898…`, Space@1000/1500 gives the trainer page `a825166e…`; the trainer prompt itself is the
  patched game's (`AUTO/LOADER.PRG`), not DMINTR's. Under TOS the desktop path adds boot time — the
  AUTO program starts before 6000 (cracktro digest `4db75ba0…` at 6000) but do not assume the
  EmuTOS frame numbers.
- **PPM vs PNG**: the digest to compare is the sha256 of `frame.ppm` (the harness `--frame-out`
  file); `frame.png` is a different encoding.

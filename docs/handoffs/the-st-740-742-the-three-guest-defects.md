# #740 / #741 / #742 — the three defects one guest found: the YM port-A latch, the video base read, the alert deadlock

> **Brief for whichever of the three tickets a session claims** (they are plain `bug`/`documentation`
> tickets, not children of map #743 — the map's handoff is `docs/handoffs/the-st-743-three-families.md`).
> Written 2027-01-02 from the #65 measurement session of 2027-01-01, base `60110d2f` + branch **`65-abl`**
> (`0027bbef`), where the workload that hit all three lives: `scripts/make-reference-disk.py`, FINDINGS
> §33.1 ("Found making it"). No code change has been made for any of the three; each ticket is a
> question plus a documentation gap plus (for #740/#741) a check to add.

| ticket | the question, one line | costs a guest | evidence |
|---|---|---|---|
| **[#740](https://github.com/laurentprudhon/the-st/issues/740)** | YM mixer `R7` bit 6 (`0x40`) is port A's direction and the floppy's drive/side select are port A's pins: a guest writing `R7 = 0x3E` deselects drive A. Board's rule or Hatari's? Document + check | every GEMDOS disk call hangs in TOS's floppy timeout | `disk_fdc_lost=12500`, `disk_dropouts=782`, `disk_fdc_search_revs=12`, Fread never returned; `R7 = 0x7E` → `disk_fdc_lost=0`, Fread `0x200` |
| **[#741](https://github.com/laurentprudhon/the-st/issues/741)** | A read of `$FF8201`/`$FF8203`/`$FF8205` answers the read net's held record, not the video base. What does the board return, and what goes in `design/video.md`? | a guest reading the base aims its blits at garbage (`$01003137`) and wrecks low memory — which in turn kills the FDC's DMA | base `$0F8000` (from `_v_bas_ad`), reads `0x00`, `0xFF`, `0x0F` |
| **[#742](https://github.com/laurentprudhon/the-st/issues/742)** | A GEMDOS floppy timeout inside a `--pexec` child (AES blocked in `Pexec(0)`) never recovers: the "drive A: not responding" alert is asked of an AES that cannot run. Faithful? Name it in `run.state` / `boot` | the run burns its wall time with `cpu_state=running` and no panic | child in GEMDOS 0x3F, post-trap witness word 0, frames completing in AES alert drawing (`a6=$8bcc`) |

The three are one chain: the guest wrote `R7 = 0x3E` (→ the FDC could not be selected) **and** read its
screen base from `$FF8201/03/05` (→ blits wrote over low memory and the DMA chip's buffers). Either
alone breaks the disk; together they produced the timeout that #742 is about, which is why they were
diagnosed together. Fixing either in a guest hides the other.

## 1. §0 — the one thing first: reproduce each in about a minute

Use the fixture's own assembler (import `scripts/make-reference-disk.py` as a module: `program()`,
`fat12_disk()`, `prg()`, or write a tiny guest with its `Asm` class). Each guest writes a witness to
`$F000` and spins; `boot --pexec 1140:A:\REFER.PRG --keep-frames --frames 1400 --peek F000:16` reads it.

```bash
cd <worktree on 65-abl>
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
dotnet build TheST.sln -c Release -v q --nologo
# witness guest, e.g. read the base bytes and store them at $F000..$F004:
#   move.b $FF8201.l,d0 -> move.l d0,$F000 ; same for $FF8203 -> $F004, $FF8205 -> $F008 ; bra *
tools/validation-harness/bin/Release/net11.0/validation-harness boot --frames 1400 --keep-frames \
  --floppy /tmp/guest.st --pexec '1140:A:\REFER.PRG' --peek F000:12 --peek 44e:4 --out /tmp/g
```

- **#741** reproduces with the read guest alone: expect `$44E` = `000f 8000` and the witness words
  `0000 0000` / `0000 00ff` / `0000 000f` (observed 2027-01-01; the guest then computes a base of
  `$00FFFF0F` and `$00FFFF0F + 0x3228 = $01003137`).
- **#740** reproduces with a guest that writes `R7 = $3E` (through `$FF8800`/`$FF8802`), then calls
  GEMDOS Fopen on `A:\REFER.DAT`: it never returns (`disk_fdc_lost` climbs, `disk_fdc_search_revs`
  rises), and the machine sits in #742's deadlock. With `R7 = $7E` the same guest reads 512 bytes.
- **#742** is then just "a failing disk path inside a `--pexec` child": `disk_fdc_lost > 0`,
  `disk_dropouts > 0`, the Fread witness stays 0, `cpu_state=running`, `panic_lives=00e006e0`
  (unchanged, no panic), frames keep completing. The trace (`--trace`, then look at the tail after
  the Fread trap) ends in AES code with `a6=$8bcc`.

## 2. #740 in detail — the YM mixer `R7` bit 6 and the floppy's drive/side lines

- **Model**: `src/TheST.Machine/Chips/Sound.cs:1873`
  `public byte PortA => (_r[7] & 0x40) != 0 ? _r[14] : (byte)0xFF;` — while `R7` bit 6 is clear, port A
  reads `0xFF` whatever `R14` (the port A latch) holds.
- **The board** (`research/standard-parts-implementation.md` §6.1): the floppy's side select and the two
  drive selects are PSG port A's pins — `IOA0` side, `IOA1` drive 0, `IOA2` drive 1, all active low.
  `0xFF` = no drive selected. So the direction bit gates the drive selection.
- **EmuTOS**: `include/psg.h` names `0x40` `PSG_PORTA_OUTPUT`; `bios/floppy.c` `set_psg_porta()` selects
  register `0xE` (port A data), reads the old latch, writes `(old & 0xf8) | n` and restores. It never
  sets `R7`; TOS/EmuTOS set the direction at boot, and a guest's mixer write can clear it.
- **The polarity question the ticket asks**: the model's rule (bit 6 *set* = port A output) is the
  opposite of the YM2149 datasheet's IOA direction bit (1 = input). EmuTOS's own name says "OUTPUT".
  Settle it against Hatari (`psg.c`/`sound.c` port A handling), Steem (`iow.cpp`), and the YM2149
  datasheet; quote the source in `design/sound-path.md` whichever way it lands.
- **Delivery**: a paragraph in `design/sound-path.md`'s YM register section (and a cross-line in
  `design/disk-path.md`'s drive-select paragraph), plus a `check-*` row (candidates: `check-disk`'s
  drive-selection rows in `tools/validation-harness/CheckDisk.cs`, or a `check-sound`): (a) with
  `R7` bit 6 clear, `PortA` reads `0xFF` and a GEMDOS read fails; (b) after the guest restores the bit
  the same read succeeds.
- **Trap**: EmuTOS's `set_psg_porta` restores whatever it read; the guest's `R7` value survives a
  GEMDOS call, so the failure is permanent until the guest rewrites `R7`. Do not "fix" the model
  without the source.

## 3. #741 in detail — a read of the video base bytes

- **Model**: `src/TheST.Machine/Chips/SystemControlUnit.Surface.cs:88-93` declares the read nets
  (`$FF8201` RVIDBHB, `$FF8203` RVIDBHM, `$FF8205/07/09` counter, `$FF820D` RVIDBHL, `$FF820F` line
  width, `$FF820A` sync); `ReadRegister` (`:165-169`) answers `HeldAt(address)` — the wire's last
  bus record; the decode in `SystemControlUnit.cs` around `:1462-1499` (the `case 0xFF8201 …` block)
  calls it for byte and word loads (a word load mirrors the byte into both lanes).
- **The doc gap**: `design/video.md:228-236` names `$FF8201`'s six-bit store mask (`& $3F`), `$FF820A`'s
  `$FC | stored` read image and the counter's read-only pair `$FF8207/09`, but nothing says what a
  read of the base bytes is supposed to return. On the board the base bytes are write-only and a read
  returns the video *counter* (or whatever the read net is tied to) — get the reference's own answer
  (Hatari `Video_ScreenBase_ReadByte`, Steem, the GSTMCU service-manual/DMA notes in `research/`).
- **Why a guest cares**: EmuTOS keeps `_v_bas_ad` (`$44E`) for exactly this reason; a guest that reads
  the register gets something that is not the base and its blits write `$01003137`-style addresses
  over low memory — including the DMA chip's buffers, which is how the FDC lost bytes.
- **Delivery**: `design/video.md`'s register table gains the read image of `$FF8200–$FF8206` (byte and
  word), a check pins it (a `check-phases` / `check-scu-registers` / `check-window` row: write a base,
  read the bytes back, assert the documented answer), and the sentence "a guest should read `$44E`".
- **Trap**: the model's `HeldAt` answers the last *record* on the read net, so the value can depend on
  what was written last (and on a word vs a byte load). Measure the read image with a guest that
  writes a known base first; do not assume `HeldAt` is what the board does.

## 4. #742 in detail — the alert that cannot be drawn under `Pexec(0)`

- **What happens**: the child is inside a GEMDOS trap (`Fopen`/`Fread` 0x3D/0x3F) → TOS's floppy code
  spins in `timeout_gpip` (`bios/mfp.c`: `while (hz_200 < next) if ((mfp->gpip & 0x20) == 0) return 0;`)
  → timeout → GEMDOS's critical-error path asks the AES (`form_alert`, "Drive A: is not responding")
  → the AES is suspended inside `Pexec(0)`, because `--pexec` (#719) installs a stub in a `_vblqueue`
  slot that calls `Pexec(0)` from the **desktop process** (`tools/validation-harness/PexecGuest.cs`,
  the stub body in `Stub(...)`). The machine advances frames, `cpu_state=running`, no panic, and the
  child's trap never returns (the post-trap witness word stays 0).
- **The question**: faithful (`a real ST does the same with a suspended AES`) or not? Check what the
  real GEMDOS/AES do: EmuTOS `bios/` critical error handler → `form_alert` lives in the AES; a
  `Pexec(0)`-suspended AES cannot run it. If faithful, write it in `design/disk-path.md` (or the
  emulator-limitations list) with the signature above; if not, the critical-error path is the bug.
- **The witness a fix should add**: a `run.state` line (or a `waits=` entry) naming the state, e.g.
  `child in GEMDOS 0x3F, waiting on GPIP5; AES alert pending — blocked in Pexec(0)`, and a `boot`
  that stops with the alert in its failure text instead of running out of frames. Both are harness
  work in `tools/validation-harness/BootCommand.cs` (the post-frame block that already computes
  `waits=`) — no `src/` change if the behaviour is faithful.
- **Trap**: a run in this state still *completes* frames (the AES's alert drawing runs) and exits 0,
  so a script that only checks the exit code calls it a pass. Check the child's witness, not the
  exit code (this is why §33's matrix carries progress words at `$F000+4n`).

## 5. Witnesses — what a closed ticket shows

| ticket | a fixed version must show |
|---|---|
| #740 | the design paragraph quotes the source; a check row asserts `PortA = 0xFF` with bit 6 clear and a GEMDOS read failing, and succeeding after the bit is restored; the model unchanged if the source agrees, changed (with a fold re-bless) if it does not |
| #741 | the read image in `design/video.md` (byte + word); a check writing a known base and asserting the reads; §33.1's guest bug retired in the doc |
| #742 | the sentence in the design doc (if faithful), the `run.state` line and the `boot` failure text; a check or a documented recipe that produces the state |

## 6. reading list

1. FINDINGS §33.1 ("Found making it, for the record") and §33.2's witness rules.
2. `scripts/make-reference-disk.py` — the `Asm` class and the comments on `R7` (`0x7E`) and
   `screen_offset()` (`_v_bas_ad`).
3. `src/TheST.Machine/Chips/Sound.cs:1873` (`PortA`), `:1361-1381` (`PublishRequest`), and
   `research/standard-parts-implementation.md` §6.1.
4. `src/TheST.Machine/Chips/SystemControlUnit.Surface.cs:88-93, 165-169` and
   `SystemControlUnit.cs` `:1462-1499`; `design/video.md:200-240`.
5. EmuTOS 1.4: `include/psg.h`, `bios/floppy.c` (`set_psg_porta`, `timeout_gpip`), `bios/mfp.c`.
6. `tools/validation-harness/PexecGuest.cs` (the stub), `BootCommand.cs` (the `waits=` block, the
   `pexec=` state line), `CheckDisk.cs` (drive-selection checks), `CheckPlay.cs` (how a witness is
   graded).
7. `docs/handoffs/the-st-743-three-families.md` §6 (the traps, same list in one place).

## 7. what not to do

- Do not change `src/TheST.Machine` without the source that settles it; any model change moves the
  folds and needs an owner re-bless (FINDINGS §33.3's E1 is the precedent: a small change that moved
  the digest and was not landed).
- Do not "fix" the fixture to work around a defect: it already avoids both (`R7 = 0x7E`, `$44E`).
- These are not wayfinder tickets: label them `bug`/`documentation`, close them with a resolution
  comment naming the commit, and leave map #743's frontier alone unless the owner adds them to it.

# #417 — Gods disk 1: the loading phase hangs after the title screen

> **EXECUTED — #417 is CLOSED (2026-12-19).** `609251fc` — FDC: cancel the published transfer on a
> new command or Force Interrupt (`Floppy.CancelTransfer`, the call at `Execute`'s head, and three
> `check-fdc` rows: the transfer's publication, the abort drop and the DRQ return). The record is
> [#417's closure comment](https://github.com/laurentprudhon/the-st/issues/417#issuecomment-7868085331).
> The gate is `runs/20261219T131026Z` (stdout saved in `gate-stdout.log`): every row green except the
> **G8** host row, `7.51 ms` against the `7.50` budget (desktop `6.91`, `frame_n=1329`); three clean
> re-runs of the row read `7.43 / 7.36 / 7.46 ms` at load `0.88 / 1.06 / 1.03`, and an alternating
> parent/child series at load `1.92 / 1.79 / 1.64` read parent `7.58 / 7.46 / 7.43` vs child
> `7.56 / 7.63 / 7.42` (the parent is red at the higher load too; the desktop deltas are within the
> #408 `G8_SLACK`). **The folds did not move**: colour `6b42ff6e… / 859b4816…`, desktop 939; mono
> `bba91c42… / 1bcfebfc…`, desktop 929 — both are the `scripts/cpu-shape-check.sh` bar; no blessing
> is asked for. The witness: `boot --frames 15000 --floppy store/b5a61f03c83e504c.stx --frame-out
> runs/20261219T131026Z/gods/screen.ppm --out runs/20261219T131026Z/gods` is `cpu_state=running`
> (`bus_faults=16`, `disk_dropouts=0`) and the frame is the **"PLEASE INSERT DISK 2"** prompt; the
> base tree HALTED at frame 10228 (`pc=0457a6`). The owner's music/voice note was compared to Hatari
> and filed as **#424** (`Sitting round 2 audio: the PSG level table is linear and the DMA level is
> 4x Hatari's`). **Next brief: `docs/handoffs/the-st-424-audio.md`.**

> **State 2026-12-19 (end of the sitting).** Branch **`419-421-sitting-round-2`** (worktree
> `/opt/data/the-st-wt/video-raster-design`), base `00cab344`. **#417 OPEN**; the audio half of the
> sitting (#416) is merged, the page fixes of this round are #419 (drive seek voices), #420 (UI version and
> cache headers), #421 (pad joins port 1) — none of those touch the machine.
>
> **What the owner added (2026-12-19):** *"i tested it in steem and hatari, and i get to disk 2 in both
> emulators, with emutos"*. So the guest takes the right branch on two reference emulators with the same
> OS: **the hang is our machine's defect**, not a protection scheme that refuses EmuTOS, and not a bad
> image. A fix must make `validation-harness boot --frames ... --floppy 9472acea4602a09d.stx` pass the
> LOADING GAME screen and reach the disk-2 prompt, with no fold moved without the owner's blessing.

## The symptom, reproducible

Image: `/opt/data/the-st/store/9472acea4602a09d.stx` (store entry `b5a61f03c83e504c.stx`, "Gods (Disk 1 of
2).stx" — 1.85 MB Pasti .stx). EmuTOS 1.4 UK (`roms/emutos-1.4/etos256uk.img`), colour.

```bash
cd /opt/data/the-st-wt/video-raster-design
export DOTNET_ROOT=/opt/data/.dotnet PATH=/opt/data/.dotnet:$PATH \
  DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  TMPDIR=/opt/data/cache/scratch-beam-raster
dotnet build tools/validation-harness/validation-harness.csproj   # Release for the long boot
H="dotnet tools/validation-harness/bin/Release/net11.0/validation-harness.dll"
$H boot --frames 10300 --floppy /opt/data/the-st/store/9472acea4602a09d.stx \
   --frame-out "$TMPDIR/g1.ppm" --out "$TMPDIR/gods" --ring --probe-every 5
```

Outcome on `00cab344` (and every tree since the boot reached the loading art): `boot: never reached the
desktop`; `run.state` ends **HALTED at frame 10228, `pc=0457a6 sp=ffffffee`**, `bus_faults=25`,
`exceptions=1 686 349` against `interrupts=1 673 764`, FDC parked idle (32 074 bursts, 927 commands,
288 dropouts, 50 multireads, track 5 sector 6). The picture freezes on the "LOADING GAME" art at frame
10221 (the title screen was drawn, the music is audible on the page but "not sure" for the owner).

The scratch probe used all sitting (`/opt/data/cache/scratch-beam-raster/soundprobe/Program.cs`,
`dotnet run -c Release -- <floppy|-> <frames> <wav> <csv>`, env `TRACE=1`, `DUMP=1`,
`DUMPRANGES="0x....:0x.."`, `PROLOGUE?`) boots the same image in the bare Machine without the Host; its
logs from the sitting (`gtrace2.log`, `gwin.log`, `gdump*.log`, `gods_ring/probes.log`) are in that scratch
directory (not committed). The full instruction/keys reconstruction is in issue #417's body.

## What the guest is doing (already established, do not re-derive)

- The loader runs in **trace mode (T=1)** and uses the exception vectors as its key store. Vector 9 (trace)
  = `0x021d20`; the handler `MOVEM.L D0/A0,-(A7); ANDI #$FBFF,SR` (masks IPL 7→3 so VBL/MFP can run inside
  it); `A0 = *(u32)0x000C` (vector 3); `key = *(u32)(A0−4) + *(u32)0x0008`; XORs the key into `(A0)` and
  `(A0)+4`; `A0 = *(u32)10(A7)` (the traced instruction's saved PC); writes `*(u32)0x000C = A0`; computes
  the same key; XORs `(A0)`/`(A0)+4`; `CMPI.W #$CF47,(-4,A0)` and `JSR (A2)` if equal; restores and `RTE`.
  A second handler lives at `0x021d64` for the earlier phase.
- Stage 1 (`0x0451e2` prologue, `MOVEM.L D2-D7/A0-A3,-(A7)`; loop at `0x04529a`: `MULU.W #$11,D0; ADDQ.L
  #1,D0; MOVE.W D0,(A0)+; DBF D1`) writes the `x×17+1 (mod 2¹⁶)` stream over `0x0452xx…0x04579c`; epilogue
  `0x045232` branches to `0x0457a2`.
- At `0x0457a2` the handler's XOR yields `MOVE.L (A3),(A0)` with **A3 = 0x00023C17 (odd)** and
  **A0 = 0xD046D48C (invalid)**; vector 3 was just set to `0x0457a2`, so the CPU faults back into the same
  instruction, pushes 14-byte group-0 frames until they overwrite the vectors, double bus fault, HALT.
- **Checked and ruled out**: the trace handler's XOR arithmetic; the LCG stream; the trace frame layout
  `[SR][PC]` at 10(A7) after the handler's MOVEM; opcode execution vs decrypted words for thousands of
  trace exceptions. The restored registers at the epilogue (`A3=0x23C17`, `A0=0xD046D48C`,
  `A1=0x2F3C0246`, `A2=0xA71F2F3C`, `D2=0xF04F9200`, …) are the caller-saved values of the previous stage —
  i.e. the bad state was computed by the decrypted code, not invented by the handler.

## Where the bug most likely lives (ranked, with the first probe for each)

Because Steem SSE and Hatari both pass with EmuTOS, look for a **machine-side difference that feeds the
loader wrong data or wrong exception timing** — one wrong seed word decrypts the next stage into the garbage
that faults above.

1. **Trace-exception vs interrupt delivery order / stack frame when an interrupt is pending.**
   The handler runs with IPL 3 and reads the saved PC at `10(A7)`; if a VBL (or MFP timer) interrupt is
   taken between a traced instruction and the trace exception, the frame the handler reads is not the one
   it assumes (or `*(u32)0x000C` is written with the wrong PC). The reference 68000 samples interrupts at
   the instruction boundary and takes the trace exception first or after? — check our `M68000`'s priority
   and the exact `Trace` + `Interrupt` ordering in `src/TheST.Machine/Cpu`. Probe: count trace exceptions
   whose immediately preceding boundary had a pending interrupt; print SR/IPL at each trace exception near
   frames 10200–10221 (`TRACE=1` + a temporary print of pending IPL at exception entry); compare with the
   expected `_hz_200`/VBL phase (the handler tolerates interrupts, so the ordering must be exact).
2. **The FDC/STX read path of the seed words** (track 5 sector 6 and whatever sector the loader reads
   next). 288 dropouts and 50 multireads in the run; check the bytes the guest reads against what Hatari +
   Pasti returns for the same command sequence. Probe: log (frame, drive, track, sector, side, `DRQ` data
   CRC or first 16 bytes) for every `ReadSector` in `Chips/Floppy.cs`, and diff with a Hatari trace
   (`--trace fdc` + `pasti`). A fuzzy/dropout mask delivering a different byte would produce exactly this
   kind of wrong key.
3. **Timer/VBL counts the loader reads** (`$FFFA01/$FFFA03`, `_hz_200` at `$04BA` / `0x0008` sources,
   GPIP0 light-pen/VBL pulse). The seed's dependence on `*(u32)0x0008 = 0x20928DC4` is still unexplained:
   find which instruction writes `0x0008` (the trace handler uses it!), and whether that value should be
   the same on Hatari. Probe: watchpoint on `$0008` in the scratch probe and list every writer with its
   frame/PC; compare the sequence with Hatari's debugger at the same point.
4. **MFP/SCU behaviour inside the handler**: the handler's `ANDI #$FBFF,SR` lets IPL 3 through, so a timer
   interrupt can preempt it and `RTE` inside the outer frame. Check that our MFP's in-service/IPL
   behaviour and the stacked SR are right at that moment (`check-mfp-trace` covers the known cases; this
   would be a new one).

## How to use Hatari/Steem as an oracle

The owner runs both and both pass with EmuTOS, so a trace from either is the reference. Practical plan:

- In Hatari with Pasti, boot the STX with EmuTOS 1.4 (the same image if possible), break at the
  equivalent of frame 10221 / `$0457a2` (Hatari's debugger: `b pc = $0457a2`, or a watchpoint on
  `$0008` / vector `$0C`), dump the same registers and memory windows (`$021d20`, `$045230`, `$045780`,
  `$000020`), and compare with `DUMPRANGES=...` / `gdump2.log` from the scratch probe.
- Run the same FDC command sequence in Hatari (`--trace fdc`) and in our `Chips/Floppy.cs`; the first
  diverging read (track/sector/side/bytes) is the defect.
- If Hatari's GDB stub is available, single-step from the last matching state to find the first
  instruction whose result differs — that names the chip, not the loader.

## Constraints and traps

- **Do not "fix" the protection** by patching the loader or the image; the image must run untouched, and
  the witness is the headless boot reaching the disk-2 prompt with the machine's own folds re-blessed only
  if the machine truly changed (a chip fix moves the folds: quote old/new colour+mono pairs and ask the
  owner's blessing — `the-st-68000-core` / `the-st-virtual-chips` rules).
- Any chip/timing change needs `scripts/validate.sh` (about 18 min; stop the owner's shell for G8) and the
  relevant golden trace rows. Keep the scratch probe's `TRACE=1` logs out of the repo.
- The image is a Pasti `.stx` with 288 dropouts/50 multireads in this run; do not assume our STX reader is
  faithful to Pasti — that is suspect #2, not a given.
- The sound of Gods' music on the page was "not sure" for the owner in this sitting; the audio-path fixes
  (#416/#419) are in the tree, so re-check the music once the game gets past LOADING GAME — do not file a
  separate audio defect before the game boots.
- Related open tickets: #417 (this), #412 (the owner's sitting), #415 (medium-res aspect ratio; wait for
  his ruling).

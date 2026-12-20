using System.Collections.Immutable;
using TheST.Emulator.Media;
using TheST.Machine;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

/// <summary>
/// <c>check-disk-mediach</c> — #290: a disk mounted while the machine runs, and the answer the guest
/// latches from it.
///
/// <para>
/// <b>Why the row had to exist.</b> `boot` mounted its <c>--floppy</c> at power-on and nothing could mount
/// mid-run, so the sentence #266 was closed on — *a disk inserted after boot opens without a reset* — had
/// no end-to-end witness: the chip's ladder in <c>check-drive</c> was all there was. The boot now takes
/// <c>--insert-at FRAME[:PATH]</c>, and this row walks the chain the machine walks.
/// </para>
///
/// <para>
/// <b>The chain, and the one link it cannot read.</b> The FDC's Type I status carries bit 6 <c>WPRT</c>,
/// whose meaning is EmuTOS's own: *"either there is no diskette inserted, or the inserted diskette is
/// write-protected"* (<c>bios/floppy.c</c>, "Handling of media change"). `flopvbl` samples one drive's
/// status every eighth VBL and latches it into <c>finfo[n].wplatch</c>; `flop_mediach` answers
/// <c>MEDIACHANGE</c> when a latched high falls to low. <c>finfo</c> is a C static in BSS and the shipped
/// <c>.sym</c> carries only <c>floppy.o</c>'s section symbol (<c>$3138</c>, against <c>_flopvbl</c> at
/// <c>$00e06778</c>), so the latch's own cell is not peekable portably — the row grades the two ends that
/// are: the byte the chip answers, and the guest that is still running afterwards.
/// </para>
/// </summary>
internal static class DiskMediachChecks
{
    const string DefaultImage = "roms/emutos-1.4/etos256uk.img";

    /// <summary>
    /// The frame the boot has settled on the desktop. #452: the boot's own floppy probe sits in
    /// EmuTOS's `_timeout_gpip` on one 3 s or 1.5 s timeout per empty-drive attempt (the duration
    /// follows the MOTORON bit `flopvbl` latches), and the branch's four-clock bus makes one
    /// attempt fewer before the desktop app draws — desktop text executes at frame 1124 (was 939
    /// on the parent) and the last probe timeout ends at frame 1304; 1 400 is past it on both.
    /// </summary>
    const int DesktopFrame = 1_400;

    /// <summary><c>flopvbl</c> takes one drive an eighth VBL, so two drives are sampled inside 16 — 64 is four passes.</summary>
    const int AfterFrames = 64;

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;
        string image = args.Length > 0 ? args[0] : DefaultImage;
        if (!File.Exists(image))
        {
            Console.Error.WriteLine($"check-disk-mediach: no image at {image}");
            return 1;
        }

        Console.WriteLine("check-disk-mediach — #290: a disk mounted while the machine runs, and the answer the guest latches");
        Console.WriteLine();

        var machine = new MachineModel();
        machine.LoadRom(File.ReadAllBytes(image));
        machine.Start();

        long frameTicks = Ticks.Frame;
        RunTo(machine, frameTicks, DesktopFrame);

        // ---- 1. the empty drive, read the way the guest reads it -------------------------------
        ushort? before = Sample(machine, frameTicks, AfterFrames, out long beforeAt);

        Check(before is { } empty && (empty & 0x40) != 0,
            "the desktop's empty drive answers `WPRT` high — bit 6 is \"no diskette or write-protected\"",
            before is { } b ? $"status ${b:x2} on drive A at machine time {beforeAt}" : "drive A was never selected in 64 frames");

        uint drvbitsBefore = machine.PeekLong(0x4C2);
        int nflopsBefore = machine.PeekWord(0x4A6);
        long commandsBefore = machine.Disk.Fdc.Commands;
        long accessesBefore = machine.Disk.Reads;

        // ---- 2. the mount, at the machine's own instant, into a machine already running ---------
        long mountTime = machine.Engine.MachineTime;
        machine.Disk.Drive(0).Insert(DiskMedia.Formatted(), mountTime);

        Check(machine.Disk.Drive(0).Media is not null && machine.Disk.Drive(0).MediaVersion == 1,
            "a formatted disk mounts on the machine's own instant, the drive taking it at once",
            $"mounted at machine time {mountTime}, version {machine.Disk.Drive(0).MediaVersion}");

        // ---- 3. the answer after the guest has sampled it --------------------------------------
        ushort? after = Sample(machine, frameTicks, AfterFrames, out long afterAt);

        Check(after is { } mounted && (mounted & 0x40) == 0,
            "after the mount the same read answers `WPRT` clear — the high→low the BIOS latches is in the byte",
            after is { } a ? $"status ${a:x2} on drive A at machine time {afterAt}, was ${before:x2}" : "drive A was never selected in 64 frames");

        // ---- 4. what did *not* move: the drive list -------------------------------------------
        uint drvbitsAfter = machine.PeekLong(0x4C2);
        int nflopsAfter = machine.PeekWord(0x4A6);

        Check(drvbitsBefore == drvbitsAfter && nflopsBefore == nflopsAfter,
            "the drive list did not move — the medium is not the drive (`_drvbits` $4C2, `_nflops` $4A6)",
            $"_drvbits ${drvbitsBefore:x8} → ${drvbitsAfter:x8}, _nflops {nflopsBefore} → {nflopsAfter}");

        // ---- 5. and the guest kept running ----------------------------------------------------
        long ran = (machine.Engine.MachineTime - mountTime) / frameTicks;

        Check(ran >= AfterFrames - 1 && machine.Video.Frame.Length > 0,
            "the machine ran on past the mount — its own frames, the picture still being built",
            $"{ran} frame(s) after the mount, {machine.Video.Frame.Length} words of picture");

        Console.WriteLine();
        Console.WriteLine($"the guest's own accounting, quoted and not asserted: {machine.Disk.Fdc.Commands} FDC command(s) "
            + $"({machine.Disk.Fdc.Commands - commandsBefore} after the mount), {machine.Disk.Reads} disk access(es) "
            + $"({machine.Disk.Reads - accessesBefore} after it) — the BIOS samples the status in `flopvbl` and reads "
            + "nothing until something asks it to, which is the desktop's next access of the drive, not this row's business");
        Console.WriteLine();

        // ---- 6. the long track — a preserved disk's track is not 6 250 bytes (#303) -------------
        // The disk the owner inserted is a Pasti `.stx` whose tracks are 6 233 bytes, and the read path
        // had two roundings standing between an instant and its byte (`Floppy.ByteInstant` floors, and
        // `TransferIndex` re-derived the index from elapsed time). On a nominal 6 250-byte track they
        // cancel exactly — 1 024 ticks a byte — so every fixture this repo had was blind to it; on a
        // long track the DMA took some bytes twice and skipped others, the chip's LOST bit latched, and
        // `decode_error()` in `bios/floppy.c` reads LOST as `EDRVNR`: the desktop's *"Drive A: is not
        // responding"* on a disk the machine had just mounted.
        //
        // The guest that asks is the boot's own `A:` probe — three reads of the boot sector and its
        // checksum, at frames ~195–347, which is the owner's second sentence ("powering the machine on
        // with rick dangerous in the disk drive has no effect"). A machine already at the desktop does
        // not re-read a disk the drive list never changed, so the row is a boot: a second machine, the
        // preserved track in A at power-on, and the bit the BIOS turns into the error.
        var preserved = new MachineModel();
        preserved.LoadRom(File.ReadAllBytes(image));
        preserved.Disk.Drive(0).Insert(LongMedia(), 0);
        preserved.Start();
        RunTo(preserved, frameTicks, LongTrackFrames);

        Check(preserved.Disk.Fdc.Commands > 0 && preserved.Disk.Bursts > 0,
            "the boot's `A:` probe runs the controller — the guest asks the drive for a sector",
            $"{preserved.Disk.Fdc.Commands} command(s), {preserved.Disk.Bursts} burst(s), {preserved.Disk.Fdc.Interrupts} INTRQ edge(s)");

        Check(preserved.Disk.Fdc.LostBytes == 0,
            "and not one byte of it is lost — LOST is what the BIOS's `decode_error` reads as EDRVNR",
            $"LostBytes {preserved.Disk.Fdc.LostBytes}");

        Check(preserved.Disk.Fdc.Interrupts > 0,
            "the read ends with the completion the driver waits for, not a command left BUSY",
            $"{preserved.Disk.Fdc.Interrupts} INTRQ edge(s) over {preserved.Disk.Fdc.Commands} command(s)");

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "disk-mediach PASS — the empty drive answers `WPRT` high, the mount clears it, the drive list unmoved and the machine still running"
            : $"disk-mediach FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>How long the long-track row watches the guest: a sector is 32 bursts of sixteen bytes, and the AES asks again and again.</summary>
    const int LongTrackFrames = 400;

    /// <summary>A preserved `.stx` track's length: not a whole number of ticks a byte.</summary>
    const int LongTrackBytes = 6_283;

    /// <summary>
    /// A preserved track — 6 250 bytes of the standard layout plus 33 bytes of gap, the fixture
    /// `check-cadence` grades the cadence with (#128/#129). Nothing is loaded and no file is read: the
    /// per-track length is the media's own declaration, which is what the `.stx` readers build.
    /// </summary>
    static DiskMedia LongMedia()
    {
        var bytes = new byte[LongTrackBytes];
        DiskLayout.StandardTrack(0, 0).CopyTo(bytes, 0);
        Array.Fill(bytes, DiskLayout.Gap, DiskLayout.TrackBytes, LongTrackBytes - DiskLayout.TrackBytes);

        var media = new DiskMedia(length: LongTrackBytes);
        media.SetTrack(new TrackMap(0, 0, LongTrackBytes, bytes.ToImmutableArray(), DiskLayout.Describe(bytes), media.Version));
        return media;
    }

    /// <summary>Runs frames 1..<paramref name="frame"/> the way a boot does — boundaries, never a slice.</summary>
    static void RunTo(MachineModel machine, long frameTicks, int frame)
    {
        for (int index = 1; index <= frame; index++)
        {
            machine.Engine.Run(index * frameTicks);
        }
    }

    /// <summary>
    /// Runs frames until drive A is the one the guest has selected — `flopvbl` rotates through PSG port A,
    /// so the instant is the guest's own and the status read at it is the byte that guest latched.
    /// </summary>
    /// <remarks>
    /// #452: the settled desktop leaves the drive <i>deselected</i> between VBLs (the boot's own
    /// probe now runs through <c>flopvbl</c>'s five-second deselect), so the guest's selection is
    /// only visible inside the VBL handler a few hundred ticks after the frame boundary. The scan
    /// walks each frame's first 4 000 ticks at one bus cycle's resolution (16 ticks) and takes the
    /// first instant at which the guest has drive A selected and the controller is idle.
    /// </remarks>
    static ushort? Sample(MachineModel machine, long frameTicks, int frames, out long at)
    {
        long start = machine.Engine.MachineTime;
        long first = ((start + frameTicks - 1) / frameTicks) * frameTicks;   // the next frame boundary
        long acceptFrom = start + frameTicks;   // a window the guest opened before this call is not its sample
        ushort? found = null;
        at = start;

        for (int index = 0; index < frames; index++)
        {
            long boundary = first + (index * frameTicks);

            // #452: the settled desktop leaves the drive deselected between VBLs, so the guest's own
            // selection — flopvbl's, inside the VBL handler a few thousand ticks wide — is only
            // visible inside the frame. Walk the frame at 512 ticks (the selection windows measured
            // > 1 000) and take the first instant at which the guest has drive A selected and the
            // controller is idle: anything else is a command's status, not the answer the latch sees.
            for (long step = 0; step <= frameTicks; step += 512)
            {
                machine.Engine.Run(boundary + step);
                if (found is null && machine.Engine.MachineTime >= acceptFrom
                    && machine.Disk.SelectedDrive == 0 && !machine.Disk.Fdc.Running)
                {
                    at = machine.Engine.MachineTime;
                    found = machine.Disk.Fdc.Status(at);
                }
            }
        }

        return found;
    }

    static void Check(bool condition, string what, string? detail = null)
    {
        if (condition)
        {
            Console.WriteLine($"   ok    {what}{(detail is null ? string.Empty : $" — {detail}")}");
            return;
        }

        _failures++;
        Console.WriteLine($"   FAIL  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }
}

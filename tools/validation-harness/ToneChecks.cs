// ============================================================================================
// check-tone — #252: a disk that plays a tone, graded without ears.
//
// Nothing in this tree made a sound, so M1's sound row ("tones from a title, the slider's gain, no
// clicks") and #233's listening half ("a tone in pitch for a minute") could not be taken by anyone.
// This row is the headless half of the witness `scripts/make-tone-disk.py` writes:
//
//   1. the **door** — the image's boot sector sums to $1234, which is what makes TOS jump into it, and
//      its code is the four PSG writes the tone needs. A sector TOS skips is silent for the wrong
//      reason, and a row written against it would grade an idle machine and read `peak 0` honestly;
//   2. the **machine** — EmuTOS boots from drive A, the boot sector runs, and the PSG's register file
//      is read back through the chip: R0/R1 are the period, R7 the mixer, R8 the volume, put there by
//      a guest's own MOVE.B and not by a test poking a latch;
//   3. the **period**, not the amplitude — the committed 250 kHz block is a square wave whose toggle
//      distance is the register pair's own N. `peak > 0` would pass a DC offset, so the reading is the
//      mean distance between the square's own level transitions (about the waveform's midpoint — the
//      block is unipolar since #424's measured table), against `125 000 / N` hertz.
//
// The clock is the model's: 2 MHz ÷ 16 = 125 kHz of tone clock (`Sound.cs`, `design/sound-path.md` §4),
// and one block entry a 250 kHz step. A4 at 440 Hz is N = 284 — `$1C`/`$01`, not the ticket's `$8A2`,
// which is 2210 and would be 56.6 Hz.
//
// Debug only, like every row that runs the machine.
// ============================================================================================

using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Media;
using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class ToneChecks
{
    static int _failures;

    /// <summary>The PSG's tone clock: 2 MHz ÷ 16, the divisor its counters apply.</summary>
    const int ToneClock = 125_000;

    /// <summary>The block's own rate: one entry a 128-tick step, 250 kHz.</summary>
    const int BlockRate = 250_000;

    /// <summary>
    /// Frames allowed for TOS to read sector 0 and jump into it: the boot scan is the end of EmuTOS's own
    /// start-up, after its device probes, and the desktop of a diskless boot lands at frame 1 123.
    /// </summary>
    const int BootFrames = 1200;
    const int ToneFrames = 6;

    /// <summary>Frames a diskless boot is given to reach `lmc1992_init`: the probe runs inside the BIOS'
    /// start-up, well before the desktop (which lands at 1 123 frames on this image), so a boot that has
    /// not opened the mixer by here never will.</summary>
    const int MixerFrames = 400;

    internal static int Run(string[] args)
    {
        _failures = 0;

        string image = args.Length > 0 ? args[0] : string.Empty;
        string rom = args.Length > 1 ? args[1] : "roms/emutos-1.4/etos256uk.img";

        if (image.Length == 0 || !File.Exists(image))
        {
            Console.Error.WriteLine(
                "check-tone: no disk image — write one first: python3 scripts/make-tone-disk.py runs/<stamp>/tone.st");
            return 1;
        }

        if (!File.Exists(rom))
        {
            Console.Error.WriteLine($"check-tone: no boot image at {rom}");
            return 1;
        }

        Console.WriteLine($"check-tone — #252: a disk that plays a tone ({Path.GetFileName(image)}, {Path.GetFileName(rom)})");
        Console.WriteLine();

        byte[] disk = File.ReadAllBytes(image);
        int period = TheDoor(disk);
        if (period <= 0)
        {
            Console.WriteLine();
            Console.WriteLine($"tone FAIL — {_failures} assertion(s)");
            return 1;
        }

        TheMachineOpensItsMixer(File.ReadAllBytes(rom));
        TheTone(File.ReadAllBytes(image), File.ReadAllBytes(rom), period);

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine(
                "tone PASS — sector 0 sums to $1234 and programs R0=$" + (period & 0xFF).ToString("X2")
                + " R1=$" + (period >> 8).ToString("X2") + ", "
                + $"the guest runs it, and the machine's 250 kHz block is a square wave at {ToneClock / period} Hz "
                + $"(one toggle every {period} entries, a full period every {2 * period})");
            return 0;
        }

        Console.WriteLine($"tone FAIL — {_failures} assertion(s)");
        return 1;
    }

    // =========================================================================================
    // 1. The door — the checksum TOS wants, and the code behind it.
    // =========================================================================================
    static int TheDoor(byte[] disk)
    {
        Console.WriteLine("1. the door — the boot sector's 256 words, and the four writes behind them");

        Check(disk.Length >= DiskLayout.DataBytes,
            "the image has a sector 0 to read",
            $"{disk.Length:N0} byte(s)");

        int checksum = 0;
        for (int index = 0; index < 256; index++)
        {
            checksum = (checksum + ((disk[index * 2] << 8) | disk[index * 2 + 1])) & 0xFFFF;
        }

        Check(checksum == 0x1234,
            "sector 0's 256 big-endian words sum to $1234 — the one thing that makes TOS jump into it (blkdev.c's bootcheck)",
            "$" + checksum.ToString("X4") + " over 256 word(s)");

        // The guest, read out of the sector as a program: BRA.S past the BPB, then MOVE.B pairs at $FF8800/$FF8802.
        // The guest, read out of the sector as a program: `MOVE.B #imm,$FF8800` is 13 FC 00 imm 00 FF 88 00
        // — the opcode, an extension word whose low byte is the immediate, then the address — and the pair's
        // data write follows it. `MOVE.W #imm,$FF88xx` is 33 FC, the Microwire's words. Both are eight bytes.
        var writes = new Dictionary<int, byte>();
        int microwire = 0;
        bool maskWritten = false;
        int at = 0x20;
        int selected = -1;

        // The guest, read out of the sector as a program. Every instruction is eight bytes, so the walk is
        // one instruction at a time: `MOVE.B #imm,$FF8800` selects a PSG register (the immediate is its
        // number), `MOVE.B #imm,$FF8802` writes the selected one, `MOVE.W #imm,$FF8922/$FF8924` is a
        // Microwire frame or the mask, and the `DBRA` between them is the wait a transfer needs.
        while (at + 7 < DiskLayout.DataBytes)
        {
            if (disk[at] == 0x13 && disk[at + 1] == 0xFC
                && disk[at + 4] == 0x00 && disk[at + 5] == 0xFF && disk[at + 6] == 0x88)
            {
                if (disk[at + 7] == 0x00)
                {
                    selected = disk[at + 3];
                }
                else if (disk[at + 7] == 0x02 && selected >= 0)
                {
                    writes[selected] = disk[at + 3];
                }
            }
            else if (disk[at] == 0x33 && disk[at + 1] == 0xFC
                     && disk[at + 4] == 0x00 && disk[at + 5] == 0xFF && disk[at + 6] == 0x89)
            {
                microwire++;
                maskWritten |= disk[at + 7] == 0x24;
            }
            else if (!(disk[at] == 0x30 && disk[at + 1] == 0x3C && disk[at + 2] == 0x00 && disk[at + 3] == 0x60
                       && disk[at + 4] == 0x51 && disk[at + 5] == 0xC8))
            {
                break;
            }

            at += 8;
        }

        Check(disk[0] == 0x60 && writes.Count >= 4,
            "and its code is a BRA past the BPB followed by MOVE.B writes to $FF8800 / $FF8802",
            writes.Count + " register write(s) from offset $20: "
            + string.Join(", ", writes.OrderBy(pair => pair.Key).Select(pair => "R" + pair.Key + "=$" + pair.Value.ToString("X2"))));

        // **The mixer TOS would have opened, if this machine's TOS opened it.** The PSG reaches the mix only
        // through the LMC1992, whose power-up volume is -80 dB: a tone nobody un-mutes is `peak 0`, and that is
        // silence for the mixer's reason rather than the chip's. The guest sets the mask and the six registers
        // `lmc1992_init` sets, so the row's tone is the chip's and not a TOS state's.
        Check(microwire == 0 && !maskWritten,
            "and the guest writes no Microwire word at all — the mixer it plays through is the machine's own (#291)",
            microwire + " word write(s) to $FF8924/$FF8922, mask " + (maskWritten ? "set" : "untouched"));

        int period = writes.TryGetValue(0, out byte fine) && writes.TryGetValue(1, out byte coarse)
            ? ((coarse & 0x0F) << 8) | fine
            : 0;

        Check(period > 0 && writes.TryGetValue(7, out byte mixer) && (mixer & 0x01) == 0 && (mixer & 0x08) != 0,
            "the period is the register pair's own 12 bits, and the mixer enables tone A with the noise off",
            period > 0
                ? "R0=$" + writes[0].ToString("X2") + " R1=$" + writes[1].ToString("X2") + " — N = " + period
                  + ", " + (ToneClock / period) + " Hz; R7=$" + writes.GetValueOrDefault(7).ToString("X2")
                : "no period in the sector");

        Check(writes.TryGetValue(8, out byte volume) && volume > 0,
            "and channel A's volume is set, so the square is not mixed at zero",
            "R8=$" + writes.GetValueOrDefault(8).ToString("X2"));

        Console.WriteLine();
        return period;
    }

    // =========================================================================================
    // 2. The machine opens its own mixer — no guest at all, and TOS's own `lmc1992_init` (#291).
    // =========================================================================================
    // The fact a real STE's boot has, and this model's did not: `detect_dmasound` reads $FF8901 (SCNTL,
    // which answers) and $FF8941 (the Falcon's `gpx_data_port`, which must fault), so `has_microwire`
    // is 1 and the BIOS opens the LMC1992 itself. Before #291's decode both reads answered, TOS took the
    // machine for a Falcon, and the mix sat at -80 dB whatever a guest programmed.
    static void TheMachineOpensItsMixer(byte[] rom)
    {
        Console.WriteLine("2. the machine's own mixer — an empty boot, and TOS's `lmc1992_init`");

        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(rom);
        machine.Start();
        long frameTicks = TheST.Machine.Ticks.Frame;

        int openAt = -1;
        for (int frame = 1; frame <= MixerFrames; frame++)
        {
            machine.Engine.Run(frame * frameTicks);
            if (machine.Sound.LmcVolume == 40 && machine.Sound.LmcPsgPasses)
            {
                openAt = frame;
                break;
            }
        }

        Check(openAt > 0,
            "an empty boot ends with the LMC open — TOS probed this machine, found an STE, and programmed the mixer",
            openAt > 0
                ? "open at frame " + openAt + ": volume " + machine.Sound.LmcVolume + " (0 dB is 40), input "
                  + machine.Sound.LmcInput + ", the PSG passes: " + machine.Sound.LmcPsgPasses
                : "volume " + machine.Sound.LmcVolume + " (0 dB is 40), input " + machine.Sound.LmcInput
                  + " after " + MixerFrames + " frames — `has_microwire` is still 0, so the mix stays at -80 dB");

        Check(machine.Sound.MicrowireTransfers >= 6 && machine.Sound.LmcFrames >= 6,
            "and the words are TOS's own — the volume, both faders, both tone bands and the PSG's input",
            machine.Sound.MicrowireTransfers + " Microwire transfer(s), " + machine.Sound.LmcFrames
            + " LMC frame(s), " + machine.Sound.MicrowireAborts + " abort(s)");

        Console.WriteLine();
    }

    // =========================================================================================
    // 3. The tone — the guest runs, and the block carries the period.
    // =========================================================================================
    static void TheTone(byte[] disk, byte[] rom, int period)
    {
        Console.WriteLine("3. the tone — the guest runs, and the committed block's square wave");

        var machine = new MachineModel(TheST.Machine.Monitor.Colour);
        machine.LoadRom(rom);

        string path = WriteTemporary(disk);
        LoadedImage mounted = DiskImageLoader.Open(path);
        try
        {
            machine.Disk.Drive(0).Insert(mounted.Media, 0);
            machine.Start();
            long frameTicks = TheST.Machine.Ticks.Frame;

            // TOS's own boot: the floppy probe, the boot sector's read, and the jump. The register file is
            // the witness that the jump happened — nothing else in a booted TOS writes R7 = $3E.
            // The boot buffer's own pointer: `_dskbufp` ($4C6 in the image's .sym) is where TOS keeps the
            // address it read sector 0 to, and `blkdev_hdv_boot` calls the sector from there. Watching it is
            // what tells "TOS never read the disk" from "TOS read it and skipped it" from "the guest ran".
            int readAt = -1;
            int enteredAt = -1;
            int jumpedAt = -1;
            uint buffer = 0;
            for (int frame = 1; frame <= BootFrames; frame++)
            {
                machine.Engine.Run(frame * frameTicks);
                buffer = (uint)machine.PeekLong(0x4C6);
                if (readAt < 0 && buffer != 0 && machine.PeekWord(buffer) == 0x601E)
                {
                    readAt = frame;          // our sector's own first word is in TOS's boot buffer
                }

                if (readAt > 0 && enteredAt < 0 && machine.Cpu.PC >= buffer && machine.Cpu.PC < buffer + 512)
                {
                    enteredAt = frame;       // the CPU is inside the sector it was handed
                }

                if (machine.Sound.Psg(7) == 0x3E)
                {
                    jumpedAt = frame;
                    break;
                }
            }


            Check(jumpedAt > 0,
                "EmuTOS reads sector 0, jumps into the guest, and the guest programs the mixer — a boot sector TOS skipped leaves R7 at its reset value",
                jumpedAt > 0
                    ? "TOS read sector 0 into $" + buffer.ToString("X6") + " at frame " + readAt
                      + ", entered it at frame " + enteredAt + ", and the guest programmed the mixer by frame " + jumpedAt
                      + ": R0=$" + machine.Sound.Psg(0).ToString("X2") + " R1=$" + machine.Sound.Psg(1).ToString("X2")
                      + " R7=$" + machine.Sound.Psg(7).ToString("X2") + " R8=$" + machine.Sound.Psg(8).ToString("X2")
                    : "R7 still $" + machine.Sound.Psg(7).ToString("X2") + " after " + BootFrames + " frames");

            if (jumpedAt <= 0)
            {
                return;
            }

            // A few frames of tone, so the block read is a whole frame of it and not the half the guest
            // started in.
            for (int frame = 1; frame <= ToneFrames; frame++)
            {
                machine.Engine.Run((jumpedAt + frame) * frameTicks);
            }

            Check(machine.Sound.LmcVolume == 40 && machine.Sound.LmcPsgPasses && machine.Sound.LmcFrames >= 6,
                "the machine's own boot opened the LMC — 0 dB and the PSG selected into the mix, with no Microwire word from the guest (#291)",
                "volume " + machine.Sound.LmcVolume + " (0 dB is 40), input " + machine.Sound.LmcInput
                + ", the PSG passes: " + machine.Sound.LmcPsgPasses + ", " + machine.Sound.LmcFrames
                + " LMC frame(s) — TOS's own six, the sector's parse being zero word writes");

            Check(machine.Sound.Psg(0) == (period & 0xFF) && machine.Sound.Psg(1) == (period >> 8),
                "the chip holds the guest's period — read back through the register file, not from the sector",
                "R0=$" + machine.Sound.Psg(0).ToString("X2") + " R1=$" + machine.Sound.Psg(1).ToString("X2") + " for N = " + period);

            ReadOnlySpan<short> block = machine.Sound.Block;
            int entries = machine.Sound.BlockCount;
            Check(entries > 4 * period,
                "the committed block is long enough to hold four periods of the tone",
                $"{entries:N0} entries at 250 kHz, a period every {2 * period}");

            (int crossings, double mean, int peak) = Measure(block, entries);
            double hertz = crossings > 0 ? mean > 0 ? BlockRate / (2.0 * mean) : 0 : 0;

            Check(peak > 0,
                "the block is not silence — the tone reached the mix",
                $"peak {peak:N0} of 32 767");

            // **The period, not the amplitude.** A DC level passes `peak > 0` and has no transitions at
            // all, so the row's claim is the distance between the square's own level transitions: N
            // entries a toggle, 2N a period — read about the waveform's midpoint, the block being
            // unipolar since #424's measured table.
            Check(crossings >= 8 && Math.Abs(mean - period) <= 1.0,
                $"the square's toggles are {period} entries apart — 125 000 / N hertz, read off the level transitions",
                $"{crossings} transition(s), mean distance {mean:F2} entries ({hertz:F2} Hz against {ToneClock / period} Hz), peak {peak:N0}");

            Check(machine.Sound.ToneToggles(0) > 0,
                "and the chip's own counter agrees: channel A has toggled",
                $"{machine.Sound.ToneToggles(0):N0} toggle(s)");
        }
        finally
        {
            TryDelete(path);
        }
    }

    /// <summary>
    /// The block's level transitions: the square's two levels (0 and the channel's level — the block
    /// is unipolar since #424's measured table), the midpoint halfway between them, every entry whose
    /// side of the midpoint differs from its predecessor's, the mean distance between them, and the
    /// peak. The left channel is every other entry (the block is interleaved stereo).
    /// </summary>
    static (int Edges, double Mean, int Peak) Measure(ReadOnlySpan<short> block, int entries)
    {
        int edges = 0;
        long first = -1, last = -1;
        int peak = 0;
        int low = short.MaxValue, high = short.MinValue;

        for (int index = 0; index < entries; index++)
        {
            int sample = block[index * 2];
            peak = Math.Max(peak, Math.Abs(sample));
            low = Math.Min(low, sample);
            high = Math.Max(high, sample);
        }

        int mid = (low + high) / 2;
        int side = 0;

        for (int index = 0; index < entries; index++)
        {
            int sample = block[index * 2];
            int now = sample > mid ? 1 : sample < mid ? -1 : 0;

            if (now != 0 && side != 0 && now != side)
            {
                edges++;
                if (first < 0)
                {
                    first = index;
                }

                last = index;
            }

            if (now != 0)
            {
                side = now;
            }
        }

        double mean = edges > 1 && last > first ? (double)(last - first) / (edges - 1) : 0;
        return (edges, mean, peak);
    }

    static string WriteTemporary(byte[] disk)
    {
        string path = Path.Combine(Path.GetTempPath(), $"the-st-tone-{Environment.ProcessId}.st");
        File.WriteAllBytes(path, disk);
        return path;
    }

    static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // a fixture that outlives the run is the temp directory's problem, not the row's
        }
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"         {measured}");
        if (!condition)
        {
            _failures++;
        }
    }
}

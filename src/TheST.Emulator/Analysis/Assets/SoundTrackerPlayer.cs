using System.Collections.Immutable;
using TheST.Emulator.Analysis.Disassembly;

namespace TheST.Emulator.Analysis.Assets;

/// <summary>
/// The relocatable SNDH player for a tracker driver (#487): the driver's 8 070 bytes with every
/// absolute 32-bit reference to its own region listed for rebasing, a subtune table (SNDH subtune
/// 0..8 → the channel-table booking) and a small init shim that, at load time, computes the load
/// delta from its own PC, rebases the listed longwords, then calls the driver's
/// <c>sound_timer_install</c> and <c>sound_play(booking, 1)</c>.
///
/// <para><b>What is relocated:</b> the driver addresses its own state cells and two tables with
/// absolute-long operands and writes the Timer A vector with an absolute immediate
/// (<c>move.l #$00036C0E,$134</c>, the reference S3's measurement named) — the scanner decodes the
/// engine's four code spans with the tree's own reader and lists every absolute-long operand and
/// long immediate whose value lies in the driver's region. Play stays the driver's
/// <c>sound_tick</c> (offset 0x1FC) and exit its <c>psg_reset</c> (offset 0).</para>
/// </summary>
public static class SoundTrackerPlayer
{
    /// <summary>The wrapped image, the rebased longword offsets and the entry offsets (driver-relative).</summary>
    public sealed record PlayerImage(
        byte[] Image,
        ImmutableArray<int> Relocations,
        ImmutableArray<int> SubtuneBookings,
        ImmutableArray<ushort> Shim,
        ImmutableArray<int> ShimSites,
        int ShimOffset,
        int CodeOffset,
        int Init,
        int Exit,
        int Play);

    /// <summary>
    /// Find the 32-bit fields inside the driver's code spans that hold an address in the driver's
    /// own region: every absolute-long operand and every long immediate (the Timer A vector).
    /// </summary>
    public static ImmutableArray<int> FindRelocations(byte[] driver)
    {
        ArgumentNullException.ThrowIfNull(driver);
        var found = ImmutableArray.CreateBuilder<int>();
        uint low = TrackerLayout.OriginalBase;
        uint high = TrackerLayout.OriginalBase + TrackerLayout.RegionBytes;

        foreach ((int start, int end) in TrackerLayout.CodeSpans)
        {
            int at = start;
            while (at < end)
            {
                Instruction instruction = SoundTrackerDriver.InstructionAt(driver, at)
                    ?? throw new InvalidDataException($"the driver does not decode at 0x{at:X3}");
                foreach (Operand operand in instruction.Operands)
                {
                    uint value;
                    if (operand.Kind == OperandKind.AbsoluteLong && operand.EffectiveAddress >= low && operand.EffectiveAddress < high)
                    {
                        value = operand.EffectiveAddress;
                    }
                    else if (operand.Kind == OperandKind.Immediate && operand.Value >= low && operand.Value < high && operand.Size == 2)
                    {
                        value = operand.Value;
                    }
                    else
                    {
                        continue;
                    }

                    int site = -1;
                    for (int probe = at + 2; probe + 4 <= at + instruction.Length; probe += 2)
                    {
                        if (SoundTrackerDriver.Long(driver, probe) == value)
                        {
                            if (site >= 0)
                            {
                                throw new InvalidDataException($"the instruction at 0x{at:X3} carries 0x{value:X8} twice: the rebase site is ambiguous");
                            }

                            site = probe;
                        }
                    }

                    if (site < 0)
                    {
                        throw new InvalidDataException($"the instruction at 0x{at:X3} names 0x{value:X8} in an operand but the long is not in its words");
                    }

                    found.Add(site);
                }

                at += instruction.Length;
            }
        }

        found.Sort();
        return found.ToImmutable();
    }

    /// <summary>Wrap the driver as a relocatable SNDH player: subtune 0..8 → its booking, play = sound_tick, exit = psg_reset.</summary>
    public static PlayerImage Wrap(SoundTrackerDriver driver, IEnumerable<SndhTag>? tags = null)
    {
        ArgumentNullException.ThrowIfNull(driver);
        byte[] driverBytes = driver.Bytes.ToArray();
        ImmutableArray<int> relocations = FindRelocations(driverBytes);

        var bookings = ImmutableArray.CreateBuilder<int>(TrackerLayout.SongCount);
        for (int song = 0; song < TrackerLayout.SongCount; song++)
        {
            int booking = driver.SongBookings[song];
            if (booking < 0)
            {
                throw new InvalidDataException($"song {song} has no music booking in the channel table: subtune {song} cannot be mapped");
            }

            bookings.Add(booking);
        }

        int relTableAt = driverBytes.Length;
        int subtuneTableAt = relTableAt + 2 + (relocations.Length * 4);
        int shimAt = subtuneTableAt + (bookings.Count * 2);
        ImmutableArray<ushort> shim = BuildShim(shimAt, relTableAt, subtuneTableAt);
        int codeLength = shimAt + (shim.Length * 2);

        var code = new byte[codeLength];
        driverBytes.CopyTo(code, 0);
        WriteWord(code, relTableAt, (ushort)relocations.Length);
        for (int index = 0; index < relocations.Length; index++)
        {
            WriteLong(code, relTableAt + 2 + (index * 4), (uint)relocations[index]);
        }

        for (int index = 0; index < bookings.Count; index++)
        {
            WriteWord(code, subtuneTableAt + (index * 2), (ushort)bookings[index]);
        }

        for (int index = 0; index < shim.Length; index++)
        {
            WriteWord(code, shimAt + (index * 2), shim[index]);
        }

        byte[] image = Sndh.Wrap(code, shimAt, TrackerLayout.PsgReset, TrackerLayout.SoundTick, tags);
        SndhImage read = Sndh.Read(image);
        if (read.Init != shimAt || read.Exit != TrackerLayout.PsgReset || read.Play != TrackerLayout.SoundTick
            || !read.Code.AsSpan().SequenceEqual(code))
        {
            throw new InvalidDataException("the wrapped player image does not read back to its own code and entries");
        }

        // The shim's displacements and its self-offset, recorded for the witness: the lea's target
        // minus the extension word's address, the subi's immediate and the table addresses.
        ImmutableArray<int> sites =
        [
            relTableAt,
            subtuneTableAt,
            shimAt,
        ];

        return new PlayerImage(image, relocations, bookings.ToImmutable(), shim, sites, shimAt, read.CodeOffset, read.Init, read.Exit, read.Play);
    }

    /// <summary>
    /// The shim's words, in order, with its two PC-relative displacements and its self-offset
    /// computed from the layout. Hand-assembled; the checks decode every word through the tree's
    /// reader and the machine run witnesses the behaviour.
    /// </summary>
    static ImmutableArray<ushort> BuildShim(int shimAt, int relTableAt, int subtuneTableAt)
    {
        var words = new List<ushort>();
        void Emit(params ushort[] list) => words.AddRange(list);

        Emit(0x48E7, 0xF0F0);                                   // movem.l d0-d3/a0-a3,-(sp)
        Emit(0x3600);                                           // move.w d0,d3                ; d3 = subtune
        Emit(0x41FA, 0xFFFE);                                   // lea 0(pc),a0                ; a0 = the lea's own address
        Emit(0x2008);                                           // move.l a0,d0
        int self = shimAt + 6;
        Emit(0x0480, (ushort)(self >> 16), (ushort)self);       // subi.l #self,d0             ; d0 = code base
        Emit(0x2040);                                           // movea.l d0,a0
        Emit(0x2208);                                           // move.l a0,d1
        Emit(0x0481, (ushort)(TrackerLayout.OriginalBase >> 16), (ushort)(TrackerLayout.OriginalBase & 0xFFFF)); // subi.l #$00367FC,d1 ; d1 = delta
        int leaRelAt = shimAt + (words.Count * 2);
        Emit(0x45FA, unchecked((ushort)(short)(relTableAt - (leaRelAt + 2))));    // lea relTable(pc),a2
        Emit(0x341A);                                           // move.w (a2)+,d2             ; the rebase count
        Emit(0x670E);                                           // beq.s after                ; none → skip (target = shim + 0x32)
        Emit(0x5342);                                           // subq.w #1,d2               ; dbf counts down from n-1
        Emit(0x201A);                                           // loop: move.l (a2)+,d0
        Emit(0x2640);                                           // movea.l d0,a3
        Emit(0xD7C8);                                           // adda.l a0,a3                ; a3 = code base + offset
        Emit(0xD393);                                           // add.l d1,(a3)               ; withdraw the load delta
        Emit(0x51CA, 0xFFF6);                                   // dbf d2,loop
        int leaSubAt = shimAt + (words.Count * 2);
        Emit(0x45FA, unchecked((ushort)(short)(subtuneTableAt - (leaSubAt + 2)))); // after: lea subtuneTable(pc),a2
        Emit(0x0C43, 0x0009);                                   // cmpi.w #$0009,d3
        Emit(0x6502);                                           // bcs.s in-range
        Emit(0x7600);                                           // moveq #0,d3                 ; out of range → subtune 0
        Emit(0x3003);                                           // in-range: move.w d3,d0
        Emit(0xD040);                                           // add.w d0,d0                 ; subtune × 2
        Emit(0xD4C0);                                           // adda.w d0,a2
        Emit(0x3012);                                           // move.w (a2),d0              ; booking
        Emit(0x7201);                                           // moveq #1,d1                 ; replay flag
        Emit(0x4EA8, (ushort)TrackerLayout.SoundTimerInstall);  // jsr sound_timer_install(a0)
        Emit(0x4EA8, (ushort)TrackerLayout.SoundPlay);          // jsr sound_play(a0)
        Emit(0x4CDF, 0x0F0F);                                   // movem.l (sp)+,d0-d3/a0-a3
        Emit(0x4E75);                                           // rts
        return [.. words];
    }

    static void WriteWord(byte[] target, int at, ushort value)
    {
        target[at] = (byte)(value >> 8);
        target[at + 1] = (byte)value;
    }

    static void WriteLong(byte[] target, int at, uint value)
    {
        target[at] = (byte)(value >> 24);
        target[at + 1] = (byte)(value >> 16);
        target[at + 2] = (byte)(value >> 8);
        target[at + 3] = (byte)value;
    }
}

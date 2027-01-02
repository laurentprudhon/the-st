// ============================================================================================
// check-scu-registers — #133, block 1: the System Control Unit's register block answers a load
// because the design gives the address a **read net**, and never because a model chose to mirror
// its store.
//
// The design draws the two nets separately (study §3.5): the state is `RLC` cells read through
// `SAB` sense bits, and each software-visible register has a `W…` and an `R…` twin — `WVIDBHB`
// beside `RVIDBHB`, `WCONFIGB` beside `RCONFIGB`, `WSFB*`/`RSFB*`. That is why `$FF8001` reads
// back its bank-size field (the study's open question q9, settled by the netlist rather than by an
// emulator): it has `RCONFIG`, not a mirror.
//
// **The list below is written from the net names, never read from the chip.** An expectation taken
// from the implementation cannot fail, and this check exists precisely for the failure no digest
// can see: `ReadRegister` answering `_regs[i]` for every address is a block that passes every
// digest, every trace and every boot, and proves nothing about the part.
//
// The sweep is $FF8000–$FF8265, one class per address, and no address unclassified:
//
//   read net        the design draws an `R…` twin — a store is answered back, or, for the video
//                   counter's pair, the counter itself (#134's block 2 built it)
//   write only      a store latches into the cell bank; a load leaves the idle image
//   another package the two windows the decode hands to Video (the palette, the Shifter)
// ============================================================================================

using TheST.Machine.Chips;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class RegisterChecks
{
    static int _failures;

    /// <summary>The sweep, and it is the ticket's own bounds.</summary>
    const uint First = 0xFF8000;
    const uint Last = 0xFF8265;

    /// <summary>
    /// The design's **read** nets inside the sweep (study §3.5). Nine addresses, and every one is a
    /// net the drawings name:
    ///
    /// <code>
    /// $FF8001  RCONFIG     the MMU's bank sizes and address mapping   (sheet 3)
    /// $FF8201  RVIDBHB    video base, high byte                       (sheet 4)
    /// $FF8203  RVIDBHM    video base, middle byte                     (sheet 12)
    /// $FF8205  VCOUNTHI   video counter, high byte (STE, writable)    (sheet 15 / #341)
    /// $FF8207  VCOUNTMI   video counter, middle byte                  (sheet 15)
    /// $FF8209  VCOUNTLO   video counter, low byte                     (sheet 15)
    /// $FF820A  SYNCSEL    the sync selector's stored bit              (sheet 29, study §5.6)
    /// $FF820D  RVIDBHL    video base, low byte (STE)                  (sheet 15 / #341)
    /// $FF820F  RLOCH      line width / high byte                     (sheet 15)
    /// </code>
    /// </summary>
    static readonly uint[] ReadNets =
    [
        0xFF8001, 0xFF8201, 0xFF8203, 0xFF8205, 0xFF8207, 0xFF8209, 0xFF820A, 0xFF820D, 0xFF820F,
    ];

    /// <summary>
    /// The video counter triple (`$FF8205`/`$FF8207`/`$FF8209`; #341): on the STE all three answer
    /// the running counter and all three are writable, unlike the model’s old `$FF8205` base-low /
    /// `$FF8207`/`$FF8209` pair.
    /// </summary>
    static readonly uint[] CounterPair = [0xFF8205, 0xFF8207, 0xFF8209];

    const uint PaletteFirst = 0xFF8240, PaletteLast = 0xFF825F;
    const uint ShifterFirst = 0xFF8260, ShifterLast = 0xFF8265;

    internal static int Run()
    {
        _failures = 0;

        Console.WriteLine("check-scu-registers — #133: the block's read nets, written down once (study §3.5)");
        Console.WriteLine();

        var machine = new MachineModel();
        SystemControlUnit scu = machine.SystemControlUnit;

        Coverage(scu);
        TheReadNetsAnswer(scu);
        NothingElseAnswers(scu);
        TheStoresLatch(scu);
        TheCounterPair(scu);
        TheThreeBaseBytes(scu);
        TheConfigField(scu);
#if DEBUG
        TheBusPath();
#endif

        Console.WriteLine();
        Console.WriteLine(_failures == 0
            ? "scu-registers PASS — the block's nets, and no counted gap left"
            : $"scu-registers FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // ---- 1. every address in the sweep is classified, once -----------------------------------

    static void Coverage(SystemControlUnit scu)
    {
        Console.WriteLine("the sweep — $FF8000–$FF8265, one class per address");

        int readNets = 0, palette = 0, shifter = 0, writeOnly = 0;
        bool oneClassEach = true;
        string firstDouble = string.Empty;

        for (uint address = First; address <= Last; address++)
        {
            int classes =
                (IsReadNet(address) ? 1 : 0)
                + (address is >= PaletteFirst and <= PaletteLast ? 1 : 0)
                + (address is >= ShifterFirst and <= ShifterLast ? 1 : 0);

            if (classes > 1)
            {
                oneClassEach = false;
                if (firstDouble.Length == 0)
                {
                    firstDouble = $"${address:X6} is in {classes} classes";
                }
            }

            readNets += IsReadNet(address) ? 1 : 0;
            palette += address is >= PaletteFirst and <= PaletteLast ? 1 : 0;
            shifter += address is >= ShifterFirst and <= ShifterLast ? 1 : 0;
            writeOnly += IsWriteOnly(address) ? 1 : 0;
        }

        int total = (int)(Last - First + 1);

        Check(oneClassEach && readNets + palette + shifter + writeOnly == total,
            "every address in the range is exactly one class — no address unaccounted for",
            $"{Program.Number(total)} addresses: {readNets} read net(s), " +
            $"{palette} palette, {shifter} Shifter, {Program.Number(writeOnly)} write only" +
            (firstDouble.Length == 0 ? string.Empty : $" — {firstDouble}"));

        Check(readNets == ReadNets.Length,
            "the design's read-net list is the nine the sweep meets, and the sweep meets only those",
            $"{ReadNets.Length} address(es) named, {readNets} found");
        Console.WriteLine();
    }

    // ---- 2. the read nets answer what was stored --------------------------------------------

    static void TheReadNetsAnswer(SystemControlUnit scu)
    {
        Console.WriteLine("the read nets — a store is answered back, twice, with two different bytes");

        foreach (uint address in ReadNets)
        {
            if (IsCounter(address))
            {
                continue;   // read-only, and the byte is the counter's: its own row below
            }

            bool answered = true;
            string detail = string.Empty;

            foreach (byte value in new byte[] { 0x5A, 0xC3 })
            {
                scu.WriteRegister(address, value);
                byte measured = scu.ReadRegister(address);
                byte expected = address == 0xFF8001 ? (byte)(value & 0x0F)
                    : address == 0xFF8201 ? (byte)(value & 0x3F)   // #388: base high keeps six bits
                    : address == 0xFF820A ? (byte)(0xFC | value)   // #388: bits 2-7 forced high
                    : value;

                if (answered && measured != expected)
                {
                    answered = false;
                    detail = $"${address:X6} = {measured:X2}, the store put {expected:X2}";
                }
            }

            Check(answered, $"${address:X6} answers the byte its write net latched",
                answered ? $"${address:X6}: 5A → 5A, C3 → C3" : detail);
        }

        Console.WriteLine();
    }

    // ---- 3. and nothing else does -----------------------------------------------------------

    static void NothingElseAnswers(SystemControlUnit scu)
    {
        Console.WriteLine("the mirroring defect — no address outside the list answers a byte");

        int answering = 0;
        string firstWrong = string.Empty;

        for (uint address = First; address <= Last; address++)
        {
            if (address is >= PaletteFirst and <= ShifterLast)
            {
                continue;   // another package's window: asserted below, not answered here
            }

            scu.WriteRegister(address, 0xA5);

            // STE void-zero locations read $00 and ignore stores (#387); they are not read nets.
            if (!SystemControlUnit.IsVoidZero(address) && scu.ReadRegister(address) != SystemControlUnit.NoReadImage)
            {
                answering++;
                if (firstWrong.Length == 0)
                {
                    firstWrong = $"${address:X6} answered {scu.ReadRegister(address):X2}";
                }
            }
        }

        Check(answering == ReadNets.Length,
            "only the design's read nets answer — a block that mirrors its store fails this row",
            $"{answering} answering addresses of {Program.Number(Last - First + 1)} swept, " +
            $"{ReadNets.Length} on the design's list" +
            (firstWrong.Length == 0 ? string.Empty : $" — {firstWrong}"));

        Check(scu.ReadRegister(0xFF8200) == SystemControlUnit.NoReadImage
              && scu.ReadRegister(0xFF8265) == SystemControlUnit.NoReadImage,
            "the windows' edges float: $FF8200 has no net and $FF8265 is the Shifter's",
            $"$FF8200 = {scu.ReadRegister(0xFF8200):X2}, $FF8265 = {scu.ReadRegister(0xFF8265):X2}");

        Check(scu.ReadRegister(0xFF820B) == 0x00 && scu.HeldAt(0xFF820B) == 0x00,
            "the STE void-zero location $FF820B reads $00 and holds no state (#387)",
            $"$FF820B = {scu.ReadRegister(0xFF820B):X2}, held = {scu.HeldAt(0xFF820B):X2}");

        Check(!SystemControlUnit.HasReadNet(PaletteFirst) && !SystemControlUnit.HasReadNet(ShifterFirst)
              && !SystemControlUnit.HasReadNet(ShifterLast),
            "the palette and the Shifter windows are decoded out of this block, not answered by it",
            $"$FF8240–$FF825F and $FF8260–$FF8265: another package's read nets (Video's)");
        Console.WriteLine();
    }

    // ---- 4. a store latches whether or not a read net exists ---------------------------------

    static void TheStoresLatch(SystemControlUnit scu)
    {
        Console.WriteLine("the write side — the cell bank latches every store the decode accepts");

        bool latched = true;
        string detail = string.Empty;
        int checkedStores = 0;

        for (uint address = First; address <= Last; address++)
        {
            if (IsCounter(address) || address is >= PaletteFirst and <= ShifterLast
                || address == 0xFF8001 || SystemControlUnit.IsVoidZero(address))
            {
                continue;   // no write net here, a four-bit field, or a void-zero location (#387)
            }

            byte value = (byte)(0x37 ^ (address & 0xFF));
            scu.WriteRegister(address, value);
            checkedStores++;

            if (scu.HeldAt(address) != value)
            {
                latched = false;
                if (detail.Length == 0)
                {
                    detail = $"${address:X6} holds {scu.HeldAt(address):X2}, the store put {value:X2}";
                }
            }
        }

        Check(latched, "every accepted store reaches the cell bank, read net or not",
            $"{Program.Number(checkedStores)} store(s), 0 difference(s)" +
            (detail.Length == 0 ? string.Empty : $" — {detail}"));
        Console.WriteLine();
    }

    // ---- 5. the counter's pair is read-only --------------------------------------------------

    static void TheCounterPair(SystemControlUnit scu)
    {
        Console.WriteLine("the counter triple — `$FF8205`/`$FF8207`/`$FF8209` are the running address, and STE writes move it");

        scu.WriteRegister(0xFF8205, 0x12);
        scu.WriteRegister(0xFF8207, 0x34);
        scu.WriteRegister(0xFF8209, 0x56);

        bool moved = scu.VideoAddress == 0x123456;
        bool answersCounter =
            scu.ReadRegister(0xFF8205) == 0x12
            && scu.ReadRegister(0xFF8207) == 0x34
            && scu.ReadRegister(0xFF8209) == 0x56
            && SystemControlUnit.HasReadNet(0xFF8205) && SystemControlUnit.HasReadNet(0xFF8207)
            && SystemControlUnit.HasReadNet(0xFF8209)
            && SystemControlUnit.HasWriteNet(0xFF8205) && SystemControlUnit.HasWriteNet(0xFF8207)
            && SystemControlUnit.HasWriteNet(0xFF8209);

        Check(moved,
            "stores to the counter triple compose into the running video address (STE writes are live)",
            $"$FF8205/07/09 = 12/34/56 → VideoAddress ${scu.VideoAddress:X6}");
        Check(answersCounter,
            "all three addresses answer the running counter bytes and have read and write nets",
            $"$FF8205 = {scu.ReadRegister(0xFF8205):X2}, $FF8207 = {scu.ReadRegister(0xFF8207):X2}, " +
            $"$FF8209 = {scu.ReadRegister(0xFF8209):X2} (video counter ${scu.VideoAddress:X6})");
        Console.WriteLine();
    }

    // ---- 6. the video base's three bytes are three registers ---------------------------------

    static void TheThreeBaseBytes(SystemControlUnit scu)
    {
        Console.WriteLine("the video base — `$FF8201`/`$FF8203`/`$FF820D` are the three bytes on STE");

        scu.WriteRegister(0xFF8201, 0x12);
        scu.WriteRegister(0xFF8203, 0x34);
        scu.WriteRegister(0xFF820D, 0x56);

        bool independent =
            scu.ReadRegister(0xFF8201) == 0x12
            && scu.ReadRegister(0xFF8203) == 0x34
            && scu.ReadRegister(0xFF820D) == 0x56
            && scu.VideoBase == 0x123456;

        Check(independent,
            "the three bytes of the base are three registers, and the low byte drives VideoBase",
            $"$FF8201 = 12, $FF8203 = 34, $FF820D = 56 after writing 12/34/56; VideoBase = ${scu.VideoBase:X6}");

        scu.WriteRegister(0xFF8201, 0x22);
        bool resetByHigh = scu.ReadRegister(0xFF820D) == 0 && scu.VideoBase == 0x223400;
        scu.WriteRegister(0xFF8203, 0x44);
        bool resetByMid = scu.ReadRegister(0xFF820D) == 0 && scu.VideoBase == 0x224400;
        Check(resetByHigh && resetByMid,
            "on STE writing base high or middle resets base-low `$FF820D` to zero",
            $"after $FF8201 ← 22: $FF820D = {scu.ReadRegister(0xFF820D):X2}; after $FF8203 ← 44: " +
            $"VideoBase = ${scu.VideoBase:X6}");

        // #741 — the read image of $FF8200–$FF8206: the base bytes are read/write latches that
        // answer their store; the even addresses beside them have no read net and answer the idle
        // image $FF; the counter triple answers the running counter, not the base
        // (design/video.md §4's 2027-01-02 note; Hatari IoMem tables + Steem ior.cpp).
        scu.WriteRegister(0xFF8201, 0x0F);
        scu.WriteRegister(0xFF8203, 0x80);
        scu.WriteRegister(0xFF820D, 0x00);

        Check(scu.ReadRegister(0xFF8201) == 0x0F && scu.ReadRegister(0xFF8203) == 0x80
              && scu.ReadRegister(0xFF820D) == 0x00,
            "byte reads of the base answer the stored latch — $FF8201 = $0F, $FF8203 = $80, $FF820D = $00 for base $0F8000",
            $"$FF8201 = {scu.ReadRegister(0xFF8201):X2}, $FF8203 = {scu.ReadRegister(0xFF8203):X2}, $FF820D = {scu.ReadRegister(0xFF820D):X2}");

        Check(scu.ReadRegister(0xFF8200) == SystemControlUnit.NoReadImage
              && scu.ReadRegister(0xFF8202) == SystemControlUnit.NoReadImage
              && scu.ReadRegister(0xFF8204) == SystemControlUnit.NoReadImage
              && scu.ReadRegister(0xFF8206) == SystemControlUnit.NoReadImage,
            "the even addresses $FF8200/$FF8202/$FF8204/$FF8206 have no read net — they answer the idle image $FF, not the base",
            $"$FF8200 = {scu.ReadRegister(0xFF8200):X2}, $FF8202 = {scu.ReadRegister(0xFF8202):X2}, " +
            $"$FF8204 = {scu.ReadRegister(0xFF8204):X2}, $FF8206 = {scu.ReadRegister(0xFF8206):X2}");

        byte counterHigh = (byte)((scu.VideoAddress >> 16) & 0xFF);
        Check(scu.ReadRegister(0xFF8205) == counterHigh && scu.ReadRegister(0xFF8205) != 0xFF,
            "$FF8205 answers the video counter's high byte, not the base high byte (the counter is the STE's third byte of the triple)",
            $"$FF8205 = {scu.ReadRegister(0xFF8205):X2} (counter ${scu.VideoAddress:X6}, high {counterHigh:X2}), base high $FF8201 = {scu.ReadRegister(0xFF8201):X2}");
        Console.WriteLine();
    }

    // ---- 8. every read net answered over the guest's bus path ----------------------------------

#if DEBUG
    static void TheBusPath()
    {
        Console.WriteLine("the bus path — every read net answers over the bus, not only through ReadRegister");

        var bench = new BusBench();
        long at = 1_000;
        var expected = new List<(uint Address, byte Value, string Name)>();

        void WriteRead(uint address, byte value, string name, byte? readValue = null)
        {
            // A byte register is reached with a byte cycle: `$FF820A` is the even one here, and a
            // word step would put the high byte in SYNCSEL and the low byte in the `$FF820B` hole
            // (#340's lane law; odd addresses become byte accesses on their own). The sound frame
            // base/top masks are the part's (#372): high bytes keep six bits ($3F) and low bytes
            // clear bit 0 ($FE), so the readback is the masked store.
            byte stored = address switch
            {
                0xFF8903 or 0xFF890F => (byte)(value & 0x3F),
                0xFF8907 or 0xFF8913 => (byte)(value & 0xFE),
                _ => value,
            };
            bench.Write(at, address, value, bytes: true);
            at += 8_192;
            bench.Read(at, address, bytes: true);
            expected.Add((address, readValue ?? stored, name));
            at += 8_192;
        }

        WriteRead(0xFF8001, 0x05, "RCONFIG");
        WriteRead(0xFF8201, 0x12, "video base high");
        WriteRead(0xFF8203, 0x34, "video base middle");
        WriteRead(0xFF820D, 0x56, "video base low");
        WriteRead(0xFF820A, 0x02, "SYNCSEL", 0xFE);   // #388: readback forces bits 2-7 high
        WriteRead(0xFF820F, 0x01, "line width");
        WriteRead(0xFF8901, 0x00, "SCNTL");
        WriteRead(0xFF8903, 0xA1, "sound base high");
        WriteRead(0xFF8905, 0xB2, "sound base middle");
        WriteRead(0xFF8907, 0xC3, "sound base low");
        WriteRead(0xFF890F, 0x11, "sound top high");
        WriteRead(0xFF8911, 0x22, "sound top middle");
        WriteRead(0xFF8913, 0x33, "sound top low");

        // The sound counter's read-only triple: stores change nothing, and while the channel is
        // stopped the reads answer the programmed frame base (the last base written above:
        // 21/B2/C2 after the #372 masks, #373) rather than the idle image ($FF) or zero.
        bench.Write(at, 0xFF8909, 0x5A);
        at += 8_192;
        bench.Read(at, 0xFF8909);
        expected.Add((0xFF8909, 0x21, "sound counter high"));
        at += 8_192;
        bench.Write(at, 0xFF890B, 0x5A);
        at += 8_192;
        bench.Read(at, 0xFF890B);
        expected.Add((0xFF890B, 0xB2, "sound counter middle"));
        at += 8_192;
        bench.Write(at, 0xFF890D, 0x5A);
        at += 8_192;
        bench.Read(at, 0xFF890D);
        expected.Add((0xFF890D, 0xC2, "sound counter low"));
        at += 8_192;

        bench.RunTo(at + 8_192);

        bool all = bench.Driver.Answers.Count == expected.Count;
        for (int i = 0; i < expected.Count && i < bench.Driver.Answers.Count; i++)
        {
            if ((byte)(bench.Driver.Answers[i] & 0xFF) != expected[i].Value)
            {
                all = false;
            }
        }

        if (!all)
        {
            for (int i = 0; i < expected.Count; i++)
            {
                Console.WriteLine($"  {expected[i].Address:X6} ({expected[i].Name}): expected {expected[i].Value:X2}, "
                    + $"answered {(i < bench.Driver.Answers.Count ? $"{(byte)(bench.Driver.Answers[i] & 0xFF):X2}" : "nothing")}");
            }
        }

        Check(all,
            "every read net in the System Control Unit and sound register pages answers through the guest's bus path (sound base/top masked at the store, stopped count answering the frame base)",
            $"{bench.Driver.Answers.Count} of {expected.Count} reads answered as recorded");

        // #741 — a word load at the even address beside the base composes the even lane's idle
        // image ($FF: no read net) with the odd lane's base latch — the #340 lane law on an 8-bit
        // register (design/video.md §4's 2027-01-02 note: $FF8200 = $FF0F, $FF8202 = $FF80).
        var words = new BusBench();
        long wordAt = SystemControlUnit.LineTicks / 2;
        words.Write(wordAt, 0xFF8201, 0x0F, bytes: true);
        wordAt += 8_192;
        words.Write(wordAt, 0xFF8203, 0x80, bytes: true);
        wordAt += 8_192;
        words.Read(wordAt, 0xFF8200);
        wordAt += 8_192;
        words.Read(wordAt, 0xFF8202);
        words.RunTo(wordAt + 8_192);

        bool worded = words.Driver.Answers.Count == 2
            && words.Driver.Answers[0] == 0xFF0F
            && words.Driver.Answers[1] == 0xFF80;
        Check(worded,
            "word reads at $FF8200/$FF8202 compose the idle even byte $FF above the base latch — $FF0F and $FF80 for base $0F8000",
            words.Driver.Answers.Count == 2
                ? $"$FF8200 = {words.Driver.Answers[0]:X4}, $FF8202 = {words.Driver.Answers[1]:X4}"
                : $"{words.Driver.Answers.Count} answers for two reads");

        // the counter triple: base = $123456 (high/mid/low through the bus), then the triple is
        // read during a blank line, where the reload has put the counter on the base: all three
        // bytes are the counter's, not 0xFF.
        var counter = new BusBench();
        long counterAt = SystemControlUnit.LineTicks / 2;

        counter.Write(counterAt, 0xFF8201, 0x12);
        counterAt += 1_000;
        counter.Write(counterAt, 0xFF8203, 0x34);
        counterAt += 1_000;
        counter.Write(counterAt, 0xFF820D, 0x56);
        counterAt += 1_000;

        // #492: the base latches are read only at the `FRAME` pulse (the field's wrap), so the
        // triple is read in the field after the stores — the wrap has reloaded $123456 by then.
        // After reset the machine is 60 Hz: a field is 263 lines of 2 032 ticks.
        long readAt = (263L * 2_032) + 4_596;
        counter.Read(readAt, 0xFF8205);
        counter.Read(readAt + 500, 0xFF8207);
        counter.Read(readAt + 1_000, 0xFF8209);
        counter.RunTo(readAt + (2 * SystemControlUnit.LineTicks));

        bool triple =
            counter.Driver.Answers.Count == 3
            && (byte)(counter.Driver.Answers[0] & 0xFF) == 0x12
            && (byte)(counter.Driver.Answers[1] & 0xFF) == 0x34
            && (byte)(counter.Driver.Answers[2] & 0xFF) == 0x56;

        Check(triple,
            "the counter triple answers over the bus with the running counter bytes (base low included)",
            counter.Driver.Answers.Count == 3
                ? $"$FF8205 = {(byte)(counter.Driver.Answers[0] & 0xFF):X2}, $FF8207 = {(byte)(counter.Driver.Answers[1] & 0xFF):X2}, " +
                  $"$FF8209 = {(byte)(counter.Driver.Answers[2] & 0xFF):X2}"
                : $"{counter.Driver.Answers.Count} answers for three reads");

        // STE counter writes over the bus: 65/43/20 moves the running address and the triple reads back.
        // #408 re-base: the counter is the live address (two bytes per fetched word on the line's
        // own grid, design §5), so the stores and the reads sit in the line's pre-fetch stretch —
        // the 176 ticks after its start, when no word has been issued and the address stands still
        // (was: four fixed offsets from line 2's start under the old slot law).
        var writer = new BusBench();
        long writeAt = (2 * SystemControlUnit.LineTicks) + 4;
        writer.Write(writeAt, 0xFF8205, 0x65);
        writeAt += 50;
        writer.Write(writeAt, 0xFF8207, 0x43);
        writeAt += 50;
        writer.Write(writeAt, 0xFF8209, 0x20);
        long afterWrite = (2 * SystemControlUnit.LineTicks) + 156;
        writer.Read(afterWrite, 0xFF8205);
        writer.Read(afterWrite + 5, 0xFF8207);
        writer.Read(afterWrite + 10, 0xFF8209);
        writer.RunTo(afterWrite + (2 * SystemControlUnit.LineTicks));

        bool written =
            writer.Driver.Answers.Count == 3
            && (byte)(writer.Driver.Answers[0] & 0xFF) == 0x25   // $65 masked to the 22-bit space (#391)
            && (byte)(writer.Driver.Answers[1] & 0xFF) == 0x43
            && (byte)(writer.Driver.Answers[2] & 0xFF) == 0x20;

        Check(written,
            "STE stores to $FF8205/$FF8207/$FF8209 over the bus move the running counter (high byte masked to $3F, #391)",
            writer.Driver.Answers.Count == 3
                ? $"$FF8205 = {(byte)(writer.Driver.Answers[0] & 0xFF):X2} (wrote $65, masked to $25), $FF8207 = {(byte)(writer.Driver.Answers[1] & 0xFF):X2}, " +
                  $"$FF8209 = {(byte)(writer.Driver.Answers[2] & 0xFF):X2}"
                : $"{writer.Driver.Answers.Count} answers for three reads");

        Console.WriteLine();
    }
#endif

    // ---- 7. RCONFIG keeps its four bits ------------------------------------------------------

    static void TheConfigField(SystemControlUnit scu)
    {
        Console.WriteLine("`RCONFIG` — the bank-size field and the two bits above it (sheet 3, study §5.5)");

        scu.WriteRegister(0xFF8001, 0xF3);
        Check(scu.ReadRegister(0xFF8001) == 0x03,
            "the four decoded bits latch and the four above them are not storage",
            "WCONFIG ← F3 reads back 03");

        scu.WriteRegister(0xFF8001, 0x04);
        Check(scu.ReadRegister(0xFF8001) == 0x04,
            "1 MB is code 1 in bits [3:2] — the value the machine boots with",
            "WCONFIG ← 04 reads back 04");
        Console.WriteLine();
    }

    // ---- the classes -------------------------------------------------------------------------

    static bool IsReadNet(uint address)
    {
        foreach (uint net in ReadNets)
        {
            if (net == address)
            {
                return true;
            }
        }

        return false;
    }

    static bool IsCounter(uint address)
    {
        foreach (uint net in CounterPair)
        {
            if (net == address)
            {
                return true;
            }
        }

        return false;
    }

    static bool IsWriteOnly(uint address) =>
        !IsReadNet(address) && !IsCounter(address)
        && address is not (>= PaletteFirst and <= PaletteLast)
        && address is not (>= ShifterFirst and <= ShifterLast);

    static void Check(bool condition, string what, string? detail = null)
    {
        if (!condition)
        {
            _failures++;
        }

        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what}{(detail is null ? string.Empty : $" — {detail}")}");
    }

}

using TheST.Stores;

namespace TheST.Harness;

/// <summary>
/// check-mem-history — #426 (design/analysis-toolchain.md §3.3): RAM's one-previous-value history.
/// A word write stamps both lanes; a second write moves the old pair into Previous/PreviousSetAt; a
/// byte write touches one lane only; a same-value write still stamps (T8); Refresh stamps nothing
/// (T7); untouched cells read SetAt = -1; MachineBytes is still the zero-copy span (T6).
/// </summary>
internal static class MemHistoryChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-mem-history — #426: RAM keeps value, set-at, previous and previous-set-at");
        Console.WriteLine();

        Untouched();
        WordWriteStampsBothLanes();
        SecondWriteMovesThePair();
        ByteWriteLeavesTheOtherLane();
        SameValueWriteStillStamps();
        RefreshStampsNothing();
        MachineBytesIsTheSpan();
        InstantZeroIsNotNever();

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "mem-history PASS" : $"mem-history FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    static void Untouched()
    {
        var ram = new Ram();
        Check(ram.SetAt(0, 0, 0, Lane.High) == -1 && ram.SetAt(1, 511, 511, Lane.Low) == -1,
            "an untouched cell reads SetAt = -1 (never written)",
            $"high lane {ram.SetAt(0, 0, 0, Lane.High)}, low lane {ram.SetAt(1, 511, 511, Lane.Low)}");
        Check(ram.PreviousSetAt(0, 0, 0, Lane.High) == -1 && ram.Previous(0, 0, 0, Lane.High) == 0,
            "its previous pair is empty too",
            $"PreviousSetAt {ram.PreviousSetAt(0, 0, 0, Lane.High)}, Previous {ram.Previous(0, 0, 0, Lane.High)}");
        Console.WriteLine();
    }

    static void WordWriteStampsBothLanes()
    {
        var ram = new Ram();
        ram.Write(1, 10, 20, 0x1234, 100);

        Check(ram.Read(1, 10, 20) == 0x1234
            && ram.SetAt(1, 10, 20, Lane.High) == 100 && ram.SetAt(1, 10, 20, Lane.Low) == 100,
            "a word write is two cells, both stamped with the same instant",
            $"value 0x{ram.Read(1, 10, 20).ToString("X4")}, high setAt {ram.SetAt(1, 10, 20, Lane.High)}, low setAt {ram.SetAt(1, 10, 20, Lane.Low)}");
        Check(ram.PreviousSetAt(1, 10, 20, Lane.High) == -1 && ram.PreviousSetAt(1, 10, 20, Lane.Low) == -1
            && ram.Previous(1, 10, 20, Lane.High) == 0 && ram.Previous(1, 10, 20, Lane.Low) == 0,
            "the first write leaves Previous empty (both lanes)",
            $"previous high 0x{ram.Previous(1, 10, 20, Lane.High).ToString("X2")} (setAt {ram.PreviousSetAt(1, 10, 20, Lane.High)}), low 0x{ram.Previous(1, 10, 20, Lane.Low).ToString("X2")} (setAt {ram.PreviousSetAt(1, 10, 20, Lane.Low)})");
        Check(ram.SetAt(0, 10, 20, Lane.High) == -1 && ram.SetAt(1, 11, 20, Lane.High) == -1 && ram.SetAt(1, 10, 21, Lane.High) == -1,
            "the neighbours (bank, row, column) are separate cells",
            $"bank 1 same pins {ram.SetAt(0, 10, 20, Lane.High)}, row 11 {ram.SetAt(1, 11, 20, Lane.High)}, column 21 {ram.SetAt(1, 10, 21, Lane.High)}");
        Console.WriteLine();
    }

    static void SecondWriteMovesThePair()
    {
        var ram = new Ram();
        ram.Write(0, 3, 4, 0xA1B2, 10);
        ram.Write(0, 3, 4, 0xC3D4, 25);

        Check(ram.SetAt(0, 3, 4, Lane.High) == 25 && ram.SetAt(0, 3, 4, Lane.Low) == 25,
            "a second word write stamps both lanes with the new instant",
            $"setAt high {ram.SetAt(0, 3, 4, Lane.High)}, low {ram.SetAt(0, 3, 4, Lane.Low)}");
        Check(ram.Previous(0, 3, 4, Lane.High) == 0xA1 && ram.Previous(0, 3, 4, Lane.Low) == 0xB2
            && ram.PreviousSetAt(0, 3, 4, Lane.High) == 10 && ram.PreviousSetAt(0, 3, 4, Lane.Low) == 10,
            "the old value pair moves into Previous / PreviousSetAt",
            $"previous 0x{ram.Previous(0, 3, 4, Lane.High).ToString("X2")}{ram.Previous(0, 3, 4, Lane.Low).ToString("X2")} at {ram.PreviousSetAt(0, 3, 4, Lane.High)}");
        Console.WriteLine();
    }

    static void ByteWriteLeavesTheOtherLane()
    {
        var ram = new Ram();
        ram.Write(0, 5, 6, 0x7788, 20);
        ram.WriteByte(0, 5, 6, Lane.High, 0x11, 40);

        Check(ram.ReadByte(0, 5, 6, Lane.High) == 0x11 && ram.ReadByte(0, 5, 6, Lane.Low) == 0x88,
            "a byte write lands one lane and leaves the other's value",
            $"high 0x{ram.ReadByte(0, 5, 6, Lane.High).ToString("X2")}, low 0x{ram.ReadByte(0, 5, 6, Lane.Low).ToString("X2")}");
        Check(ram.SetAt(0, 5, 6, Lane.High) == 40 && ram.Previous(0, 5, 6, Lane.High) == 0x77
            && ram.PreviousSetAt(0, 5, 6, Lane.High) == 20,
            "the written lane's history moves",
            $"high setAt {ram.SetAt(0, 5, 6, Lane.High)}, previous 0x{ram.Previous(0, 5, 6, Lane.High).ToString("X2")} at {ram.PreviousSetAt(0, 5, 6, Lane.High)}");
        Check(ram.SetAt(0, 5, 6, Lane.Low) == 20 && ram.Previous(0, 5, 6, Lane.Low) == 0
            && ram.PreviousSetAt(0, 5, 6, Lane.Low) == -1,
            "the other lane's history is untouched",
            $"low setAt {ram.SetAt(0, 5, 6, Lane.Low)}, previous 0x{ram.Previous(0, 5, 6, Lane.Low).ToString("X2")} at {ram.PreviousSetAt(0, 5, 6, Lane.Low)}");
        Console.WriteLine();
    }

    static void SameValueWriteStillStamps()
    {
        var ram = new Ram();
        ram.Write(1, 2, 3, 0x5A5A, 100);
        ram.Write(1, 2, 3, 0x5A5A, 200);

        Check(ram.SetAt(1, 2, 3, Lane.High) == 200 && ram.SetAt(1, 2, 3, Lane.Low) == 200,
            "a same-value write still moves SetAt (T8: the ruling stores the time it was set)",
            $"setAt high {ram.SetAt(1, 2, 3, Lane.High)}, low {ram.SetAt(1, 2, 3, Lane.Low)}");
        Check(ram.Previous(1, 2, 3, Lane.High) == 0x5A && ram.Previous(1, 2, 3, Lane.Low) == 0x5A
            && ram.PreviousSetAt(1, 2, 3, Lane.High) == 100 && ram.PreviousSetAt(1, 2, 3, Lane.Low) == 100,
            "and its previous pair holds the same value stamped at the earlier write",
            $"previous 0x{ram.Previous(1, 2, 3, Lane.High).ToString("X2")}{ram.Previous(1, 2, 3, Lane.Low).ToString("X2")} at {ram.PreviousSetAt(1, 2, 3, Lane.High)}");
        Console.WriteLine();
    }

    static void RefreshStampsNothing()
    {
        var ram = new Ram();
        ram.Refresh(7);
        Check(ram.SetAt(0, 7, 0, Lane.High) == -1 && ram.SetAt(1, 7, 0, Lane.Low) == -1,
            "Refresh is not a write: it stamps nothing (T7)",
            $"bank 0 {ram.SetAt(0, 7, 0, Lane.High)}, bank 1 {ram.SetAt(1, 7, 0, Lane.Low)}");

        ram.Write(0, 7, 0, 0xCAFE, 50);
        ram.Refresh(7);
        Check(ram.SetAt(0, 7, 0, Lane.High) == 50 && ram.SetAt(0, 7, 0, Lane.Low) == 50
            && ram.PreviousSetAt(0, 7, 0, Lane.High) == -1,
            "and a refresh after a write leaves its history alone",
            $"setAt {ram.SetAt(0, 7, 0, Lane.High)}, previousSetAt {ram.PreviousSetAt(0, 7, 0, Lane.High)}");
        Console.WriteLine();
    }

    static void MachineBytesIsTheSpan()
    {
        var ram = new Ram();
        Span<byte> span = ram.MachineBytes;
        ram.Write(0, 0, 1, 0xABCD, 77);

        Check(span.Length == Ram.Banks * Ram.Rows * Ram.Columns * 2 && span[2] == 0xAB && span[3] == 0xCD,
            "MachineBytes is still the zero-copy span over the value array (T6)",
            $"span {span.Length} bytes, span[2..3] = 0x{span[2].ToString("X2")} 0x{span[3].ToString("X2")}");

        span[2] = 0x00;
        Check(ram.ReadByte(0, 0, 1, Lane.High) == 0x00 && ram.SetAt(0, 0, 1, Lane.High) == 77,
            "a host write through the span is not a chip write and stamps nothing",
            $"read 0x{ram.ReadByte(0, 0, 1, Lane.High).ToString("X2")}, setAt still {ram.SetAt(0, 0, 1, Lane.High)}");
        Console.WriteLine();
    }

    static void InstantZeroIsNotNever()
    {
        var ram = new Ram();
        ram.Write(0, 0, 0, 0x0000, 0);
        Check(ram.SetAt(0, 0, 0, Lane.High) == 0 && ram.SetAt(0, 0, 0, Lane.Low) == 0,
            "instant 0 is a real stamp, distinguishable from -1 (never written)",
            $"setAt {ram.SetAt(0, 0, 0, Lane.High)}");
        Check(ram.SetAt(0, 1, 0, Lane.High) == -1,
            "and an untouched cell beside it still reads -1",
            $"setAt {ram.SetAt(0, 1, 0, Lane.High)}");
        Console.WriteLine();
    }

    static void Check(bool condition, string assertion, string measured)
    {
        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")}  {assertion}");
        Console.WriteLine($"        {measured}");

        if (!condition)
        {
            _failures++;
        }
    }
}

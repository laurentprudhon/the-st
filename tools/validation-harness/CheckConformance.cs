using System.Globalization;
using System.Security.Cryptography;
using TheST.Machine;
using TheST.Machine.Cpu;

namespace TheST.Harness;

/// <summary>
/// T1 (#72): flamewing's exhaustive packed-decimal table — every `ABCD` / `SBCD` (dst, src, X, Z) and
/// every `NBCD` (dst, X, Z), graded on the **result** and on **all five flags**. This is the only
/// expectation in the tree captured from silicon (the verifier's ROM passes on a Model 1 Genesis and a
/// Model 3 VA2); both corpora we gate on are emulator output.
/// <para>
/// The layout and the two self-checks are `tests/680x0/CONFORMANCE.md` §2, and the check reproduces the
/// self-checks *before* it reads the 525 312 rows: they are what proves a reader has the byte order
/// (`[flags, result]`) and the index formula right, and a sweep that trusted a mis-read table would pass
/// for ever. What this does **not** grade is the instruction around the cell — its script, its reads,
/// its clocks. That is `cpu-tests`' job, and the two rows are complementary by construction.
/// </para>
/// </summary>
internal static class ConformanceChecks
{
    // §2's layout: 2 bytes per entry, [flags, result]; flags = X<<4 | N<<3 | Z<<2 | V<<1 | C.
    const int AbcdOffset = 0;
    const int AbcdEntries = 262_144;
    const int SbcdOffset = 524_288;
    const int SbcdEntries = 262_144;
    const int NbcdOffset = 1_048_576;
    const int NbcdEntries = 1_024;
    const int TableBytes = 1_050_624;
    const int Entries = AbcdEntries + SbcdEntries + NbcdEntries;

    const string DefaultPath = "tests/680x0/conformance/flamewing-bcd/bcd-table.bin";
    const string PinnedSha256 = "8432868c9aa93c92574bae48bebd4efb2834e298340eb09530625365b80147e5";

    static int _failures;

    internal static int Run(string[] args)
    {
        _failures = 0;
        string path = DefaultPath;
        int show = 8;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--table":
                    if (++index >= args.Length)
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    path = args[index];
                    break;

                case "--show":
                    if (++index >= args.Length
                        || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out show))
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    break;

                case "-h" or "--help":
                    Console.WriteLine("check-conformance [--table PATH] [--show N]");
                    Console.WriteLine();
                    Console.WriteLine("  T1 (#72): flamewing's exhaustive ABCD/SBCD/NBCD table, 525 312 cases,");
                    Console.WriteLine("  graded on the result and on all five flags. The table is vendored and");
                    Console.WriteLine("  sha256-pinned (scripts/fetch-conformance.sh); the layout and the two");
                    Console.WriteLine("  self-checks are tests/680x0/CONFORMANCE.md §2.");
                    return 0;

                default:
                    return Program.Unknown(args[index]);
            }
        }

        Console.WriteLine("check-conformance — T1, the hardware-captured packed-decimal table (#72)");
        Console.WriteLine();

        if (!File.Exists(path))
        {
            Console.WriteLine($"   FAIL  the table is in the tree — {path}: absent, run scripts/fetch-conformance.sh or pass --table PATH");
            Console.WriteLine();
            Console.WriteLine("conformance FAIL — the table is missing");
            return 1;
        }

        byte[] table = File.ReadAllBytes(path);
        Provenance(path, table);

        // The cell is the part's own; one instance serves all 525 312 rows — no bus, no timeline, no clock.
        var engine = new Engine();
        var cpu = new M68000(engine, 2);

        SelfChecks(cpu);
        SweepAbcd(table, cpu, show);
        SweepSbcd(table, cpu, show);
        SweepNbcd(table, cpu, show);

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "conformance PASS" : $"conformance FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
    }

    // 1 — the file is the pinned one: its size and its sha are the provenance's, so a table edited or
    //     re-fetched from another generator cannot be graded as if it were flamewing's.
    static void Provenance(string path, byte[] table)
    {
        Console.WriteLine("  the table");

        string sha = Convert.ToHexStringLower(SHA256.HashData(table));
        Check(
            table.Length == TableBytes && sha == PinnedSha256,
            $"{Entries:N0} entries, {TableBytes:N0} bytes, sha256 the provenance pins",
            $"{path}: {Program.Number(table.Length)} bytes, sha256 {sha[..16]}…" +
            (sha == PinnedSha256 ? string.Empty : $" (pinned {PinnedSha256[..16]}…)"));

        Console.WriteLine();
    }

    // 2 — the two self-checks of §2. They pin the byte order and the index formula; without them the
    //     sweeps below would grade the table as this check reads it rather than as flamewing wrote it.
    static void SelfChecks(M68000 cpu)
    {
        Console.WriteLine("  the two self-checks (CONFORMANCE.md §2)");

        (byte Result, byte Flags) abcd = cpu.AbcdCell(destination: 0x01, source: 0x09, extend: false, zero: false);
        Check(
            abcd.Result == 0x10 && abcd.Flags == 0x00,
            "ABCD $09+$01 with X=0 Z=0 is $10, flags 00000",
            $"result ${abcd.Result:x2}, flags {Bits(abcd.Flags)}");

        (byte Result, byte Flags) sbcd = cpu.SbcdCell(destination: 0x00, source: 0x01, extend: false, zero: false);
        Check(
            sbcd.Result == 0x99 && sbcd.Flags == 0x19,
            "SBCD $00−$01 with X=0 Z=0 is $99, flags 11001 (X, N, C)",
            $"result ${sbcd.Result:x2}, flags {Bits(sbcd.Flags)}");

        Console.WriteLine();
    }

    // 3 — ABCD: every (src, dst, X, Z). Index `((src*256 + dst)*4 + X*2 + Z) * 2` — src outer, dst inner.
    static void SweepAbcd(byte[] table, M68000 cpu, int show)
    {
        Console.WriteLine("  ABCD — every source, every destination, both X and both Z");

        int failures = 0;
        int shown = 0;

        for (int src = 0; src < 256; src++)
        {
            for (int dst = 0; dst < 256; dst++)
            {
                for (int x = 0; x < 2; x++)
                {
                    for (int z = 0; z < 2; z++)
                    {
                        int offset = AbcdOffset + ((src * 256 + dst) * 4 + x * 2 + z) * 2;
                        (byte Result, byte Flags) measured = cpu.AbcdCell((byte)dst, (byte)src, x == 1, z == 1);
                        if (Agrees(table, offset, measured))
                        {
                            continue;
                        }

                        failures++;
                        if (shown++ < show)
                        {
                            Show("ABCD", $"dst ${(byte)dst:x2}, src ${(byte)src:x2}, X={x}, Z={z}", table, offset, measured);
                        }
                    }
                }
            }
        }

        Check(
            failures == 0,
            $"ABCD {AbcdEntries:N0} / {AbcdEntries:N0} — result and all five flags",
            failures == 0 ? "0 disagreeing cases" : $"{Program.Number(failures)} disagreeing cases");

        Console.WriteLine();
    }

    // 4 — SBCD: the same sweep, offset by 524 288.
    static void SweepSbcd(byte[] table, M68000 cpu, int show)
    {
        Console.WriteLine("  SBCD — every source, every destination, both X and both Z");

        int failures = 0;
        int shown = 0;

        for (int src = 0; src < 256; src++)
        {
            for (int dst = 0; dst < 256; dst++)
            {
                for (int x = 0; x < 2; x++)
                {
                    for (int z = 0; z < 2; z++)
                    {
                        int offset = SbcdOffset + ((src * 256 + dst) * 4 + x * 2 + z) * 2;
                        (byte Result, byte Flags) measured = cpu.SbcdCell((byte)dst, (byte)src, x == 1, z == 1);
                        if (Agrees(table, offset, measured))
                        {
                            continue;
                        }

                        failures++;
                        if (shown++ < show)
                        {
                            Show("SBCD", $"dst ${(byte)dst:x2}, src ${(byte)src:x2}, X={x}, Z={z}", table, offset, measured);
                        }
                    }
                }
            }
        }

        Check(
            failures == 0,
            $"SBCD {SbcdEntries:N0} / {SbcdEntries:N0} — result and all five flags",
            failures == 0 ? "0 disagreeing cases" : $"{Program.Number(failures)} disagreeing cases");

        Console.WriteLine();
    }

    // 5 — NBCD: one operand, both X and both Z; index `((dst*4 + X*2 + Z) * 2) + 1 048 576`.
    static void SweepNbcd(byte[] table, M68000 cpu, int show)
    {
        Console.WriteLine("  NBCD — every operand, both X and both Z");

        int failures = 0;
        int shown = 0;

        for (int dst = 0; dst < 256; dst++)
        {
            for (int x = 0; x < 2; x++)
            {
                for (int z = 0; z < 2; z++)
                {
                    int offset = NbcdOffset + (dst * 4 + x * 2 + z) * 2;
                    (byte Result, byte Flags) measured = cpu.NbcdCell((byte)dst, x == 1, z == 1);
                    if (Agrees(table, offset, measured))
                    {
                        continue;
                    }

                    failures++;
                    if (shown++ < show)
                    {
                        Show("NBCD", $"operand ${(byte)dst:x2}, X={x}, Z={z}", table, offset, measured);
                    }
                }
            }
        }

        Check(
            failures == 0,
            $"NBCD {NbcdEntries:N0} / {NbcdEntries:N0} — result and all five flags",
            failures == 0 ? "0 disagreeing cases" : $"{Program.Number(failures)} disagreeing cases");

        Console.WriteLine();
    }

    static bool Agrees(byte[] table, int offset, (byte Result, byte Flags) measured) =>
        table[offset] == measured.Flags && table[offset + 1] == measured.Result;

    static void Show(string name, string operands, byte[] table, int offset, (byte Result, byte Flags) measured) =>
        Console.WriteLine($"   FAIL  {name} {operands} — table ${table[offset + 1]:x2} with flags {Bits(table[offset])}, " +
                          $"the core ${measured.Result:x2} with flags {Bits(measured.Flags)}");

    static string Bits(byte flags)
    {
        Span<char> bits = stackalloc char[5];
        bits[0] = (flags & 0x10) != 0 ? 'X' : '-';
        bits[1] = (flags & 0x08) != 0 ? 'N' : '-';
        bits[2] = (flags & 0x04) != 0 ? 'Z' : '-';
        bits[3] = (flags & 0x02) != 0 ? 'V' : '-';
        bits[4] = (flags & 0x01) != 0 ? 'C' : '-';
        return new string(bits) + $" (${flags:x2})";
    }

    static void Check(bool condition, string what, string detail)
    {
        Console.WriteLine($"   {(condition ? "ok  " : "FAIL")}  {what} — {detail}");

        if (!condition)
        {
            _failures++;
        }
    }
}

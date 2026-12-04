// ============================================================================================
// DecodeGoldenCommand.cs — `decode-golden`: the 65 536-word table of what the core answers (#89).
//
// One line per word, `0x0000`–`0xFFFF`, four columns, tab-separated:
//
//   opcode   family   handler   trap
//
// · family  — `Decode.TryDecode`'s answer (the A1 entry point after #89's refactor). It must
//             answer every word: `false` is a finding, not a row.
// · handler — the path that *actually claimed* the word, read off the dispatch and never
//             re-derived here: the three `Decode.IsScripted*` tests at the top of `DispatchInstruction`
//             (`alu-word`, `immediate-word`, `quick-word`), else the `switch (op >> 12)` case
//             (`line:0` … `line:e`; `$A`/`$F` are those cases too — the part raises 10 and 11
//             rather than reaching a handler), else the script a handler hands the word to
//             (`script:lea`, `script:pea`, `script:movem`, …). The record is written by the
//             dispatch itself (`M68000.Claim` → the `#if DEBUG`, internal `Instruments.LastDispatch`)
//             and read immediately after a one-instruction run; a column computed from
//             `TryDecode` would prove only that one function is deterministic (handoff §4.5).
// · trap    — the *word's* static answer, never the status register's, and it is the decode's own:
//             `Decode.Ioc` (vector 4) and `Decode.Priv` (vector 8) are two outputs of the plane
//             `A1`/`A2`/`A3` sit on, printed here rather than re-derived (a harness that re-states
//             the decode can agree with itself while both are wrong). `10`/`11` stay the two
//             exception lines; `-` is everything else. Privilege is a requirement of the *encoding*,
//             so the column answers before any handler runs and can name no EA-invalid word and no
//             `MoveFromSr`/`MoveToCcr` mode.
//
// The file is generated on the parent tree with the instrument added and nothing else changed,
// then the checking tree must reproduce it byte for byte. A disagreement is a FINDINGS line, not
// a "fix": this slice changes no answer.
//
//   validation-harness decode-golden [--write] [--file PATH]
//
// `--write` regenerates PATH (default `tests/680x0/decode-golden.txt`); without it the table is
// computed and compared, line by line, and the exit code is the verdict. Debug only, like every
// harness row that reads a per-record instrument.
// ============================================================================================

#if DEBUG   // `Instruments.LastDispatch` exists only in Debug

using System.Globalization;
using System.Text;
using TheST.Machine;
using TheST.Machine.Corpus;
using TheST.Machine.Cpu;

namespace TheST.Harness;

internal static class DecodeGoldenCommand
{
    const string DefaultPath = "tests/680x0/decode-golden.txt";

    /// <summary>The status a step starts from: supervisor, no condition codes, interrupt mask 7.</summary>
    const ushort StartSr = 0x2700;

    /// <summary>Stacks inside the test bus's RAM, so an exception's frame always lands.</summary>
    const uint StartUsp = 0x0000_E000;
    const uint StartSsp = 0x0000_F000;

    internal static int Run(string[] args)
    {
        bool write = false;
        string path = DefaultPath;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--write":
                    write = true;
                    break;

                case "--file":
                    if (++index >= args.Length) return Program.Unknown(args[index - 1]);
                    path = args[index];
                    break;

                default:
                    return Program.Unknown(args[index]);
            }
        }

        string[] table;
        int[] families;
        try
        {
            (table, families) = Build();
        }
        catch (InvalidOperationException failure)
        {
            Console.Error.WriteLine($"decode-golden FAILED — {failure.Message}");
            return 1;
        }

        if (write)
        {
            File.WriteAllText(path, string.Join('\n', table) + "\n", new UTF8Encoding(false));
            Console.WriteLine($"decode-golden: wrote {table.Length:N0} lines to {path}");
            PrintDistribution(families);
            return 0;
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"decode-golden FAILED — no golden at {path} (--write generates it)");
            return 1;
        }

        string[] golden = File.ReadAllText(path).Split('\n');
        if (golden.Length > 0 && golden[^1].Length == 0)
        {
            golden = golden[..^1];   // the file ends with a newline; the last element is empty
        }

        if (golden.Length != table.Length)
        {
            Console.Error.WriteLine($"decode-golden FAILED — {path} has {golden.Length:N0} lines, the table has {table.Length:N0}");
            return 1;
        }

        int mismatches = 0;
        for (int index = 0; index < table.Length; index++)
        {
            if (golden[index] == table[index])
            {
                continue;
            }

            if (mismatches < 20)
            {
                Console.WriteLine($"  {index:x4}  golden {golden[index]}");
                Console.WriteLine($"        table  {table[index]}");
            }

            mismatches++;
        }

        if (mismatches > 0)
        {
            Console.Error.WriteLine($"decode-golden FAILED — {mismatches:N0} of {table.Length:N0} lines differ from {path}");
            return 1;
        }

        Console.WriteLine($"decode-golden: {table.Length:N0} / {table.Length:N0} words match {path}");
        PrintDistribution(families);
        return 0;
    }

    /// <summary>
    /// One line per word, in order. The state is minimal and the same for every word: the dispatch
    /// runs before the instruction's first access, so what this rig observes is the dispatch's answer
    /// and not the operands'.
    /// </summary>
    static (string[] Table, int[] Families) Build()
    {
        var table = new string[0x10000];
        var families = new int[Enum.GetValues<M68000.Family>().Length];

        var engine = new Engine();
        var bus = new SingleStepBus(engine, 1);
        var cpu = new M68000(engine, 2);
        engine.Add(bus);
        engine.Add(cpu);
        bus.Launch();

        var state = new M68000.SingleStepState(
            new uint[8], new uint[8], StartUsp, StartSsp, StartSr, 0, 0, 0);

        for (int word = 0; word <= 0xFFFF; word++)
        {
            var opcode = (ushort)word;

            if (!M68000.Decode.TryDecode(opcode, out M68000.Decoded decoded))
            {
                throw new InvalidOperationException($"the decode answered no family for 0x{opcode:x4}");
            }

            // the aggregate must agree with the entry point on every word, or the 78 predicates and
            // A1 have drifted apart (the ticket's `FamilyOf`, composed from them — never a table)
            M68000.Family byPredicates = M68000.Decode.FamilyOf(opcode);
            if (byPredicates != decoded.Family)
            {
                throw new InvalidOperationException(
                    $"0x{opcode:x4}: A1 answers {decoded.Family}, the predicates answer {byPredicates}");
            }

            M68000.SingleStep.Load(cpu, state with { Prefetch0 = opcode, Prefetch1 = 0 });

            SimTask step = M68000.SingleStep.StepAsync(cpu);
            int guard = 0;
            while (!step.IsCompleted)
            {
                engine.Run(long.MaxValue);

                if (step.IsCompleted)
                {
                    break;
                }

                if (engine.QueueCount == 0)
                {
                    throw new InvalidOperationException($"0x{opcode:x4} stalled: nothing is queued and the step is not finished");
                }

                if (++guard > 100_000)
                {
                    throw new InvalidOperationException($"0x{opcode:x4} did not finish in 100 000 engine passes");
                }
            }

            step.GetAwaiter().GetResult();
            bus.Clear();   // every word starts from the same zeroed RAM

            string handler = cpu.Emulator.LastDispatch
                ?? throw new InvalidOperationException($"0x{opcode:x4} took no dispatch path (" +
                                                       $"the line is {opcode >> 12:x} — no handler claimed it)");

            table[word] = string.Create(
                CultureInfo.InvariantCulture,
                $"0x{opcode:x4}\t{decoded.Family}\t{handler}\t{Trap(opcode, decoded)}");
            families[(int)decoded.Family]++;
        }

        return (table, families);
    }

    /// <summary>
    /// The word's static trap, before any status register is consulted: the two exception lines, then the
    /// decode's own signals — `IOC` (vector 4) and `PRIV` (vector 8) — which are two outputs of the same
    /// AND plane as `A1`/`A2`/`A3` (`Decode.Ioc`, `Decode.Priv`).
    /// <para>
    /// This column used to re-derive both here, from the family and the fields: a second derivation of a
    /// decode answer, which is the shape #89 exists to remove (a harness that re-states the decode can
    /// agree with itself while both are wrong). Reading the plane also means the golden now witnesses
    /// the plane: a term added to `Priv` and nothing else shows up as a diff on this column.
    /// </para>
    /// </summary>
    static string Trap(ushort opcode, in M68000.Decoded decoded) => decoded.Line switch
    {
        0xA => "10",
        0xF => "11",
        _ when M68000.Decode.Ioc(opcode) => "IOC",
        _ when M68000.Decode.Priv(opcode) => "PRIV",
        _ => "-",
    };

    static void PrintDistribution(int[] families)
    {
        var names = Enum.GetNames<M68000.Family>();
        var rows = names
            .Select((name, index) => (Name: name, Count: families[index]))
            .Where(row => row.Count > 0)
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .ToList();

        int width = rows.Max(row => row.Name.Length);
        foreach (var (name, count) in rows)
        {
            Console.WriteLine($"  {name.PadRight(width)}  {count,6:N0}");
        }
    }
}

#endif

// ============================================================================================
// DecodeVectorsCommand.cs — `decode-vectors`: the exception the part actually takes (#154).
//
// The golden's trap column is the decode's *static* answer (`Decode.Ioc`/`Decode.Priv`): it says
// whether an encoding traps, never where the machine goes. This row is the machine's half of the same
// claim, one step per word: load a minimal state, run exactly one instruction, and read the vector
// `EnterExceptionAsync` gave `Instruments.LastFrameVector` — then compare it with `Decode.Vector(op)`,
// the decode's own answer, per word.
//
// The one thing that had to move for it is the zero of the field: it stood at the *end* of every step
// (the boundary sample), so a read after the step always gave 0. It now sits in `SingleStep.Load`,
// where `LastDispatch`'s already was, so the vector of the step just run is readable — the same
// convention, and the boundary's other five columns are untouched.
//
//   validation-harness decode-vectors [--supervisor] [--word N]
//
// The state is the golden's: all registers zero, stacks inside the test bus's RAM, `pc = 0`, prefetch
// = opcode, 0. It runs in **user mode** (`SR` $0700) by default, because that is the mode in which the
// privileged encodings take vector 8 — the one class the supervisor state hides.
//
// Two sets of words are counted apart rather than compared, and both are named in the report:
//
//   · `CHK`, `DIVU`/`DIVS`, `TRAPV` — the vector is a *value's* decision, not the encoding's, so a
//     run with every register zero may take it or may not and neither answer is a finding;
//   · `MOVEM` — the whole family, because its class list is the same work for one family and it is
//     #81's ticket: 212 of its 352 words are the ones the census still names, and the other 140 are the
//     classes it accepts, so the exclusion is the family rather than the count. The day that lands this
//     exclusion is deleted and the row becomes exact; the count is printed every run so it cannot rot
//     silently.
//
// Debug only, like every harness row that reads a per-record instrument.
// ============================================================================================

#if DEBUG   // `Instruments.LastFrameVector` is written under `#if DEBUG`

using System.Globalization;
using TheST.Machine;
using TheST.Machine.Corpus;
using TheST.Machine.Cpu;

namespace TheST.Harness;

internal static class DecodeVectorsCommand
{
    /// <summary>User mode, interrupt mask 7, condition codes clear — where the PRIV encodings trap.</summary>
    const ushort UserSr = 0x0700;

    /// <summary>Supervisor mode, same mask: the state the golden's own rig uses.</summary>
    const ushort SupervisorSr = 0x2700;

    const uint StartUsp = 0x0000_E000;
    const uint StartSsp = 0x0000_F000;

    /// <summary>
    /// The families whose vector a one-instruction run cannot decide: `CHK`, `DIVU`/`DIVS` and `TRAPV`
    /// read a value (the golden's own note, `Decode.Vector`), and a branch's displacement is the
    /// opcode's own low byte — an odd one is an **address error**, which is the operand's decision and
    /// not the decode's. Their vectors are the corpus's to grade, and they are counted apart.
    /// </summary>
    static bool RuntimeDecision(M68000.Family family) =>
        family is M68000.Family.Chk or M68000.Family.Divu or M68000.Family.Divs or M68000.Family.Trapv
                or M68000.Family.Bcc or M68000.Family.Bra or M68000.Family.Bsr;

    /// <summary>MOVEM's illegal classes are #81's ticket — the same work for one family, linked not duplicated.</summary>
    static bool OwnedElsewhere(M68000.Family family) => family is M68000.Family.Movem;

    internal static int Run(string[] args)
    {
        bool supervisor = false;
        int? only = null;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--supervisor":
                    supervisor = true;
                    break;

                case "--word":
                    if (++index >= args.Length
                        || !ushort.TryParse(args[index], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort word))
                    {
                        return Program.Unknown(args[index - 1]);
                    }

                    only = word;
                    break;

                default:
                    return Program.Unknown(args[index]);
            }
        }

        Report report = Build(supervisor ? SupervisorSr : UserSr, only);
        report.Print();

        if (only is not null)
        {
            return 0;   // a reading of one word, not a verdict
        }

        if (report.Mismatched > 0)
        {
            Console.Error.WriteLine(
                $"decode-vectors FAILED — {report.Mismatched:N0} of {report.Compared:N0} words took a vector other than the decode's");
            return 1;
        }

        Console.WriteLine(
            $"decode-vectors: {report.Compared:N0} / {report.Compared:N0} words take the decode's own vector " +
            $"({report.RuntimeDecision:N0} a runtime decision, {report.OwnedElsewhere:N0} #81's MOVEM classes)");
        return 0;
    }

    internal sealed class Report
    {
        public int Compared;
        public int Mismatched;
        public int RuntimeDecision;
        public int OwnedElsewhere;
        public int Single;                       // 1 when --word was given
        public int SingleExpected;
        public int SingleTaken;
        public M68000.Family SingleFamily;
        public ushort SingleOpcode;

        public readonly List<string> Examples = new();
        public readonly SortedDictionary<string, int> ByFamily = new(StringComparer.Ordinal);

        public void Print()
        {
            if (Single == 1)
            {
                Console.WriteLine(
                    string.Create(CultureInfo.InvariantCulture,
                        $"0x{SingleOpcode:x4}  {SingleFamily}  decode {SingleExpected}  machine {SingleTaken}"));
                return;
            }

            foreach (string line in Examples)
            {
                Console.WriteLine($"  {line}");
            }

            if (Mismatched > 0)
            {
                Console.WriteLine("  by family:");
                foreach (var (family, count) in ByFamily)
                {
                    Console.WriteLine($"    {family,-12} {count,5:N0}");
                }
            }
        }
    }

    static Report Build(ushort startSr, int? only)
    {
        var report = new Report();

        var engine = new Engine();
        var bus = new SingleStepBus(engine, 1);
        var cpu = new M68000(engine, 2);
        engine.Add(bus);
        engine.Add(cpu);
        bus.Launch();

        var state = new M68000.SingleStepState(
            new uint[8], new uint[8], StartUsp, StartSsp, startSr, 0, 0, 0);

        for (int word = 0; word <= 0xFFFF; word++)
        {
            if (only is not null && word != only)
            {
                continue;
            }

            var opcode = (ushort)word;
            M68000.Decode.TryDecode(opcode, out M68000.Decoded decoded);

            int expected = (int)M68000.Decode.Vector(opcode);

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

                if (engine.QueueCount == 0 || ++guard > 100_000)
                {
                    break;      // a stall is reported by the vector it did not take
                }
            }

            step.GetAwaiter().GetResult();
            bus.Clear();

            int taken = cpu.Emulator.LastFrameVector;

            if (only is not null)
            {
                report.Single = 1;
                report.SingleOpcode = opcode;
                report.SingleFamily = decoded.Family;
                report.SingleExpected = expected;
                report.SingleTaken = taken;
                return report;
            }

            if (RuntimeDecision(decoded.Family))
            {
                report.RuntimeDecision++;
                continue;
            }

            if (OwnedElsewhere(decoded.Family))
            {
                report.OwnedElsewhere++;   // the whole family: #81's class list, 212 of its 352 words
                continue;
            }

            report.Compared++;
            if (taken == expected)
            {
                continue;
            }

            report.Mismatched++;
            report.ByFamily[decoded.Family.ToString()] =
                report.ByFamily.TryGetValue(decoded.Family.ToString(), out int seen) ? seen + 1 : 1;
            if (report.Examples.Count < 20)
            {
                report.Examples.Add(string.Create(CultureInfo.InvariantCulture,
                    $"0x{opcode:x4}  {decoded.Family,-10} decode {expected}  machine {taken}"));
            }
        }

        return report;
    }
}

#endif

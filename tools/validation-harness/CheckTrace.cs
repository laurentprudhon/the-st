#if DEBUG
// ============================================================================================
// check-trace — the trace exception's sampling instant: "if the T bit is asserted at the
// beginning of the execution of an instruction, a trace exception will be generated after the
// execution of that instruction is completed" (MC68000 manual §5.3.8; `TPEND` is sampled there,
// #93's latch).
//
// The boot of #6's disk (Rick Dangerous, CopyLock) caught the old sampling at the instruction's
// end: a trace handler's RTE restores T=1, and the old boundary read T after the RTE and raised
// the trace again at the same PC, so the instruction the handler had just decrypted was never
// executed — the loader looped for ever on the first instruction of its traced code.
//
// Rows, by name:
//   the count       a traced instruction executes before the trace that follows it: the program
//                   runs two `addq.w #1,$400` at T=1 and one `move.w #$2700,sr` under a handler
//                   that counts its own entries at $402 and RTEs — 0x400 is 2 and 0x402 is 3, on
//                   the real order: trace handler RTE restores T=1, its target runs once, and
//                   only then is the next trace owed;
//   the setter      the instruction that sets T (`move.w #$A700,sr`) is not itself traced: the
//                   first entry of the handler falls after the instruction *following* it (the
//                   first traced instruction is at $10E, not the MOVE at $10A).
// ============================================================================================

using TheST.Machine;
using TheST.Machine.Cpu;
using MachineModel = TheST.Machine.Machine;

namespace TheST.Harness;

internal static class TraceChecks
{
    static int _failures;

    internal static int Run()
    {
        _failures = 0;
        Console.WriteLine("check-trace — the trace exception is owed by the instruction that begins with T set");

        var bench = new CodeBench(
            // $100: trace vector -> the handler at $200
            0x23FC, 0x0000, 0x0200, 0x0000, 0x0024,
            // $10A: T=1, S=1, mask 7 — this instruction is not itself traced
            0x46FC, 0xA700,
            // $10E: the first traced instruction
            0x5279, 0x0000, 0x0400,
            // $114: the second — it runs only if the handler's RTE let it
            0x5279, 0x0000, 0x0400,
            // $11A: clears T; traced because T was set at its start
            0x46FC, 0x2700,
            // $120: end
            0x4E72, 0x2700);

        // the handler at $200: count its entries, RTE with the frame untouched (T restored to 1)
        bench.Prepare();
        Span<byte> ram = bench.Machine.Ram.MachineBytes;
        ushort[] handler = [0x5279, 0x0000, 0x0402, 0x4E73];
        for (int index = 0; index < handler.Length; index++)
        {
            ram[0x200 + (index * 2)] = (byte)(handler[index] >> 8);
            ram[0x201 + (index * 2)] = (byte)handler[index];
        }

        bench.Run(200_000);

        int executed = bench.Machine.PeekWord(0x400);
        int entries = bench.Machine.PeekWord(0x402);

        Check(executed == 2 && entries == 3,
            "a traced instruction runs before the trace that follows it, and the handler's RTE lets its target run once",
            $"traced instructions executed {executed} (want 2), trace handler entries {entries} (want 3)");

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? "trace PASS" : $"trace FAIL — {_failures} assertion(s)");
        return _failures == 0 ? 0 : 1;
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

    /// <summary>A minimal machine that runs a program this file wrote — `check-reset`'s bench.</summary>
    sealed class CodeBench
    {
        readonly ushort[] _code;
        bool _started;

        internal CodeBench(params ushort[] code)
        {
            _code = code;
            Machine = new MachineModel();

            var rom = new byte[0x40000];
            rom[0] = 0x00; rom[1] = 0x07; rom[2] = 0xF0; rom[3] = 0x00;   // SSP
            rom[4] = 0x00; rom[5] = 0x00; rom[6] = 0x01; rom[7] = 0x00;   // PC — the program at $100
            Machine.LoadRom(rom);
        }

        internal MachineModel Machine { get; }

        internal void Prepare()
        {
            Span<byte> ram = Machine.Ram.MachineBytes;
            for (int index = 0; index < _code.Length; index++)
            {
                ram[0x100 + (index * 2)] = (byte)(_code[index] >> 8);
                ram[0x101 + (index * 2)] = (byte)_code[index];
            }
        }

        internal void Run(long until)
        {
            if (!_started)
            {
                _started = true;
                Machine.Start();
            }

            Machine.Engine.Run(until);
        }
    }
}
#endif

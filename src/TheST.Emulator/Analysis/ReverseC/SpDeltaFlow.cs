using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// The stack-pointer offset from a run's head at every instruction of a frameless run (#604, #724).
/// The offset is carried along the run's own edges — a branch target inside the run and the
/// fall-through — not linearly, so a block reached by a branch after an <c>rts</c> starts at the
/// delta that branch carries. A join of two different deltas, an instruction whose sp effect is not
/// statically known, and an instruction not reached from the run head within the run all leave the
/// offset unknown. The emitter and the compiler both read this table, so a slot declared at the
/// offset the emitter computed lowers back to the operand the image holds.
/// </summary>
static class SpDeltaFlow
{
    /// <summary>The delta before each instruction (from its run head) and whether it is known.</summary>
    public static void Compute(IReadOnlyList<Instruction> run, int[] before, bool[] known)
    {
        int count = run.Count;
        var positionOf = new Dictionary<uint, int>(count);
        for (int position = 0; position < count; position++)
        {
            positionOf[run[position].Address] = position;
        }

        bool[] seen = new bool[count];
        bool[] stateKnown = new bool[count];
        int[] stateDelta = new int[count];
        var pending = new Stack<int>();

        void Reach(int position, int delta, bool deltaKnown)
        {
            if (!seen[position])
            {
                seen[position] = true;
                stateKnown[position] = deltaKnown;
                stateDelta[position] = delta;
                pending.Push(position);
                return;
            }

            if (stateKnown[position] == deltaKnown && (!deltaKnown || stateDelta[position] == delta))
            {
                return;
            }

            bool wasKnown = stateKnown[position];
            stateKnown[position] = false;
            if (wasKnown)
            {
                pending.Push(position);
            }
        }

        static bool EndsFallThrough(M68000.Family family) => family is M68000.Family.Bra or M68000.Family.Rts or
            M68000.Family.Rtr or M68000.Family.Rte or M68000.Family.Jmp or M68000.Family.Stop or
            M68000.Family.Illegal;

        uint? BranchTarget(Instruction instruction)
        {
            if (instruction.Family is M68000.Family.Bcc or M68000.Family.Bra or M68000.Family.Bsr or
                M68000.Family.Dbcc)
            {
                return instruction.Target;
            }

            if (instruction.Family == M68000.Family.Jmp && instruction.Operands.Length == 1 &&
                instruction.Operands[0].Kind is OperandKind.AbsoluteShort or OperandKind.AbsoluteLong)
            {
                return Decompiler.AbsoluteAddress(instruction.Operands[0]);
            }

            return null;
        }

        Reach(0, 0, true);
        while (pending.Count > 0)
        {
            int position = pending.Pop();
            Instruction instruction = run[position];
            int? change = stateKnown[position] ? Lowerer.StackDeltaChange(instruction) : null;
            bool outKnown = change is not null;
            int outDelta = outKnown ? stateDelta[position] + change!.Value : stateDelta[position];

            if (!EndsFallThrough(instruction.Family) && position + 1 < count)
            {
                Reach(position + 1, outDelta, outKnown);
            }

            if (BranchTarget(instruction) is { } target && positionOf.TryGetValue(target, out int destination) &&
                destination != position)
            {
                Reach(destination, outDelta, outKnown);
            }
        }

        for (int position = 0; position < count; position++)
        {
            before[position] = seen[position] ? stateDelta[position] : 0;
            known[position] = seen[position] && stateKnown[position];
        }
    }
}

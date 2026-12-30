using TheST.Emulator.Analysis.Disassembly;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>
/// The stack-pointer offset from a run's head at every instruction of a frameless run (#604, #724,
/// #729). The offset is carried along the run's own edges — a branch target inside the run and the
/// fall-through — not linearly, so a block reached by a branch after an <c>rts</c> starts at the
/// delta that branch carries. A join of two different deltas, an instruction whose sp effect is not
/// statically known, and an instruction not reached from the run head within the run all leave the
/// offset unknown. The emitter and the compiler both read this table, so a slot declared at the
/// offset the emitter computed lowers back to the operand the image holds.
/// <para>
/// Across a run's boundary (#729) the offset is carried by a whole-image fixpoint over the unframed
/// runs: a cross-run branch into another run's interior (a shared tail), or a same-group branch,
/// carries the source's offset unchanged — both runs' heads are the reference — and a branch to a
/// continuation's head fixes that continuation's base. A jump to a function's head (a tail call) or
/// a <c>bsr</c> is its own frame and carries nothing. Every run's value is stored head-relative
/// (<c>value - base</c>: a head run's base is 0, a continuation's is the value at its head) because
/// the source tables and the compiler read head-relative offsets; where the fixpoint has no value
/// the run's own in-run result stands, so a known statement never turns unknown. Framed runs
/// (<c>LINK a6</c>) carry no stack-pointer offset and are excluded on both sides.
/// </para>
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

        Reach(0, 0, true);
        while (pending.Count > 0)
        {
            int position = pending.Pop();
            Instruction instruction = run[position];
            (int outDelta, bool outKnown) = Step(instruction, stateDelta[position], stateKnown[position]);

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

    /// <summary>
    /// The head-relative delta before every instruction of every run (#729): the run's own in-run
    /// table (<see cref="Compute"/>) extended by the whole-image fixpoint across the unframed runs'
    /// edges. <paramref name="framed"/> marks a run that carries a <c>LINK</c> frame (excluded);
    /// <paramref name="continuation"/> marks a run whose head is a continuation of another run (its
    /// base is the value the incoming branches carry to its head; every other run's head is its own
    /// frame, base 0). A run's entries are left at the in-run result wherever the fixpoint has no
    /// value — an unresolved base, an unknown source, a join of two different known values.
    /// </summary>
    public static void ComputeAcross(
        IReadOnlyList<IReadOnlyList<Instruction>> runs,
        IReadOnlyList<bool> framed,
        IReadOnlyList<bool> continuation,
        IReadOnlyList<int[]> before,
        IReadOnlyList<bool[]> known)
    {
        int runCount = runs.Count;
        for (int runIndex = 0; runIndex < runCount; runIndex++)
        {
            if (!framed[runIndex])
            {
                Compute(runs[runIndex], before[runIndex], known[runIndex]);
            }
        }

        var positionOf = new Dictionary<uint, (int Run, int Position)>();
        var seen = new bool[runCount][];
        var stateKnown = new bool[runCount][];
        var stateDelta = new int[runCount][];
        for (int runIndex = 0; runIndex < runCount; runIndex++)
        {
            int count = runs[runIndex].Count;
            seen[runIndex] = new bool[count];
            stateKnown[runIndex] = new bool[count];
            stateDelta[runIndex] = new int[count];
            if (framed[runIndex])
            {
                continue;
            }

            for (int position = 0; position < count; position++)
            {
                positionOf[runs[runIndex][position].Address] = (runIndex, position);
            }
        }

        var pending = new Stack<(int Run, int Position)>();

        void Reach(int runIndex, int position, int delta, bool deltaKnown)
        {
            if (!seen[runIndex][position])
            {
                seen[runIndex][position] = true;
                stateKnown[runIndex][position] = deltaKnown;
                stateDelta[runIndex][position] = delta;
                pending.Push((runIndex, position));
                return;
            }

            if (stateKnown[runIndex][position] == deltaKnown &&
                (!deltaKnown || stateDelta[runIndex][position] == delta))
            {
                return;
            }

            bool wasKnown = stateKnown[runIndex][position];
            stateKnown[runIndex][position] = false;
            if (wasKnown)
            {
                pending.Push((runIndex, position));
            }
        }

        for (int runIndex = 0; runIndex < runCount; runIndex++)
        {
            if (!framed[runIndex] && !continuation[runIndex] && runs[runIndex].Count > 0)
            {
                Reach(runIndex, 0, 0, true);
            }
        }

        while (pending.Count > 0)
        {
            (int runIndex, int position) = pending.Pop();
            IReadOnlyList<Instruction> run = runs[runIndex];
            Instruction instruction = run[position];
            (int outDelta, bool outKnown) = Step(instruction, stateDelta[runIndex][position],
                stateKnown[runIndex][position]);

            if (!EndsFallThrough(instruction.Family) && position + 1 < run.Count)
            {
                Reach(runIndex, position + 1, outDelta, outKnown);
            }

            if (BranchTarget(instruction) is not { } target ||
                !positionOf.TryGetValue(target, out (int Run, int Position) destination))
            {
                continue;
            }

            if (destination.Run == runIndex)
            {
                if (destination.Position != position)
                {
                    Reach(runIndex, destination.Position, outDelta, outKnown);
                }
            }
            else if (instruction.Family != M68000.Family.Bsr)
            {
                // A cross-run branch carries the source's offset into the destination's coordinates:
                // the destination head is the reference on both sides (a shared tail's head and a
                // function's head are base 0). A jump to a function's head is a tail call into a new
                // frame and carries nothing; only a jump to a continuation's head fixes its base.
                if (destination.Position != 0 || continuation[destination.Run])
                {
                    Reach(destination.Run, destination.Position, outDelta, outKnown);
                }
            }
        }

        for (int runIndex = 0; runIndex < runCount; runIndex++)
        {
            if (framed[runIndex])
            {
                continue;
            }

            int baseDelta = 0;
            if (continuation[runIndex])
            {
                if (!seen[runIndex][0] || !stateKnown[runIndex][0])
                {
                    continue;
                }

                baseDelta = stateDelta[runIndex][0];
            }

            for (int position = 0; position < runs[runIndex].Count; position++)
            {
                if (!seen[runIndex][position] || !stateKnown[runIndex][position])
                {
                    continue;
                }

                before[runIndex][position] = stateDelta[runIndex][position] - baseDelta;
                known[runIndex][position] = true;
            }
        }
    }

    static (int Delta, bool Known) Step(Instruction instruction, int delta, bool deltaKnown)
    {
        if (!deltaKnown)
        {
            return (delta, false);
        }

        int? change = Lowerer.StackDeltaChange(instruction);
        return change is null ? (delta, false) : (delta + change.Value, true);
    }

    static bool EndsFallThrough(M68000.Family family) => family is M68000.Family.Bra or M68000.Family.Rts or
        M68000.Family.Rtr or M68000.Family.Rte or M68000.Family.Jmp or M68000.Family.Stop or
        M68000.Family.Illegal;

    static uint? BranchTarget(Instruction instruction)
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
}

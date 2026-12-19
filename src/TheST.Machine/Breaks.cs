namespace TheST.Machine;

/// <summary>
/// The breakpoint factories (design/analysis-toolchain.md §3.4): each returns a
/// <see cref="BreakCondition"/> for <see cref="Engine.BreakWhen"/> or <see cref="Engine.RunUntil"/>.
///
/// <para>
/// The stateful factories take the <see cref="Machine"/> so they can capture their baseline now —
/// the run counters, the CPU's instruction count, the RAM cells' <c>SetAt</c>, the channel's newest
/// sequence number. Set the condition before calling <see cref="Engine.Run"/>: it fires the first time
/// its question is true, the engine clears it and pauses, and <see cref="Engine.Resume"/> continues.
/// </para>
/// </summary>
public static class Breaks
{
    /// <summary>Fires at the first batch at or after <paramref name="instant"/>.</summary>
    public static BreakCondition AtTime(long instant) => new AtTimeCondition(instant).Evaluate;

    /// <summary>Fires when the CPU's program counter equals <paramref name="pc"/> at a batch boundary.</summary>
    public static BreakCondition AtPc(uint pc) => new AtPcCondition(pc).Evaluate;

    /// <summary>Fires the next time <paramref name="chip"/> runs (one step for that chip).</summary>
    public static BreakCondition ChipStep(Machine machine, Chip chip)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(chip);
        int index = machine.View.Runs.IndexOf(chip);
        if (index < 0)
        {
            throw new ArgumentException($"{chip.Name} is not a chip of this machine", nameof(chip));
        }

        return new ChipStepCondition(index, machine.View.Runs[index]).Evaluate;
    }

    /// <summary>Fires the next time the chip at <paramref name="chipIndex"/> (Engine.Chips order) runs.</summary>
    public static BreakCondition ChipStep(Machine machine, int chipIndex)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ValidateChipIndex(machine, chipIndex);
        return new ChipStepCondition(chipIndex, machine.View.Runs[chipIndex]).Evaluate;
    }

    /// <summary>Fires once <paramref name="chip"/> has run <paramref name="steps"/> more times.</summary>
    public static BreakCondition ChipRuns(Machine machine, Chip chip, long steps)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(chip);
        int index = machine.View.Runs.IndexOf(chip);
        if (index < 0)
        {
            throw new ArgumentException($"{chip.Name} is not a chip of this machine", nameof(chip));
        }

        return ChipRuns(machine, index, steps);
    }

    /// <summary>Fires once the chip at <paramref name="chipIndex"/> has run <paramref name="steps"/> more times.</summary>
    public static BreakCondition ChipRuns(Machine machine, int chipIndex, long steps)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ValidateChipIndex(machine, chipIndex);
        if (steps <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(steps), steps, "the step count must be positive");
        }

        return new ChipRunsCondition(chipIndex, machine.View.Runs[chipIndex], steps).Evaluate;
    }

    /// <summary>Fires once the CPU has retired <paramref name="instructions"/> more instructions (default 1).</summary>
    public static BreakCondition Instructions(Machine machine, long instructions = 1)
    {
        ArgumentNullException.ThrowIfNull(machine);
        if (instructions <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(instructions), instructions, "the instruction count must be positive");
        }

        return new InstructionsCondition(machine.View.Cpu.Instructions, instructions).Evaluate;
    }

    /// <summary>
    /// Fires when any of RAM's <paramref name="bytes"/> cells starting at logical <paramref name="address"/>
    /// is written — the cell's <c>SetAt</c> moved past the value it had when the condition was made.
    /// </summary>
    public static BreakCondition MemoryChanges(Machine machine, uint address, int bytes = 1)
    {
        ArgumentNullException.ThrowIfNull(machine);
        if (bytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bytes), bytes, "the byte count must be positive");
        }

        if (address >= 0x400000 || address + (uint)bytes > 0x400000)
        {
            throw new ArgumentOutOfRangeException(nameof(address), $"${address:X6}+{bytes} is outside the RAM window $000000–$3FFFFF");
        }

        IMemoryView memory = machine.View.Memory;
        var baseline = new long[bytes];
        for (int i = 0; i < bytes; i++)
        {
            baseline[i] = memory.SetAt(address + (uint)i);
        }

        return new MemoryChangesCondition(address, baseline).Evaluate;
    }

    /// <summary>
    /// Fires when a record appended to <paramref name="channel"/> since the previous call matches
    /// <paramref name="match"/> (any record when <paramref name="match"/> is null).
    /// </summary>
    public static BreakCondition Record(Machine machine, Channel channel, Func<Record, bool>? match = null)
    {
        ArgumentNullException.ThrowIfNull(machine);
        IWireLog log = machine.View.Log(channel);
        long afterSeq = log.Count > 0 ? log[log.Count - 1].Seq : long.MinValue;
        return new RecordCondition(channel, match ?? (static _ => true), afterSeq).Evaluate;
    }

    /// <summary>Fires when any of the conditions is true (every condition is evaluated, so stateful ones keep up).</summary>
    public static BreakCondition Any(params BreakCondition[] conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        if (conditions.Length == 0)
        {
            throw new ArgumentException("give at least one condition", nameof(conditions));
        }

        foreach (BreakCondition condition in conditions)
        {
            ArgumentNullException.ThrowIfNull(condition, nameof(conditions));
        }

        return new AnyCondition(conditions).Evaluate;
    }

    /// <summary>Fires when every condition is true (every condition is evaluated, so stateful ones keep up).</summary>
    public static BreakCondition All(params BreakCondition[] conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        if (conditions.Length == 0)
        {
            throw new ArgumentException("give at least one condition", nameof(conditions));
        }

        foreach (BreakCondition condition in conditions)
        {
            ArgumentNullException.ThrowIfNull(condition, nameof(conditions));
        }

        return new AllCondition(conditions).Evaluate;
    }

    static void ValidateChipIndex(Machine machine, int chipIndex)
    {
        int count = machine.View.Runs.Count;
        if ((uint)chipIndex >= (uint)count)
        {
            throw new ArgumentOutOfRangeException(nameof(chipIndex), chipIndex, $"a chip index is 0…{count - 1}");
        }
    }

    sealed class AtTimeCondition(long trigger)
    {
        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view) => instant >= trigger;
    }

    sealed class AtPcCondition(uint pc)
    {
        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view) => view.Cpu.PC == pc;
    }

    sealed class ChipStepCondition(int chipIndex, long baseline)
    {
        long _lastSeen = baseline;

        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view)
        {
            long now = runs[chipIndex];
            if (now > _lastSeen)
            {
                _lastSeen = now;
                return true;
            }

            return false;
        }
    }

    sealed class ChipRunsCondition(int chipIndex, long baseline, long steps)
    {
        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view) =>
            runs[chipIndex] >= baseline + steps;
    }

    sealed class InstructionsCondition(long baseline, long count)
    {
        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view) =>
            view.Cpu.Instructions >= baseline + count;
    }

    sealed class MemoryChangesCondition(uint address, long[] baseline)
    {
        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view)
        {
            IMemoryView memory = view.Memory;
            for (int i = 0; i < baseline.Length; i++)
            {
                if (memory.SetAt(address + (uint)i) > baseline[i])
                {
                    return true;
                }
            }

            return false;
        }
    }

    sealed class RecordCondition(Channel channel, Func<Record, bool> match, long afterSeq)
    {
        long _afterSeq = afterSeq;

        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view)
        {
            IWireLog log = view.Log(channel);
            int index = log.IndexAfter(_afterSeq);
            if (index < 0 || log.Count == 0)
            {
                return false;
            }

            bool hit = false;
            int newest = log.Count - 1;
            for (int i = index; i <= newest; i++)
            {
                if (match(log[i]))
                {
                    hit = true;
                }
            }

            _afterSeq = log[newest].Seq;
            return hit;
        }
    }

    sealed class AnyCondition(BreakCondition[] conditions)
    {
        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view)
        {
            bool hit = false;
            for (int i = 0; i < conditions.Length; i++)
            {
                if (conditions[i](instant, in runs, view))
                {
                    hit = true;
                }
            }

            return hit;
        }
    }

    sealed class AllCondition(BreakCondition[] conditions)
    {
        internal bool Evaluate(long instant, in ChipRuns runs, MachineView view)
        {
            bool all = true;
            for (int i = 0; i < conditions.Length; i++)
            {
                if (!conditions[i](instant, in runs, view))
                {
                    all = false;
                }
            }

            return all;
        }
    }
}

namespace TheST.Machine;

/// <summary>
/// A condition, called at each batch boundary — once per instant, after that instant's batch has been
/// drained, before the next instant is picked (design/analysis-toolchain.md §3.1). The three arguments
/// are the ruling's three objects: the absolute machine time of the batch just drained, the per-chip
/// run counters, and the machine's one view (a reference, never a copy).
///
/// <para>
/// The condition observes and cannot write: <see cref="MachineView"/> exposes no setter and no path
/// back into the machine. When it returns true the engine pauses, clears <see cref="Engine.BreakWhen"/>
/// (one-shot) and <see cref="Engine.Run"/> returns that instant; the caller inspects the view and calls
/// <see cref="Engine.Resume"/> to continue. Use <see cref="Engine.RunUntil"/> for the one-line form.
/// </para>
/// </summary>
/// <param name="instant">The absolute machine time of the batch just drained.</param>
/// <param name="runs">The cumulative per-chip resume counters, indexed like <see cref="Engine.Chips"/>.</param>
/// <param name="view">The live view of the machine at <paramref name="instant"/>.</param>
public delegate bool BreakCondition(long instant, in ChipRuns runs, MachineView view);

/// <summary>
/// The engine's per-chip run counters, one slot per <see cref="Engine.Chips"/> entry, cumulative for the
/// engine's life (design/analysis-toolchain.md §3.1). A <c>readonly struct</c> over the engine's own
/// array: handing one to a condition allocates nothing.
///
/// <para>
/// The slot order is <see cref="Engine.Chips"/>' index order (not a chip's sparse <see cref="Chip.Id"/>).
/// Use <see cref="IndexOf"/> or the <see cref="ChipRuns.this[Chip]"/> indexer to name a chip.
/// </para>
/// </summary>
public readonly struct ChipRuns
{
    readonly long[] _counts;
    readonly IReadOnlyList<Chip> _chips;
    readonly int _count;

    internal ChipRuns(long[] counts, IReadOnlyList<Chip> chips, int count)
    {
        _counts = counts;
        _chips = chips;
        _count = count;
    }

    /// <summary>How many chips the engine holds — one counter each.</summary>
    public int Count => _count;

    /// <summary>How many times chip <paramref name="index"/> (in <see cref="Engine.Chips"/> order) has run.</summary>
    public long this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"a chip index is 0…{_count - 1}");
            }

            return _counts[index];
        }
    }

    /// <summary>How many times <paramref name="chip"/> has run.</summary>
    public long this[Chip chip]
    {
        get
        {
            int index = IndexOf(chip);
            if (index < 0)
            {
                throw new ArgumentException($"{chip.Name} is not a chip of this engine", nameof(chip));
            }

            return _counts[index];
        }
    }

    /// <summary>The slot of <paramref name="chip"/> in <see cref="Engine.Chips"/>, or -1 if it is not one.</summary>
    public int IndexOf(Chip chip)
    {
        for (int i = 0; i < _count; i++)
        {
            if (ReferenceEquals(_chips[i], chip))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Every chip's resume count added up — the machine's total resumes.</summary>
    public long Total
    {
        get
        {
            long total = 0;
            for (int i = 0; i < _count; i++)
            {
                total += _counts[i];
            }

            return total;
        }
    }
}

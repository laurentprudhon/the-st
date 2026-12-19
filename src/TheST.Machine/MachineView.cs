namespace TheST.Machine;

/// <summary>
/// The machine's read-only surface for the debugger (design/analysis-toolchain.md §3.2, the owner's
/// ruling of 2026-12-19): <b>the machine itself implements this interface</b>, so the debugger holds a
/// reference to the live machine typed as <see cref="MachineView"/> — no separate view object, no
/// copy, no snapshot, always in sync, and the batch boundary allocates nothing.
///
/// <para>
/// The machine exposes only the parts' own debug interfaces (<see cref="ICpuView"/>, …), and each
/// part implements its interface over its live state. There are no setters and no path back into the
/// machine's writes.
/// </para>
/// </summary>
public interface MachineView
{
    /// <summary>The machine's present instant (at a condition's call: the batch's instant).</summary>
    long Instant { get; }

    /// <summary>The per-chip resume counters, cumulative for the engine's life.</summary>
    ChipRuns Runs { get; }

    ICpuView Cpu { get; }
    IScuView Scu { get; }
    IVideoView Video { get; }
    ITimersView Timers { get; }
    ISoundView Sound { get; }
    IDiskView Disk { get; }
    IControllersView Controllers { get; }
    IBlitterView Blitter { get; }

    /// <summary>The bus grant chain's levels and who is pulling them.</summary>
    IBusView Bus { get; }

    /// <summary>RAM at logical addresses, with each cell's one-previous-value history.</summary>
    IMemoryView Memory { get; }

    /// <summary>The current value of a wire (or internal channel) at <see cref="Instant"/>.</summary>
    ushort Wire(Channel channel);

    /// <summary>The channel's ring of the last 256 records — read it in place.</summary>
    IWireLog Log(Channel channel);

    /// <summary>
    /// A byte at any logical 68000 address as the SCU's own decode maps it — RAM, or the ROM image
    /// (its window at <c>$E00000</c>, the top mirror, and the low vectors while the overlay is on).
    /// Reads no device register and has no side effect: I/O space answers <c>$FF</c>. The debugger's
    /// disassembler and memory view read both spaces through it.
    /// </summary>
    byte ReadByte(uint address);

    /// <summary>The big-endian word at an even logical address through the same map as <see cref="ReadByte"/>.</summary>
    ushort ReadWord(uint address);
}

/// <summary>Read-only view of a <see cref="ValueLog"/> ring (the storage itself implements it).</summary>
public interface IWireLog
{
    Channel Channel { get; }
    int Capacity { get; }
    int Count { get; }
    bool IsEmpty { get; }
    long? OldestInstant { get; }
    long? NewestInstant { get; }
    long Overwritten { get; }

    Record this[int index] { get; }

    ushort ValueAt(long instant);
    ushort NextValue(long instant);
    int IndexAtOrBefore(long instant);
    int IndexAtOrAfter(long instant);
    int IndexAfter(long seq);
    bool HasRecordAfter(long seq);
    bool ChangesAtOrAfter(long instant);
}

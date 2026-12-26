namespace TheST.Machine;

/// <summary>The bus grant chain at the instant: the three levels and who is pulling them.</summary>
public interface IBusView
{
    bool Br { get; }
    bool Bg { get; }
    bool Bgack { get; }
    bool ScuRequests { get; }
    bool BlitterRequests { get; }
    bool ScuAcknowledges { get; }
    bool BlitterAcknowledges { get; }
    long Conflicts { get; }
}

/// <summary>The 68000's current bus cycle as the bus wire carries it.</summary>
public readonly record struct CpuBusCycle(uint Address, ushort Control, ushort Data, bool Asserted, bool Faulted)
{
    public bool IsWrite => (Control & 0x0100) != 0;
    public bool IsWord => (Control & 0x0010) != 0;
}

/// <summary>The 68000's register file, pipeline, instruction counter and last bus cycle (live).</summary>
public interface ICpuView
{
    uint D0 { get; }
    uint D1 { get; }
    uint D2 { get; }
    uint D3 { get; }
    uint D4 { get; }
    uint D5 { get; }
    uint D6 { get; }
    uint D7 { get; }

    uint A0 { get; }
    uint A1 { get; }
    uint A2 { get; }
    uint A3 { get; }
    uint A4 { get; }
    uint A5 { get; }
    uint A6 { get; }
    uint A7 { get; }
    uint USP { get; }
    uint SSP { get; }
    uint PC { get; }
    ushort SR { get; }

    /// <summary>
    /// The instruction's own address — the address temporary the decode latches on the opcode's word
    /// (<c>AT</c>, <c>AtEqualsConsumed</c>): at an instruction boundary <see cref="PC"/> is the adder
    /// four bytes past it and <see cref="Ird"/> is the word at this address. Inside the shift,
    /// multiply and divide loops the part borrows <c>AT</c> for the stream position it is about to
    /// spend (<c>AtEqualsAu</c>), so a sample taken there is not an instruction address — the same
    /// limit as a <see cref="PC"/> sample (#531, #588; design/machine-debugging.md §4.1).
    /// </summary>
    uint InstructionAddress { get; }

    /// <summary>The word being executed, the queue head and the word behind it.</summary>
    ushort Ird { get; }
    ushort Ir { get; }
    ushort Irc { get; }
    bool IrcValid { get; }

    /// <summary>Instructions retired.</summary>
    long Instructions { get; }

    /// <summary>True in the STOP state / true when halted on a double fault.</summary>
    bool Stopped { get; }
    bool Halted { get; }

    /// <summary>The most recent bus cycle at or before the chip's clock.</summary>
    CpuBusCycle Cycle { get; }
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

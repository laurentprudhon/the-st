using System.Collections.Immutable;
using TheST.Machine;
using TheST.Machine.Chips;

namespace TheST.Emulator.Debugger;

/// <summary>
/// One byte received on the keyboard ACIA (design/analysis-toolchain.md §4.1): the instant it arrived
/// and the byte, plus the instant and program counter of the read that took it out of the ACIA's data
/// register when one was observed. <see cref="ReadAt"/> and <see cref="ReadingPc"/> are null for a
/// byte no read has taken yet.
/// </summary>
public sealed record InputByte(
    long ReceivedAt,
    byte Value,
    long? ReadAt = null,
    uint? ReadingPc = null)
{
    /// <summary>Whether the processor has read the byte since it arrived.</summary>
    public bool Read => ReadingPc is not null;
}

/// <summary>One read of the keyboard ACIA's data register — the PC that read it and when.</summary>
public sealed record InputRead(long Instant, uint Pc, byte? Value);

/// <summary>
/// One vector install: a write to the vector table or the VBL queue that the debugger watched
/// (<c>$118</c> the IKBD vector, <c>$70</c> the VBL vector, <c>$454</c>/<c>$456</c> the VBL queue's
/// count and pointer).
/// </summary>
public sealed record VectorInstall(long Instant, uint Address, uint Value, uint Pc, int Bytes);

/// <summary>The observed input records: ACIA receives, the reads that took them, and vector installs.</summary>
public sealed record InputLedger(
    ImmutableArray<InputByte> Bytes,
    ImmutableArray<InputRead> Reads,
    ImmutableArray<VectorInstall> Vectors)
{
    /// <summary>An empty input ledger.</summary>
    public static InputLedger Empty =>
        new(ImmutableArray<InputByte>.Empty, ImmutableArray<InputRead>.Empty, ImmutableArray<VectorInstall>.Empty);
}

/// <summary>
/// The debugger's input view (design/analysis-toolchain.md §4.1): the keyboard ACIA's live state,
/// each byte it received with its instant and the PC that read it, and the vectors installed.
/// </summary>
public sealed class InputView
{
    readonly MachineView _view;
    readonly List<InputByte> _bytes = [];
    readonly List<InputRead> _reads = [];
    readonly List<VectorInstall> _vectors = [];

    /// <summary>Create the view over a machine's live debug interface.</summary>
    public InputView(MachineView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
    }

    // ---- the keyboard ACIA's live state -----------------------------------------------------------

    IAciaView Keyboard => _view.Controllers.Keyboard;

    public byte ControlRegister => Keyboard.ControlRegister;
    public int Divisor => Keyboard.Divisor;
    public bool Programmed => Keyboard.Programmed;
    public byte Received => Keyboard.Received;
    public bool ReceiveFull => Keyboard.ReceiveFull;
    public bool Receiving => Keyboard.Receiving;
    public bool IrqAsserted => Keyboard.IrqAsserted;
    public bool Pending => Keyboard.Pending;
    public byte PendingByte => Keyboard.PendingByte;
    public long PendingAt => Keyboard.PendingAt;
    public bool TransmitterEmpty => Keyboard.TransmitterEmpty(_view.Instant);

    /// <summary>The IKBD's own mode and input lines, for a reader reading the whole input path.</summary>
    public bool AbsoluteMode => _view.Controllers.AbsoluteMode;
    public bool KeycodeMode => _view.Controllers.KeycodeMode;
    public int PressedCells => _view.Controllers.PressedCells;

    // ---- the observed ledgers ---------------------------------------------------------------------

    /// <summary>Every byte received, every data-register read the observer saw, and every vector install.</summary>
    public InputLedger Ledger => new(
        [.. _bytes],
        [.. _reads],
        [.. _vectors]);

    /// <summary>The bytes received on the keyboard ACIA, in arrival order.</summary>
    public ImmutableArray<InputByte> Bytes => [.. _bytes];

    /// <summary>The vector installs observed, in order.</summary>
    public ImmutableArray<VectorInstall> Vectors => [.. _vectors];

    internal void AddReceive(long instant, byte value)
    {
        _bytes.Add(new InputByte(instant, value));
    }

    internal void NoteRead(long instant, uint pc, byte? value)
    {
        _reads.Add(new InputRead(instant, pc, value));

        // Pair the read with the oldest unread receive that had arrived by its instant — the ACIA
        // holds one byte, so this is the byte the data register answered.
        for (int index = 0; index < _bytes.Count; index++)
        {
            InputByte candidate = _bytes[index];
            if (!candidate.Read && candidate.ReceivedAt <= instant && (value is null || candidate.Value == value))
            {
                _bytes[index] = candidate with { ReadAt = instant, ReadingPc = pc };
                return;
            }
        }
    }

    internal void AddVector(VectorInstall install)
    {
        // A long write is two bus cycles at the same base address; keep one install per address/instant.
        for (int index = _vectors.Count - 1; index >= 0 && _vectors[index].Instant == install.Instant; index--)
        {
            if (_vectors[index].Address == install.Address)
            {
                _vectors[index] = install;
                return;
            }
        }

        _vectors.Add(install);
    }

    internal void ClearLedgers()
    {
        _bytes.Clear();
        _reads.Clear();
        _vectors.Clear();
    }
}

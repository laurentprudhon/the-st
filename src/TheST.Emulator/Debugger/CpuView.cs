using System.Collections.Immutable;
using System.Globalization;
using TheST.Machine;

namespace TheST.Emulator.Debugger;

/// <summary>The 68000's condition-code bits as one value, named for a reader.</summary>
public readonly record struct ConditionCodes(bool Carry, bool Overflow, bool Zero, bool Negative, bool Extend)
{
    /// <summary>One line: <c>T</c> and <c>S</c> from the supervisor bit too are CpuView's, the five here.</summary>
    public string Text
    {
        get
        {
            string flags = string.Concat(
                Extend ? "X" : "-",
                Negative ? "N" : "-",
                Zero ? "Z" : "-",
                Overflow ? "V" : "-",
                Carry ? "C" : "-");
            return flags;
        }
    }
}

/// <summary>
/// The debugger's live CPU view (design/analysis-toolchain.md §4.1): the 68000's registers, the next
/// instruction in text, and the stack from the active stack pointer, read from the machine view.
/// </summary>
public sealed class CpuView
{
    readonly MachineView _view;

    /// <summary>Create the view over a machine's live debug interface.</summary>
    public CpuView(MachineView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
    }

    // ---- the register file, live -----------------------------------------------------------------

    public uint D0 => _view.Cpu.D0;
    public uint D1 => _view.Cpu.D1;
    public uint D2 => _view.Cpu.D2;
    public uint D3 => _view.Cpu.D3;
    public uint D4 => _view.Cpu.D4;
    public uint D5 => _view.Cpu.D5;
    public uint D6 => _view.Cpu.D6;
    public uint D7 => _view.Cpu.D7;

    public uint A0 => _view.Cpu.A0;
    public uint A1 => _view.Cpu.A1;
    public uint A2 => _view.Cpu.A2;
    public uint A3 => _view.Cpu.A3;
    public uint A4 => _view.Cpu.A4;
    public uint A5 => _view.Cpu.A5;
    public uint A6 => _view.Cpu.A6;
    public uint A7 => _view.Cpu.A7;

    public uint USP => _view.Cpu.USP;
    public uint SSP => _view.Cpu.SSP;
    public uint PC => _view.Cpu.PC;
    public ushort SR => _view.Cpu.SR;

    /// <summary>
    /// The instruction's own address (the CPU's AT latch): its opcode is IRD, and at an instruction
    /// boundary it is <c>PC − 4</c> — <c>PC</c> is the 68000's address adder (#531, #588).
    /// </summary>
    public uint InstructionAddress => _view.Cpu.InstructionAddress;

    /// <summary>The five condition codes, named.</summary>
    public ConditionCodes Codes => new(
        Carry: (SR & 0x0001) != 0,
        Overflow: (SR & 0x0002) != 0,
        Zero: (SR & 0x0004) != 0,
        Negative: (SR & 0x0008) != 0,
        Extend: (SR & 0x0010) != 0);

    /// <summary>The supervisor bit of SR.</summary>
    public bool Supervisor => (SR & 0x2000) != 0;

    /// <summary>The interrupt mask (SR bits 8–10).</summary>
    public int InterruptMask => (SR >> 8) & 7;

    public long Instructions => _view.Cpu.Instructions;
    public bool Stopped => _view.Cpu.Stopped;
    public bool Halted => _view.Cpu.Halted;

    /// <summary>The register file as compact one-line text: <c>d0=… … pc=… sr=…</c>.</summary>
    public string RegistersText =>
        $"d0=${D0.ToString("X8", CultureInfo.InvariantCulture)} d1=${D1.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"d2=${D2.ToString("X8", CultureInfo.InvariantCulture)} d3=${D3.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"d4=${D4.ToString("X8", CultureInfo.InvariantCulture)} d5=${D5.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"d6=${D6.ToString("X8", CultureInfo.InvariantCulture)} d7=${D7.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"a0=${A0.ToString("X8", CultureInfo.InvariantCulture)} a1=${A1.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"a2=${A2.ToString("X8", CultureInfo.InvariantCulture)} a3=${A3.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"a4=${A4.ToString("X8", CultureInfo.InvariantCulture)} a5=${A5.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"a6=${A6.ToString("X8", CultureInfo.InvariantCulture)} a7=${A7.ToString("X8", CultureInfo.InvariantCulture)} " +
        $"pc=${PC.ToString("X6", CultureInfo.InvariantCulture)} sr=${SR.ToString("X4", CultureInfo.InvariantCulture)} ({Codes.Text})";

    // ---- the next instruction, in text ----------------------------------------------------------

    /// <summary>
    /// The instruction the CPU is at — formatted at its own address (the AT latch), whose word is
    /// IRD — by the debugger's small disassembler. Not at <c>PC</c>: the adder sits four bytes past
    /// an instruction's opcode at an instruction boundary, so formatting there decoded the word
    /// after the opcode (#531, #588).
    /// </summary>
    public DecodedInstruction NextInstruction => InstructionText.Format(_view, _view.Cpu.InstructionAddress);

    /// <summary>The next instruction's text alone.</summary>
    public string NextInstructionText => NextInstruction.Text;

    // ---- the stack ----------------------------------------------------------------------------

    /// <summary>
    /// The top <paramref name="longs"/> big-endian longs from the active stack pointer (A7).
    /// </summary>
    public ImmutableArray<uint> Stack(int longs = 8) => Stack(A7, longs);

    /// <summary>The top <paramref name="longs"/> longs from <paramref name="sp"/>, without moving it.</summary>
    public ImmutableArray<uint> Stack(uint sp, int longs = 8)
    {
        if (longs <= 0)
        {
            return ImmutableArray<uint>.Empty;
        }

        var words = ImmutableArray.CreateBuilder<uint>(longs);
        for (int index = 0; index < longs; index++)
        {
            words.Add(Long(sp + (uint)(index * 4)));
        }

        return words.ToImmutable();
    }

    /// <summary>
    /// The call chain by the 68000's frame pointer: <c>link a6</c> leaves the saved A6 at SP and the
    /// return address at SP+4, so each frame is one pair. The walk stops on a null, unaligned or
    /// out-of-range pointer, or at <paramref name="maxFrames"/> — it is a chain the guest built, not a
    /// promise the stack is a chain.
    /// </summary>
    /// <returns>(FramePointer, ReturnAddress) pairs, innermost first.</returns>
    public ImmutableArray<(uint FramePointer, uint ReturnAddress)> WalkStack(int maxFrames = 16, uint? framePointer = null)
    {
        if (maxFrames <= 0)
        {
            return ImmutableArray<(uint, uint)>.Empty;
        }

        uint start = framePointer ?? A7;
        if (start < 8 || (start & 1) != 0 || start > 0x003F_FFFC)
        {
            return ImmutableArray<(uint, uint)>.Empty;
        }

        var chain = ImmutableArray.CreateBuilder<(uint, uint)>();
        uint frame = start;
        for (int index = 0; index < maxFrames; index++)
        {
            if (frame < 8 || (frame & 1) != 0 || frame > 0x003F_FFFC)
            {
                break;
            }

            uint next = Long(frame);
            uint returnAddress = Long(frame + 4);
            chain.Add((frame, returnAddress));

            if (next == 0 || next == frame || next < frame || next - frame > 0x0010_0000)
            {
                break;
            }

            frame = next;
        }

        return chain.ToImmutable();
    }

    uint Long(uint address)
    {
        // RAM through the memory view; ROM or the low vectors through the system map. Both are
        // side-effect free, so a stack read cannot wake a part.
        try
        {
            return _view.Memory.Long(address & ~1u);
        }
        catch (ArgumentOutOfRangeException)
        {
            return ((uint)_view.ReadWord(address & ~1u) << 16) | _view.ReadWord((address + 2) & ~1u);
        }
    }
}

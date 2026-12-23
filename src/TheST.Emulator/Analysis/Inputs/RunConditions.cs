using System.Globalization;
using TheST.Machine;

namespace TheST.Emulator.Analysis.Inputs;

/// <summary>The three conditions a run schedule may carry (#519).</summary>
public enum RunConditionKind
{
    /// <summary>A word test the run must reach: the run stops at the first boundary it holds, and a run that never holds it fails (exit 1).</summary>
    Expect,

    /// <summary>A word test that ends the run without failing — the caller named the state to stop at.</summary>
    StopWhen,

    /// <summary>A PC range that ends the run without failing — the guest's PC inside <c>[Lo, Hi]</c> at a boundary.</summary>
    StopWhenPc,
}

/// <summary>
/// One condition on an injection run (<c>design/analysis-toolchain.md</c> §7.1, #519): a word test
/// <c>ADDR:MASK:VALUE</c> — the big-endian word at <c>ADDR</c>, <c>(word &amp; MASK) == VALUE</c>,
/// 16 bits wide — or a PC range <c>LO:HI</c>. Every condition is evaluated at each frame boundary
/// (the instant <c>frame x Ticks.Frame</c>), after the injections due at that boundary: a flag the
/// guest sets during a frame is read at the boundary that follows it (<see cref="Holds"/>).
/// </summary>
public sealed record RunCondition(
    RunConditionKind Kind,
    uint Address,
    uint Mask,
    uint Value,
    uint PcLo,
    uint PcHi,
    string Text)
{
    /// <summary>The machine's RAM window the conditions and peeks read: <c>$000000-$0FFFFF</c> (1 MiB).</summary>
    public const uint RamWindow = 0x0010_0000;

    /// <summary>Parse <c>--expect ADDR:MASK:VALUE</c>.</summary>
    public static RunCondition ParseExpect(string text) => ParseWord(RunConditionKind.Expect, "--expect", "expect", text);

    /// <summary>Parse <c>--stop-when ADDR:MASK:VALUE</c>.</summary>
    public static RunCondition ParseStopWhen(string text) => ParseWord(RunConditionKind.StopWhen, "--stop-when", "stop-when", text);

    /// <summary>Parse <c>--stop-when-pc LO:HI</c> — two hexadecimal addresses with <c>LO &lt;= HI</c>.</summary>
    public static RunCondition ParsePcRange(string text)
    {
        string[] fields = text.Split(':');
        if (fields.Length != 2 || fields[0].Length == 0 || fields[1].Length == 0)
        {
            throw new ArgumentException($"--stop-when-pc '{text}' is not 'LO:HI'");
        }

        uint lo = Hex(fields[0], $"--stop-when-pc LO of '{text}'");
        uint hi = Hex(fields[1], $"--stop-when-pc HI of '{text}'");
        if (lo > hi)
        {
            throw new ArgumentException($"--stop-when-pc '{text}' has LO 0x{lo.ToString("X", CultureInfo.InvariantCulture)} above HI 0x{hi.ToString("X", CultureInfo.InvariantCulture)}");
        }

        string label = "stop-when-pc " + Hex8(lo) + ":" + Hex8(hi);
        return new RunCondition(RunConditionKind.StopWhenPc, 0, 0, 0, lo, hi, label);
    }

    /// <summary>Does the condition hold at the current instant (the caller has stopped the machine at a boundary)?</summary>
    public bool Holds(TheST.Machine.Machine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);

        if (Kind == RunConditionKind.StopWhenPc)
        {
            uint pc = machine.Cpu.PC;
            return pc >= PcLo && pc <= PcHi;
        }

        return ((uint)machine.PeekWord(Address) & Mask) == (Value & Mask);
    }

    static RunCondition ParseWord(RunConditionKind kind, string option, string label, string text)
    {
        string[] fields = text.Split(':');
        if (fields.Length != 3 || fields[0].Length == 0 || fields[1].Length == 0 || fields[2].Length == 0)
        {
            throw new ArgumentException($"{option} '{text}' is not 'ADDR:MASK:VALUE'");
        }

        uint address = Hex(fields[0], $"{option} address of '{text}'");
        if ((long)address + 1 >= RamWindow)
        {
            throw new ArgumentException(
                $"{option} address 0x{address.ToString("X", CultureInfo.InvariantCulture)} is outside the machine's RAM window $000000-$0FFFFF: a word is read at ADDR and ADDR+1");
        }

        if ((address & 1) != 0)
        {
            throw new ArgumentException(
                $"{option} address 0x{address.ToString("X", CultureInfo.InvariantCulture)} is odd: a condition reads the 16-bit word at an even address");
        }

        uint mask = Hex(fields[1], $"{option} mask of '{text}'");
        uint value = Hex(fields[2], $"{option} value of '{text}'");
        if (mask > 0xFFFF || value > 0xFFFF)
        {
            throw new ArgumentException($"{option} '{text}' is wider than the word the condition reads (16 bits): mask and value are at most $FFFF");
        }

        string name = label + " " + Hex8(address) + ":" + mask.ToString("X4", CultureInfo.InvariantCulture) + ":" + value.ToString("X4", CultureInfo.InvariantCulture);
        return new RunCondition(kind, address, mask, value, 0, 0, name);
    }

    /// <summary>The word a condition reads through the machine's RAM (the big-endian word at <paramref name="address"/>) — the boundary's own value.</summary>
    public int Word(TheST.Machine.Machine machine) => machine.PeekWord(Address);

    static uint Hex(string text, string field)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        if (digits.Length == 0 || !uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
        {
            throw new ArgumentException($"{field} '{text}' is not hexadecimal");
        }

        return value;
    }

    static string Hex8(uint value) => value.ToString("X8", CultureInfo.InvariantCulture);
}

/// <summary>
/// One peek asked of an injection run: <c>--peek FRAME:ADDR:LEN</c>, <c>LEN</c> bytes of machine RAM
/// read at the frame boundary <c>FRAME x Ticks.Frame</c> — the same grammar and the same boundary
/// as <c>probe --peek</c> (#472). Frames run 1 through the run's <c>--frames</c> (frame <c>f</c> is the instant <c>f x Ticks.Frame</c>).
/// </summary>
public sealed record InputPeek(int Frame, uint Address, int Length)
{
    /// <summary>Parse <c>--peek FRAME:ADDR:LEN</c> against the run's frame count.</summary>
    public static InputPeek Parse(string text, int frames)
    {
        string[] fields = text.Split(':');
        if (fields.Length != 3 || fields[0].Length == 0 || fields[1].Length == 0 || fields[2].Length == 0)
        {
            throw new ArgumentException($"--peek '{text}' is not 'FRAME:ADDR:LEN'");
        }

        if (!int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int frame))
        {
            throw new ArgumentException($"--peek frame '{fields[0]}' is not a decimal frame number");
        }

        if (frame < 1 || frame > frames)
        {
            throw new ArgumentException($"--peek frame {frame} is outside [1, {frames}]: --frames is {frames}, and the run's boundaries are 1 through {frames}");
        }

        uint address = ParseHexAddress(fields[1], $"--peek address '{fields[1]}'");
        if (!int.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int length))
        {
            throw new ArgumentException($"--peek length '{fields[2]}' is not a decimal byte count");
        }

        if (length <= 0)
        {
            throw new ArgumentException($"--peek '{text}': length is not a count in 1..1048576");
        }

        if ((long)address + length > RunCondition.RamWindow)
        {
            throw new ArgumentException(
                $"--peek '{text}' reads past the machine's RAM window $000000-$0FFFFF");
        }

        return new InputPeek(frame, address, length);
    }

    static uint ParseHexAddress(string text, string field)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        if (digits.Length == 0 || !uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint address))
        {
            throw new ArgumentException($"{field} is not a hexadecimal address");
        }

        return address;
    }
}

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using TheST.Machine;

namespace TheST.Emulator.Debugger;

/// <summary>
/// One byte cell's value and its one-previous-value history — the memory view's history row
/// (design/analysis-toolchain.md §3.3, §4.1).
/// </summary>
public readonly record struct CellHistory(
    uint Address,
    byte Value,
    long SetAt,
    byte Previous,
    long PreviousSetAt);

/// <summary>
/// A GEMDOS base page (the 256-byte process descriptor at the start of a process's memory block):
/// the fields the debugger's base-page and TPA views read, at their GEMDOS offsets.
/// </summary>
public sealed record BasePage(
    uint Address,
    uint LowTpa,          // $00 p_lowtpa — the base page's own address
    uint HighTpa,         // $04 p_hitpa — end of the TPA
    uint TextBase,        // $08 p_tbase
    uint TextLength,      // $0C p_tlen
    uint DataBase,        // $10 p_dbase
    uint DataLength,      // $14 p_dlen
    uint BssBase,         // $18 p_bbase
    uint BssLength,       // $1C p_blen
    uint Dta,             // $20 p_xdta — the process's DTA
    uint Parent,          // $24 p_parent — the parent's base page
    uint Flags,           // $28 p_flags
    uint Environment)     // $2C p_env
{
    /// <summary>The TPA the process owns: its base page's low address through its high address.</summary>
    public uint TpaLow => LowTpa;
    public uint TpaHigh => HighTpa;

    /// <summary>Whether the header is self-consistent enough to trust as a base page.</summary>
    public bool LooksValid => LowTpa == Address && HighTpa > LowTpa;
}

/// <summary>
/// <see cref="MemoryView"/>'s structured screen: the screen RAM at the video base and its length.
/// The planar decode itself is <see cref="VideoView"/>'s.
/// </summary>
public sealed record ScreenMemory(uint Base, ImmutableArray<byte> Bytes);

/// <summary>
/// The debugger's live memory view (design/analysis-toolchain.md §4.1): dump, word/long/ASCII,
/// search, a cell's history, the base page, the TPA and the screen at the video base.
///
/// <para><b>Reads only.</b> Every read goes through the machine view's side-effect-free map — RAM
/// through <see cref="IMemoryView"/> (which carries the per-cell history), ROM through
/// <see cref="MachineView.ReadWord"/> — so a dump cannot append a record, wake a part or move an
/// instant.</para>
/// </summary>
public sealed class MemoryView
{
    /// <summary>The GEMDOS video-base pointer in low RAM: <c>_v_bas_ad</c>.</summary>
    public const uint VideoBaseAddress = 0x0000_044E;

    readonly MachineView _view;

    /// <summary>Create the view over a machine's live debug interface.</summary>
    public MemoryView(MachineView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
    }

    // ---- single cells ---------------------------------------------------------------------------

    /// <summary>The byte at a logical RAM address (odd addresses are the low lane).</summary>
    public byte Byte(uint address) => _view.Memory.Byte(address);

    /// <summary>The big-endian word at an even logical RAM address.</summary>
    public ushort Word(uint address) => _view.Memory.Word(address);

    /// <summary>The big-endian long at an even logical RAM address.</summary>
    public uint Long(uint address) => _view.Memory.Long(address);

    /// <summary>A byte through the whole system map — RAM or ROM — with no device side effect.</summary>
    public byte SystemByte(uint address) => _view.ReadByte(address);

    /// <summary>A big-endian word through the whole system map — RAM or ROM.</summary>
    public ushort SystemWord(uint address) => _view.ReadWord(address);

    /// <summary>One byte cell with its history: value, setAt, previous, previousSetAt.</summary>
    public CellHistory Cell(uint address) => new(
        Address: address,
        Value: _view.Memory.Byte(address),
        SetAt: _view.Memory.SetAt(address),
        Previous: _view.Memory.Previous(address),
        PreviousSetAt: _view.Memory.PreviousSetAt(address));

    /// <summary>The history of <paramref name="length"/> consecutive byte cells starting at <paramref name="address"/>.</summary>
    public ImmutableArray<CellHistory> History(uint address, int length = 1)
    {
        if (length <= 0)
        {
            return ImmutableArray<CellHistory>.Empty;
        }

        var cells = ImmutableArray.CreateBuilder<CellHistory>(length);
        for (int index = 0; index < length; index++)
        {
            cells.Add(Cell(address + (uint)index));
        }

        return cells.MoveToImmutable();
    }

    // ---- dumps ------------------------------------------------------------------------------------

    /// <summary>A run of bytes as they stand, through the whole system map (RAM or ROM).</summary>
    public byte[] Dump(uint address, int length)
    {
        if (length <= 0)
        {
            return [];
        }

        var bytes = new byte[length];
        for (int index = 0; index < length; index++)
        {
            bytes[index] = _view.ReadByte(address + (uint)index);
        }

        return bytes;
    }

    /// <summary>A run of big-endian words.</summary>
    public ushort[] Words(uint address, int count)
    {
        if (count <= 0)
        {
            return [];
        }

        var words = new ushort[count];
        for (int index = 0; index < count; index++)
        {
            words[index] = _view.ReadWord(address + (uint)(index * 2));
        }

        return words;
    }

    /// <summary>A run of bytes as printable ASCII, '.' where a byte is not printable.</summary>
    public string Ascii(uint address, int length)
    {
        byte[] bytes = Dump(address, length);
        var text = new StringBuilder(bytes.Length);
        foreach (byte value in bytes)
        {
            text.Append(value is >= 0x20 and < 0x7F ? (char)value : '.');
        }

        return text.ToString();
    }

    /// <summary>
    /// A classic hex dump: address, sixteen hex bytes and their ASCII column. The debugger's
    /// one-line reference when a check or an agent wants the bytes in a log.
    /// </summary>
    public string HexDump(uint address, int length, int width = 16)
    {
        if (length <= 0)
        {
            return string.Empty;
        }

        width = Math.Clamp(width, 1, 32);
        byte[] bytes = Dump(address, length);
        var text = new StringBuilder();
        for (int offset = 0; offset < bytes.Length; offset += width)
        {
            int count = Math.Min(width, bytes.Length - offset);
            if (offset > 0)
            {
                text.Append('\n');
            }

            text.Append((address + (uint)offset).ToString("X6", CultureInfo.InvariantCulture)).Append("  ");
            for (int index = 0; index < width; index++)
            {
                text.Append(index < count ? bytes[offset + index].ToString("X2", CultureInfo.InvariantCulture) : "  ");
                text.Append(index == width / 2 - 1 ? "  " : " ");
            }

            text.Append(' ').Append('|');
            for (int index = 0; index < count; index++)
            {
                byte value = bytes[offset + index];
                text.Append(value is >= 0x20 and < 0x7F ? (char)value : '.');
            }

            text.Append('|');
        }

        return text.ToString();
    }

    // ---- search -----------------------------------------------------------------------------------

    /// <summary>
    /// Every logical RAM address in <paramref name="start"/>/<paramref name="end"/> (exclusive) where
    /// <paramref name="pattern"/> begins. Overlapping matches are reported.
    /// </summary>
    public ImmutableArray<uint> Search(ReadOnlySpan<byte> pattern, uint start, uint end, int maximum = 4096)
    {
        if (pattern.IsEmpty || end <= start || start >= 0x40_0000)
        {
            return ImmutableArray<uint>.Empty;
        }

        end = Math.Min(end, 0x40_0000);
        var found = ImmutableArray.CreateBuilder<uint>();
        uint limit = end - (uint)pattern.Length;
        for (uint address = start; address <= limit && found.Count < maximum; address++)
        {
            bool match = true;
            for (int index = 0; index < pattern.Length; index++)
            {
                if (_view.ReadByte(address + (uint)index) != pattern[index])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                found.Add(address);
            }
        }

        return found.ToImmutable();
    }

    /// <summary>Search for an ASCII string (or substring) in the same range.</summary>
    public ImmutableArray<uint> SearchText(string text, uint start, uint end, bool ignoreCase = true, int maximum = 4096)
    {
        ArgumentNullException.ThrowIfNull(text);
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        if (!ignoreCase)
        {
            return Search(bytes, start, end, maximum);
        }

        var found = ImmutableArray.CreateBuilder<uint>();
        if (bytes.Length == 0 || end <= start || start >= 0x40_0000)
        {
            return found.ToImmutable();
        }

        end = Math.Min(end, 0x40_0000);
        byte[] lowered = bytes.Select(value => value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value + 32) : value).ToArray();
        uint limit = end - (uint)bytes.Length;
        for (uint address = start; address <= limit && found.Count < maximum; address++)
        {
            bool match = true;
            for (int index = 0; index < bytes.Length; index++)
            {
                byte value = _view.ReadByte(address + (uint)index);
                if (value is >= (byte)'A' and <= (byte)'Z')
                {
                    value += 32;
                }

                if (value != lowered[index])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                found.Add(address);
            }
        }

        return found.ToImmutable();
    }

    // ---- structured ST/GEMDOS views ---------------------------------------------------------------

    /// <summary>The GEMDOS base page at <paramref name="address"/> — the 256-byte process descriptor.</summary>
    public BasePage BasePage(uint address)
    {
        uint low = _view.Memory.Long(address);
        uint high = _view.Memory.Long(address + 4);
        uint textBase = _view.Memory.Long(address + 8);
        uint textLength = _view.Memory.Long(address + 12);
        uint dataBase = _view.Memory.Long(address + 16);
        uint dataLength = _view.Memory.Long(address + 20);
        uint bssBase = _view.Memory.Long(address + 24);
        uint bssLength = _view.Memory.Long(address + 28);
        uint dta = _view.Memory.Long(address + 32);
        uint parent = _view.Memory.Long(address + 36);
        uint flags = _view.Memory.Long(address + 40);
        uint env = _view.Memory.Long(address + 44);
        return new BasePage(address, low, high, textBase, textLength, dataBase, dataLength, bssBase, bssLength, dta, parent, flags, env);
    }

    /// <summary>The screen base pointer in low RAM (<c>_v_bas_ad</c>, $44E).</summary>
    public uint ScreenBase => _view.Memory.Long(VideoBaseAddress);

    /// <summary>The screen RAM at the video base — the standard 32 000 bytes of one ST screen.</summary>
    public ScreenMemory Screen(int bytes = 32_000) =>
        new(ScreenBase, [.. Dump(ScreenBase, bytes)]);
}

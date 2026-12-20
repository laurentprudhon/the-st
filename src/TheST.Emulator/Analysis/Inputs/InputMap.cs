using System.Collections.Immutable;
using TheST.Emulator.Debugger;
using TheST.Emulator.Input;
using TheST.Machine.Chips;

namespace TheST.Emulator.Analysis.Inputs;

/// <summary>
/// One keyboard-ACIA byte in the input map: when it arrived, the byte, and — when a read was
/// observed — the instant and the program counter that took it out of the ACIA's data register.
/// </summary>
public sealed record InputMapByte(long ReceivedAt, byte Value, long? ReadAt, uint? ReadingPc)
{
    /// <summary>Whether a read has taken the byte since it arrived.</summary>
    public bool Read => ReadingPc is not null;
}

/// <summary>One read of the keyboard ACIA's data register: its instant, the reading PC and the value when known.</summary>
public sealed record InputMapRead(long Instant, uint Pc, byte? Value);

/// <summary>One vector install: the write to <c>$118</c>, <c>$70</c>, <c>$454</c> or <c>$456</c>, the value written and the PC that wrote it.</summary>
public sealed record InputMapVector(long Instant, uint Address, uint Value, uint Pc, int Bytes);

/// <summary>
/// One handler PC: the program counter that read keyboard bytes, how many it read, when it first and
/// last did, and the bytes' values in read order. This is the "each state change attributed to the
/// handler that read it" grouping: a reading PC is the handler's identity.
/// </summary>
public sealed record InputHandlerPc(uint Pc, int BytesRead, long FirstReadAt, long LastReadAt, ImmutableArray<byte> Values);

/// <summary>
/// The per-screen input map: the keyboard ACIA's received bytes with their reading PCs, the reads
/// and vector installs the debugger observed, and the reading PCs grouped as handlers. Built from
/// the live <see cref="InputLedger"/> (the debugger's own record set); the map adds no capture of
/// its own.
/// </summary>
public sealed class InputKeyMap
{
    InputKeyMap(
        ImmutableArray<InputMapByte> bytes,
        ImmutableArray<InputMapRead> reads,
        ImmutableArray<InputMapVector> vectors,
        ImmutableArray<InputHandlerPc> handlers)
    {
        Bytes = bytes;
        Reads = reads;
        Vectors = vectors;
        Handlers = handlers;
    }

    /// <summary>Every byte received on the keyboard ACIA, in arrival order.</summary>
    public ImmutableArray<InputMapByte> Bytes { get; }

    /// <summary>Every data-register read the observer saw.</summary>
    public ImmutableArray<InputMapRead> Reads { get; }

    /// <summary>Every watched vector cell's install, in order.</summary>
    public ImmutableArray<InputMapVector> Vectors { get; }

    /// <summary>The reading PCs grouped as handlers, in first-read order.</summary>
    public ImmutableArray<InputHandlerPc> Handlers { get; }

    /// <summary>The bytes read at one program counter, in arrival order.</summary>
    public ImmutableArray<InputMapByte> BytesReadAt(uint pc)
    {
        var list = ImmutableArray.CreateBuilder<InputMapByte>();
        foreach (InputMapByte entry in Bytes)
        {
            if (entry.ReadingPc == pc)
            {
                list.Add(entry);
            }
        }

        return list.ToImmutable();
    }

    /// <summary>
    /// Build the input map from a live <see cref="InputLedger"/>: the received bytes keep their
    /// reading PCs and read instants, the reads and vector installs are copied, and the reading PCs
    /// are grouped into handlers.
    /// </summary>
    public static InputKeyMap FromLedger(InputLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);

        var bytes = ImmutableArray.CreateBuilder<InputMapByte>(ledger.Bytes.Length);
        foreach (InputByte entry in ledger.Bytes)
        {
            bytes.Add(new InputMapByte(entry.ReceivedAt, entry.Value, entry.ReadAt, entry.ReadingPc));
        }

        var reads = ImmutableArray.CreateBuilder<InputMapRead>(ledger.Reads.Length);
        foreach (InputRead read in ledger.Reads)
        {
            reads.Add(new InputMapRead(read.Instant, read.Pc, read.Value));
        }

        var vectors = ImmutableArray.CreateBuilder<InputMapVector>(ledger.Vectors.Length);
        foreach (VectorInstall install in ledger.Vectors)
        {
            vectors.Add(new InputMapVector(install.Instant, install.Address, install.Value, install.Pc, install.Bytes));
        }

        // The handlers: group the read bytes by the PC that read them, in the order each PC first read.
        var order = new List<uint>();
        var byPc = new Dictionary<uint, List<InputByte>>();
        foreach (InputByte entry in ledger.Bytes)
        {
            if (entry.ReadingPc is not { } pc)
            {
                continue;
            }

            if (!byPc.TryGetValue(pc, out List<InputByte>? list))
            {
                list = [];
                byPc.Add(pc, list);
                order.Add(pc);
            }

            list.Add(entry);
        }

        var handlers = ImmutableArray.CreateBuilder<InputHandlerPc>(order.Count);
        foreach (uint pc in order)
        {
            List<InputByte> list = byPc[pc];
            var values = ImmutableArray.CreateBuilder<byte>(list.Count);
            long first = long.MaxValue;
            long last = long.MinValue;
            foreach (InputByte entry in list)
            {
                values.Add(entry.Value);
                long at = entry.ReadAt ?? entry.ReceivedAt;
                if (at < first)
                {
                    first = at;
                }

                if (at > last)
                {
                    last = at;
                }
            }

            handlers.Add(new InputHandlerPc(pc, list.Count, first, last, values.MoveToImmutable()));
        }

        return new InputKeyMap(bytes.ToImmutable(), reads.ToImmutable(), vectors.ToImmutable(), handlers.MoveToImmutable());
    }
}

/// <summary>
/// One resolved keystroke as the machine's keyboard receives it: the character, the ST key
/// position it resolved to (which is the make code), the break code, and whether the image's table
/// needs Shift wrapped around it.
/// </summary>
public readonly record struct InjectedKey(
    int Character,
    int Position,
    byte Make,
    byte Break,
    bool NeedsShift,
    ResolutionSource Source);

/// <summary>
/// Deterministic key injection through the host's existing input path — the same path
/// <c>boot --type</c> and the seam's <c>post</c> use: <see cref="KeyResolver"/> turns a character
/// into the image's key positions and the bytes to post, and <see cref="Controllers.Press"/> /
/// <see cref="Controllers.Release"/> close and open the matrix cells at the machine's own instant.
/// No second injector exists here.
/// </summary>
public static class KeyInjection
{
    /// <summary>
    /// Resolve one character through the image's table (via <see cref="KeyResolver.Resolve"/>) to a
    /// single ST key position; a character that resolves to zero or several positions is refused by
    /// name.
    /// </summary>
    public static InjectedKey Resolve(
        KeyResolver resolver, int character, KeyBlock block = KeyBlock.Main, HeldModifiers held = HeldModifiers.None)
    {
        ArgumentNullException.ThrowIfNull(resolver);

        Span<KeyTarget> targets = stackalloc KeyTarget[KeyResolver.MaxTargets];
        var stroke = new KeyStroke(character, block, character, held);
        int count = resolver.Resolve(stroke, targets);
        if (count != 1)
        {
            throw new ArgumentException(
                $"character U+{character:X4} resolves to {count} key position(s); one key at a time needs exactly one");
        }

        int position = targets[0].Position;
        return new InjectedKey(
            character,
            position,
            Make: (byte)position,
            Break: (byte)(0x80 | position),
            targets[0].NeedsShift,
            targets[0].Source);
    }

    /// <summary>
    /// Post one stroke down (or up) at <paramref name="instant"/> through the resolver and the
    /// machine's controller chip: bytes below <c>$80</c> are makes, bytes at or above it are breaks
    /// (the resolver's own polarity). Answers the number of bytes posted. Use the same
    /// <paramref name="stroke"/> for the press and the release so the Shift wrapper pairs.
    /// </summary>
    public static int Post(
        KeyResolver resolver, Controllers controllers, KeyStroke stroke, long instant, bool down)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(controllers);

        Span<byte> bytes = stackalloc byte[KeyResolver.MaxPressBytes];
        int count = down ? resolver.Press(stroke, bytes) : resolver.Release(stroke, bytes);
        for (int index = 0; index < count; index++)
        {
            byte value = bytes[index];
            if (value < 0x80)
            {
                controllers.Press(value, instant);
            }
            else
            {
                controllers.Release((byte)(value & 0x7F), instant);
            }
        }

        return count;
    }

    /// <summary>Type one character: press at <paramref name="downAt"/>, release at <paramref name="upAt"/>.</summary>
    public static int Type(
        KeyResolver resolver, Controllers controllers, int character, long downAt, long upAt,
        KeyBlock block = KeyBlock.Main, HeldModifiers held = HeldModifiers.None)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(controllers);

        var stroke = new KeyStroke(character, block, character, held);
        int down = Post(resolver, controllers, stroke, downAt, down: true);
        int up = Post(resolver, controllers, stroke, upAt, down: false);
        return down + up;
    }

    /// <summary>
    /// Inject one scancode as a make-break pair at the host's own path: the matrix cell closes at
    /// <paramref name="downAt"/> and opens at <paramref name="upAt"/>.
    /// </summary>
    public static void Scancode(Controllers controllers, byte make, long downAt, long upAt)
    {
        ArgumentNullException.ThrowIfNull(controllers);
        controllers.Press(make, downAt);
        controllers.Release(make, upAt);
    }
}

namespace TheST.Machine.Chips;

/// <summary>
/// A stub: it owns its register file and nothing else (walking-skeleton.md §1's stub rule). It decodes
/// its addresses, remembers what software wrote wherever software reads it back, answers idle
/// everywhere else, and asserts no wire — no level, no <c>IPL</c> lane, no <c>VBL</c>, no <c>HBL</c>,
/// no deadline expiry. A stub that wakes something is a fabricated input path, not a simplification.
///
/// A stub never runs: it has no coroutine, no clock of its own and no wake, which is exactly what
/// "asserts nothing" means in this machine.
/// </summary>
public abstract class Stub
{
    readonly byte[] _registers = new byte[256];

    protected Stub(string name) => Name = name;

    public string Name { get; }

    /// <summary>Every write the software made, for the debug witness.</summary>
    public long Writes { get; private set; }

    /// <summary>Every read the software made.</summary>
    public long Reads { get; protected set; }

    protected byte Read(int index) => _registers[index & 0xFF];

    protected void Store(int index, byte value)
    {
        _registers[index & 0xFF] = value;
        Writes++;
    }

    /// <summary>One byte access at <paramref name="offset"/> from the stub's base.</summary>
    public virtual ushort Register(int offset, ushort value, bool isWrite)
    {
        if (isWrite)
        {
            Store(offset, (byte)value);
            return 0;
        }

        Reads++;
        return Read(offset);
    }

    public void Reset() => Array.Clear(_registers);
}

/// <summary>
/// Sound (walking-skeleton.md §1): <c>$FF8800</c>/<c>$FF8802</c> (PSG select/data), <c>$FF8900</c>…
/// (DMA sound) and the Microwire registers at <c>$FF8922</c>/<c>$FF8924</c>. It asserts no <c>SREQ</c>,
/// so the System Control Unit's owner equation never picks it and the refill row stays unexercised.
///
/// <para>
/// <b>It does not own <c>$FF9200</c>–<c>$FF9217</c></b> (#147's correction): that is the joypads' and the
/// pads' block, and it is Controllers'. The range used to arrive here under a "Microwire" label that
/// predates the 2026-11-11 ruling moving Microwire to <c>$FF8922</c>/<c>$FF8924</c>.
/// </para>
///
/// <para>
/// <b>Port A is here because the disk selects are not the FDC's</b>: <c>IOA0</c> is the side select and
/// <c>IOA1</c>/<c>IOA2</c> the two drive selects, active low with pull-ups (`research/
/// standard-parts-implementation.md` §6.1, quoting Atari's disk diagnostic: "pin 20 should go low when
/// drive A is selected, and pin 19 when drive B is selected"). #125 wires those three bits to the two
/// drives; the rest of the PSG — the tone generators, the envelope, port B — stays #26's, and this
/// class still asserts no wire.
/// </para>
/// </summary>
public sealed class Sound : Stub
{
    readonly byte[] _psg = new byte[16];

    int _selected;

    public Sound()
        : base("Sound")
    {
    }

    public override ushort Register(int offset, ushort value, bool isWrite)
    {
        if (offset == 0x00 && isWrite)
        {
            _selected = (byte)value & 0x0F;
        }

        if (offset == 0x02)
        {
            if (isWrite)
            {
                _psg[_selected] = (byte)(value & 0xFF);
                return 0;
            }

            Reads++;
            return _psg[_selected];
        }

        return base.Register(offset, value, isWrite);
    }

    /// <summary>The PSG register the last select named — read back through the data port.</summary>
    public int SelectedRegister => _selected;

    /// <summary>One of the sixteen registers, as the select/data pair left it.</summary>
    public byte Psg(int index) => _psg[index & 0x0F];

    /// <summary>
    /// Port A's pins. Register 7 bit 7 is the port's direction (1 = output); the port has pull-ups, so
    /// an input — or a direction register nobody wrote — reads <c>$FF</c>, which is also the state a
    /// deselected board is in: no drive selected, side 0 is bit 0 clear.
    /// </summary>
    public byte PortA => (_psg[0x07] & 0x80) != 0 ? _psg[0x0E] : (byte)0xFF;
}

/// <summary>
/// The keyboard link's stub (<c>walking-skeleton.md</c> §1): <c>$FFFC00</c>/<c>$FFFC02</c> (ACIA),
/// <c>$FFFC04</c>/<c>6</c> (MIDI), and the joystick ports. It answers "transmitter empty, no received
/// byte" and delivers no IKBD byte: TOS gives up after its own 300 ms timeout, and a phantom key would
/// change the desktop state with no input path behind it.
///
/// <para>
/// <b>It is the stub, and it is named so</b> (#146): the real chip is <see cref="Controllers"/>, built
/// from the two <see cref="Acia6850"/> parts and the IKBD's transposed program, and the machine keeps
/// this one until #149 wires it — the boot pair is the proof the two are not mixed.
/// </para>
/// </summary>
public sealed class ControllersStub : Stub
{
    public ControllersStub()
        : base("Controllers")
    {
    }

    /// <summary>ACIA status: transmitter empty always, no received byte ever.</summary>
    public const byte AciaStatus = 0x02;

    public override ushort Register(int offset, ushort value, bool isWrite)
    {
        if (!isWrite && offset == 0x00)
        {
            Reads++;
            return AciaStatus;
        }

        if (!isWrite && offset == 0x02)
        {
            Reads++;
            return 0x00;   // no received byte
        }

        return base.Register(offset, value, isWrite);
    }

    /// <summary>
    /// The port block (<c>$FF9200</c>–<c>$FF9217</c>, <c>$FF9220</c>/<c>$FF9222</c>) — the joypads'
    /// fire bits, the pads' analogue positions and the pen's coordinates, all answered as the empty
    /// port (<c>design/input-path.md</c> §8). The answer is <see cref="Controllers.PortAnswer"/>'s, the
    /// same one the real chip gives, so #149's wiring moves the call and not the bytes.
    /// </summary>
    public ushort PortBlock(uint address, int size, ushort value, bool isWrite, out bool faulted)
    {
        _ = value;
        if (!isWrite)
        {
            Reads++;
        }

        return Controllers.PortAnswer(address, size, out faulted);
    }
}

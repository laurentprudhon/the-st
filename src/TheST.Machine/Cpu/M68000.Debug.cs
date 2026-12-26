namespace TheST.Machine.Cpu;

/// <summary>
/// <see cref="ICpuView"/>: the 68000's debugger interface, implemented over the live registers,
/// pipeline and bus wire — no copy, no sample struct (§3.2, the owner's ruling of 2026-12-19).
/// </summary>
public sealed partial class M68000 : ICpuView
{
    ushort ICpuView.Ird => _ird;
    ushort ICpuView.Ir => _ir;
    ushort ICpuView.Irc => _irc;
    bool ICpuView.IrcValid => _ircValid;

    /// <summary>The instruction's own address, the decode's AT latch (#588).</summary>
    uint ICpuView.InstructionAddress => _at;

    long ICpuView.Instructions => Emulator.Instructions;

    bool ICpuView.Stopped => _stopped;
    bool ICpuView.Halted => _halted;

    /// <summary>The last bus cycle at or before the chip's clock, read off the bus wire.</summary>
    CpuBusCycle ICpuView.Cycle
    {
        get
        {
            ValueLog bus = Engine.Log(Wires.Bus);
            int at = bus.IndexAtOrBefore(Clock);
            if (at < 0)
            {
                return default;
            }

            bool released = bus[at].Mask == 0x8000;
            int data = released ? at - 1 : at;
            if (data < 3)
            {
                return default;
            }

            ushort answer = Engine.ValueAt(Wires.Answer, Clock);
            uint address = ((uint)bus[data - 3].Value << 16) | bus[data - 2].Value;
            return new CpuBusCycle(
                address,
                bus[data - 1].Value,
                bus[data].Value,
                Asserted: !released,
                Faulted: (answer & 0x0002) != 0);
        }
    }
}

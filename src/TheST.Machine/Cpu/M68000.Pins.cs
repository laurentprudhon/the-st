// ============================================================================================
// M68000.Pins.cs — the pads: the chip's face to the world (ADR 0015 §1, §2; tickets #85, #88).
//
// The pins are **the interface**, not a view of the part's insides: they are the levels the engine's
// wires carry, and a reader of `Pins` is reading the same records the machine's other chips do. That
// is why this file decodes the bus's record group — the contract `SystemControlUnit.PerformBusCycle`
// already relies on — instead of reaching into the core's fields. The core's internal copies of the
// same facts are latches of its own (`AOB`, `DBIN`, `DOB`, #86), and they are *below* this layer.
//
// The **levels** are the pad buffers (`AOB` for `A1–A23`, `DOB`/`DT` for `D0–D15`), which the bus cycle
// is the only writer of; what this file still decodes is the *strobes and the control word*, which have
// no latch of their own until the bus state machine's own register (#88).
//
// The bus is one wire carrying one cycle as a positional group (ADR 0004's "a bus is one masked wire",
// used as an ordered tuple): at the assertion instant the chip writes
//
//     [0xFF00] A1–A23's high half   [0xFFFE] the even address   [0xFFFF] the control word
//     [0xFFFF] the data word
//
// and at the answer instant it writes the release, mask 0x8000 — "AS high, Z on the data lanes". The
// control word is `RW`=0x0100, `size`=(word)?0x10:0, `odd`=0x01 in the low nibble, `FC0–FC2`=bits 12–14.
//
// The System Control Unit reads exactly these records and reconstructs the byte lane/address from
// the control word (`SystemControlUnit.PerformBusCycle`; the full mapping, the low-lane
// normalization and the two-layer decode bookkeeping are in that file's bus-section comment and
// design/system-control-unit.md §18, backed by Hatari ioMem.c and Steem ior.cpp/iow.cpp, #340).
//
// What this file leaves to the bus block (`M68000.Bus.cs`, #88): the `S0`…`S7` window a handshake
// belongs to, the wait, and the access class the strobes and `FC0–FC2` come out of. The levels here
// are the *same* cycle read from the edge — `Pins.AS` is asserted from the S2 record to the S7 one,
// `UDS`/`LDS` are the lane the control word names, and `DTACK`/`BERR` are the answer the wait ended
// on. A member that keeps a previous cycle's value is the `--clocks` frame-columns bug again — so a
// handshake reads false between cycles, never "whatever was last".
//
// One structural note: C# will not let a member and a nested type share a name (CS0102), so the
// accessor is **`Pads`** — the die's own word for the edge block (`pads and buffers`, sheet 00) —
// and the nested type keeps the ADR's name `Pins`: `cpu.Pads.A1`, `cpu.Pads.DTACK`.
// ============================================================================================

namespace TheST.Machine.Cpu;

/// <summary>
/// The pads (ADR 0015 §1, §2). A nested type is a *place*, reached through this accessor — named
/// <c>Pads</c> because C# will not let a member and a nested type carry one name (CS0102), and
/// because the die calls this edge block the pads: `cpu.Pads.A1`, `cpu.Pads.DTACK`.
/// </summary>
public sealed partial class M68000
{
    /// <summary>
    /// The signals of tutorial §8.1, one member per signal, each a level (`bool`). **There is no `A0`
    /// pin**: an odd byte access is `A1`=1 with `LDS` asserted (tutorial §2, §8.1).
    /// </summary>
    public sealed class Pins
    {
        readonly M68000 _cpu;

        /// <summary>
        /// "The signals behind those five groups are named in the table that follows" (§0.6).
        /// Binds the accessor to the chip it reports on, so every signal of §8.1's list is one member
        /// of one object reached as <c>cpu.Pads</c>.
        /// </summary>
        internal Pins(M68000 cpu) => _cpu = cpu;

        /// <summary>One cycle of the bus wire: the four assertion records and the release.</summary>
        readonly record struct BusCycle(ushort AddressHigh, ushort AddressLow, ushort Control, ushort Data,
                                        bool Asserted, bool Released, bool Faulted);

        /// <summary>
        /// "`S0` — bus idle; address high-impedance; the previous cycle ends" (§8.2).
        /// The most recent cycle at or before the chip's clock — the levels a reader sees between
        /// cycles are the ones that cycle left standing, and only the handshakes go back to false.
        /// </summary>
        BusCycle Current()
        {
            ValueLog bus = _cpu.Engine.Log(Wires.Bus);
            int at = bus.IndexAtOrBefore(_cpu.Clock);
            if (at < 0) return default;

            // the release is its own record (mask 0x8000); the group's four sit before it
            bool released = bus[at].Mask == 0x8000;
            int data = released ? at - 1 : at;
            if (data < 3) return default;

            ushort answer = _cpu.Engine.ValueAt(Wires.Answer, _cpu.Clock);
            return new BusCycle(
                bus[data - 3].Value,
                bus[data - 2].Value,
                bus[data - 1].Value,
                bus[data].Value,
                Asserted: !released,
                Released: released,
                Faulted: (answer & 0x0002) != 0);
        }

        // A1–A23 and D0–D15 are the buffers, not the record: a pad is a level and the level survives
        // the cycle that put it there (ADR 0015's AOB/DOB/DT).
        //
        // **T is the bus's three-state control**, and the manual's sentence is exact: `T` places the
        // address, data and control buses in high impedance **when `AS` is negated** (M68000 UM §5.3).
        // Between cycles with a grant outstanding, therefore, the pads are not driven and every level
        // below reads false — the honest answer for a pad in high impedance. In `top` (the processor
        // owns the bus) `T` is negated and nothing changes; with no requester it is never asserted.

        /// <summary>
        /// "`BG` is granted at the end of the current bus cycle, not immediately" (§8.4).
        /// The pad group in high impedance: a grant is outstanding <em>and</em> the last cycle let
        /// `AS` go, which is the only window in which another master may drive the bus.
        /// </summary>
        bool ThreeStated => _cpu.Arbitration.ThreeState && !Current().Asserted;

        /// <summary>
        /// "There is no `A0` pin, so `A1` is what distinguishes the two byte cases" (§2).
        /// One bit of `AOB`, the address output buffer the bus cycle is the only writer of; a
        /// three-stated pad reads false.
        /// </summary>
        bool AddressBit(int bit) => !ThreeStated && ((_cpu._aob >> bit) & 1) != 0;

        /// <summary>
        /// "the transfer: data latched (read) or driven (write)" (§8.2).
        /// One bit of the data temporary — the last operand actually transferred, in either
        /// direction — so a write's word is what the pads hold after it.
        /// </summary>
        bool DataBit(int bit) => !ThreeStated && ((_cpu._dt >> bit) & 1) != 0;

        /// <summary>
        /// "`R/W`, `DTACK`, `BERR`, `HALT`, `RESET`, `CLK` — direction, done, fault, stop, reset,
        /// time" (§8.1).
        /// One bit of the control word the assertion instant wrote, which is where the four facts of
        /// §8.1's control group live until #88 gives the bus state machine its own register.
        /// </summary>
        bool ControlBit(int mask) => !ThreeStated && (Current().Control & mask) != 0;

        /// <summary>
        /// "a word asserts both" (§2).
        /// Word (`size`=1) or byte (`size`=0), from the control word's bit 4.
        /// </summary>
        bool Word => ControlBit(0x0010);

        /// <summary>
        /// "an even address uses D15–D8, an odd one D7–D0" (§0.5).
        /// A byte access on an odd address, from the control word's low nibble.
        /// </summary>
        bool OddLane => !ThreeStated && (Current().Control & 0x0F) != 0;

        // ---- the address bus: A1–A23, and no A0 ------------------------------------------------
        // "`A1–A23` — word address; there is **no `A0`** — the byte lane comes from the strobes"
        // (§8.1). One level per pad, each the buffer's bit, and the group is the page's own list:
        // `A1` high on a schematic means "odd byte access" and nothing else (§2).
        public bool A1 => AddressBit(1);
        public bool A2 => AddressBit(2);
        public bool A3 => AddressBit(3);
        public bool A4 => AddressBit(4);
        public bool A5 => AddressBit(5);
        public bool A6 => AddressBit(6);
        public bool A7 => AddressBit(7);
        public bool A8 => AddressBit(8);
        public bool A9 => AddressBit(9);
        public bool A10 => AddressBit(10);
        public bool A11 => AddressBit(11);
        public bool A12 => AddressBit(12);
        public bool A13 => AddressBit(13);
        public bool A14 => AddressBit(14);
        public bool A15 => AddressBit(15);
        public bool A16 => AddressBit(16);
        public bool A17 => AddressBit(17);
        public bool A18 => AddressBit(18);
        public bool A19 => AddressBit(19);
        public bool A20 => AddressBit(20);
        public bool A21 => AddressBit(21);
        public bool A22 => AddressBit(22);
        public bool A23 => AddressBit(23);

        // ---- the data bus: D15–D8 are the even byte, D7–D0 the odd one -------------------------
        // "`D15–D8` = even byte, `D7–D0` = odd byte" (§8.1) — one level per lane, so a byte write's
        // half of the word is readable here without asking the part which lane it used.
        public bool D0 => DataBit(0);
        public bool D1 => DataBit(1);
        public bool D2 => DataBit(2);
        public bool D3 => DataBit(3);
        public bool D4 => DataBit(4);
        public bool D5 => DataBit(5);
        public bool D6 => DataBit(6);
        public bool D7 => DataBit(7);
        public bool D8 => DataBit(8);
        public bool D9 => DataBit(9);
        public bool D10 => DataBit(10);
        public bool D11 => DataBit(11);
        public bool D12 => DataBit(12);
        public bool D13 => DataBit(13);
        public bool D14 => DataBit(14);
        public bool D15 => DataBit(15);

        // ---- the strobes -----------------------------------------------------------------------
        /// <summary>
        /// "`AS`, `UDS`, `LDS` — address valid, upper byte, lower byte (all active low)" (§8.1).
        /// Address strobe: asserted at **S2** and negated at **S7** — from the cycle's assertion
        /// record until its release record, which is the span `BusPhase` names (`M68000.Bus.cs`).
        /// </summary>
        public bool AS => Current().Asserted;

        /// <summary>
        /// "which half of the 16 data lines this cycle uses" (§8.1).
        /// The even byte's data strobe: a word drives both strobes, a byte drives the one its lane
        /// names — the even half on `UDS`, the odd half on `LDS` (tutorial §8.1's table, the row
        /// that says there is no `A0`).
        /// </summary>
        public bool UDS => Current().Asserted && (Word || !OddLane);

        /// <summary>
        /// "a byte access at $1000 asserts only UDS; at $1001 only LDS; a word asserts both" (§2).
        /// The odd byte's data strobe: a word drives both, an odd byte drives this one alone.
        /// </summary>
        public bool LDS => Current().Asserted && (Word || OddLane);

        // ---- control ---------------------------------------------------------------------------
        /// <summary>"`R/W` — 1 = read (device drives data), 0 = write (CPU drives data)" (§8.1).</summary>
        public bool RW => ControlBit(0x0100);

        /// <summary>
        /// "`DTACK` — Data Transfer Acknowledge: \"this cycle is done\"" (§8.1).
        /// The slave has answered the cycle the pins are in — sampled in **S3–S5** (tutorial §8.2's
        /// figure: "sampled on each falling edge in S3–S5"), and false once the cycle is released,
        /// because between cycles a handshake is not a level (the state is `S0` then, and the
        /// `S0`…`S7` window is `BusPhase`'s).
        /// </summary>
        public bool DTACK => Current().Released;

        /// <summary>
        /// "`BERR` — Bus Error: abort this cycle" (§8.1).
        /// A bus error on that cycle, sampled with `DTACK` in S3–S5; false between cycles, like
        /// <see cref="DTACK"/>. It is a fault the CPU reports, not a protocol: `HALT`+`BERR`'s rerun
        /// mode is out of scope (tutorial §8.4, and `#93` records the double fault's gap).
        /// </summary>
        public bool BERR => Current().Released && Current().Faulted;

        /// <summary>
        /// "`HALT` — the pin that stops the CPU at the end of the current bus cycle" (§0.4).
        /// The chip's own halted latch, so the pin and the part say the same thing.
        /// </summary>
        public bool HALT => _cpu._halted;

        /// <summary>
        /// "pulses the `RESET` pin for 124 clocks to reset external devices; the CPU's own registers
        /// are untouched" (§5.5).
        /// An input the reset network drives at power-on and an output to the peripherals, which the
        /// <c>RESET</c> instruction asserts for 124 clocks (<c>rset2</c>…<c>rset5</c>). The level is
        /// the wire's — the part's own drive is one of its records (owner's ruling on #92).
        /// </summary>
        public bool RESET => (_cpu.Engine.ValueAt(Wires.Reset, _cpu.Clock) & 1) != 0;

        /// <summary>
        /// "One clock is 125 ns at 8 MHz" (§9).
        /// The CPU clock's phase, named by the generator (<see cref="Microcycle.PhaseAt"/>): high for
        /// <c>φ1</c>, the first clock of the microcycle, low for <c>φ2</c>.
        /// </summary>
        public bool CLK => Microcycle.PhaseAt(_cpu.Clock) == Microcycle.Phase.Phi1;

        // ---- the space -------------------------------------------------------------------------
        // "`FC2–FC0` — `001` user data, `010` user program, `101` supervisor data, `110` supervisor
        // program, `111` CPU space" (§8.1): three bits of the control word, which is also how the
        // ST recognises the `FC`=111 IACK cycle.
        public bool FC0 => ControlBit(0x1000);
        public bool FC1 => ControlBit(0x2000);
        public bool FC2 => ControlBit(0x4000);

        // ---- the interrupt lines, as the System Control Unit drives them -----------------------
        /// <summary>
        /// "000 = 7, 001 = 6 … 111 = 0/none" (§7).
        /// The level the wire carries, the three pins' number — read from the SCU's record rather than a level, because the pads are what the part samples at the boundary.
        /// </summary>
        int Level => _cpu.Engine.ValueAt(Wires.Ipl, _cpu.Clock) & 0x7;

        // "`IPL2–IPL0` — the level, active low" (§8.1): one level per pin, the three decoded from
        // the wire the System Control Unit drives, and the part samples the group at the boundary.
        public bool IPL0 => (Level & 0x1) != 0;
        public bool IPL1 => (Level & 0x2) != 0;
        public bool IPL2 => (Level & 0x4) != 0;

        // ---- arbitration: the pins of §8.1's list, and the unit behind them (#162, #163) --------
        // BR and BGACK are the part's **inputs**, taken off the nets the resolver holds (#163); BG is
        // its **output**, and the unit's `G` is what drives it. `cpu-surface` asserts the member list,
        // never a member's value, so real levels behind the freeze move nothing (ADR 0019 §4).

        /// <summary>
        /// "`BR` is sampled every cycle" (§8.4).
        /// Bus request — an input: the requesters' wired-OR, as the pin sees it.
        /// </summary>
        public bool BR => _cpu.Grant.Br.Level;

        /// <summary>
        /// "`BG` is granted at the end of the current bus cycle, not immediately" (§8.4).
        /// Bus grant — an output: the arbitration unit's `G` (`BUS CONTROL`, ADR 0019 §4).
        /// </summary>
        public bool BG => _cpu.Arbitration.Grant;

        /// <summary>
        /// "`BR`, `BG`, `BGACK` — request, grant, grant acknowledge" (§8.1).
        /// Bus grant acknowledge — an input: the new master's acknowledgement.
        /// </summary>
        public bool BGACK => _cpu.Grant.Bgack.Level;

        /// <summary>
        /// "`E`, `VPA`, `VMA` — peripheral clock and handshake (unused by the ST)" (§8.1).
        /// The 6800 group's E: a level and nothing else — the owner's ruling.
        /// </summary>
        public bool E => false;

        /// <summary>
        /// "`VPA` / `VMA` / `E` — the 6800-peripheral handshake" (§0.5), which no ST part drives.
        /// VPA: in §8.1's list, no protocol behind it.
        /// </summary>
        public bool VPA => false;

        /// <summary>"`VMA` is the output half of the same handshake (§0.5); nothing on this board drives it."</summary>
        public bool VMA => false;
    }

    /// <summary>
    /// "The signals behind those five groups are named in the table that follows" (§0.6).
    /// The pads (ADR 0015 §1, §2). A nested type is a *place*, reached through this accessor — named
    /// <c>Pads</c> because C# will not let a member and a nested type carry one name (CS0102), and
    /// because the die calls this edge block the pads: `cpu.Pads.A1`, `cpu.Pads.DTACK`.
    /// </summary>
    public Pins Pads { get; }
}
